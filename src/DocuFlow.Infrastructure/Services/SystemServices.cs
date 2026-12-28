using System.Data;
using System.Text.Json;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.DTOs;
using DocuFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DocuFlow.Infrastructure.Services;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

/// <summary>
/// Database-backed daily live AI request & token quota tracker.
/// Persists daily counters in PostgreSQL/SQLite so scale-to-zero restarts and visitor document deletions
/// never reset or bypass Groq free-tier daily limits (100 RPD / 200K TPD).
/// </summary>
public sealed class DemoQuotaService(
    IServiceScopeFactory scopeFactory,
    IOptions<DemoModeOptions> demoOptions,
    IClock clock) : IDemoQuotaService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _tableEnsured;

    public async Task<bool> TryConsumeLiveQuotaAsync(CancellationToken cancellationToken = default)
    {
        var options = demoOptions.Value;
        if (!options.Enabled)
        {
            return true;
        }

        if (!options.AllowLiveInferenceWhenConfigured || options.DailyLiveInferenceQuota <= 0)
        {
            return false;
        }

        var todayKey = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime).ToString("yyyy-MM-dd");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DocuFlowDbContext>();
            await EnsureTableAsync(db, cancellationToken);

            var (requests, tokens) = await ReadUsageRowAsync(db, todayKey, cancellationToken);
            if (requests >= options.DailyLiveInferenceQuota ||
                (options.DailyLiveTokenQuota > 0 && tokens >= options.DailyLiveTokenQuota))
            {
                return false;
            }

            await UpsertUsageAsync(db, todayKey, requestDelta: 1, tokenDelta: 0, cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RefundLiveQuotaSlotAsync(CancellationToken cancellationToken = default)
    {
        if (!demoOptions.Value.Enabled)
        {
            return;
        }

        var todayKey = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime).ToString("yyyy-MM-dd");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DocuFlowDbContext>();
            await EnsureTableAsync(db, cancellationToken);
            await UpsertUsageAsync(db, todayKey, requestDelta: -1, tokenDelta: 0, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RecordLiveTokensAsync(int tokensUsed, CancellationToken cancellationToken = default)
    {
        if (tokensUsed <= 0)
        {
            return;
        }

        var todayKey = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime).ToString("yyyy-MM-dd");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DocuFlowDbContext>();
            await EnsureTableAsync(db, cancellationToken);
            await UpsertUsageAsync(db, todayKey, requestDelta: 0, tokenDelta: tokensUsed, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<int> GetUsedTodayAsync(CancellationToken cancellationToken = default)
    {
        var todayKey = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime).ToString("yyyy-MM-dd");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DocuFlowDbContext>();
            await EnsureTableAsync(db, cancellationToken);
            var (requests, _) = await ReadUsageRowAsync(db, todayKey, cancellationToken);
            return requests;
        }
        finally
        {
            _gate.Release();
        }
    }

    public int GetDailyLimit() => demoOptions.Value.DailyLiveInferenceQuota;

    private async Task EnsureTableAsync(DocuFlowDbContext db, CancellationToken cancellationToken)
    {
        if (_tableEnsured)
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS daily_ai_quota_usage (
                usage_date VARCHAR(16) PRIMARY KEY,
                live_requests INTEGER NOT NULL DEFAULT 0,
                live_tokens BIGINT NOT NULL DEFAULT 0
            );
            """, cancellationToken);

        _tableEnsured = true;
    }

    private static async Task<(int Requests, long Tokens)> ReadUsageRowAsync(
        DocuFlowDbContext db,
        string todayKey,
        CancellationToken cancellationToken)
    {
        var conn = db.Database.GetDbConnection();
        bool shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose)
        {
            await conn.OpenAsync(cancellationToken);
        }

        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT live_requests, live_tokens FROM daily_ai_quota_usage WHERE usage_date = @p0";
            var param = cmd.CreateParameter();
            param.ParameterName = "@p0";
            param.Value = todayKey;
            cmd.Parameters.Add(param);

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                return (reader.GetInt32(0), reader.GetInt64(1));
            }

            return (0, 0L);
        }
        finally
        {
            if (shouldClose)
            {
                await conn.CloseAsync();
            }
        }
    }

    private static async Task UpsertUsageAsync(
        DocuFlowDbContext db,
        string todayKey,
        int requestDelta,
        long tokenDelta,
        CancellationToken cancellationToken)
    {
        var (currentReq, currentTok) = await ReadUsageRowAsync(db, todayKey, cancellationToken);
        var nextReq = Math.Max(0, currentReq + requestDelta);
        var nextTok = Math.Max(0L, currentTok + tokenDelta);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO daily_ai_quota_usage (usage_date, live_requests, live_tokens)
            VALUES ({todayKey}, {nextReq}, {nextTok})
            ON CONFLICT (usage_date) DO UPDATE
            SET live_requests = {nextReq},
                live_tokens = {nextTok};
            """, cancellationToken);
    }
}

public sealed class FileBenchmarkReportReader : IBenchmarkReportReader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<BenchmarkSummaryDto?> ReadLatestBenchmarkAsync(CancellationToken cancellationToken = default)
    {
        var candidatePaths = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "benchmark", "latest_benchmark.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "experiment", "results", "latest_benchmark.json"),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "experiment", "results", "latest_benchmark.json"))
        };

        var foundPath = candidatePaths.FirstOrDefault(File.Exists);
        if (foundPath is null)
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(foundPath);
            return await JsonSerializer.DeserializeAsync<BenchmarkSummaryDto>(stream, JsonOptions, cancellationToken);
        }
        catch
        {
            return null;
        }
    }
}
