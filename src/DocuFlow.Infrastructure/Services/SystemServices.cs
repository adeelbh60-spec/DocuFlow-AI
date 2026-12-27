using System.Text.Json;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.DTOs;
using Microsoft.Extensions.Options;

namespace DocuFlow.Infrastructure.Services;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed class DemoQuotaService(
    IOptions<DemoModeOptions> demoOptions,
    IClock clock) : IDemoQuotaService
{
    private readonly Lock _sync = new();
    private DateOnly _currentDay = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
    private int _usedToday;

    public bool TryConsumeLiveQuota()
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

        lock (_sync)
        {
            ResetIfNewDay();
            if (_usedToday >= options.DailyLiveInferenceQuota)
            {
                return false;
            }

            _usedToday++;
            return true;
        }
    }

    public int GetUsedToday()
    {
        lock (_sync)
        {
            ResetIfNewDay();
            return _usedToday;
        }
    }

    public int GetDailyLimit() => demoOptions.Value.DailyLiveInferenceQuota;

    private void ResetIfNewDay()
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        if (today != _currentDay)
        {
            _currentDay = today;
            _usedToday = 0;
        }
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
