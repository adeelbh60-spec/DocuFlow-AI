using System.Data;
using DocuFlow.Application.Abstractions;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocuFlow.Infrastructure.Persistence;

public sealed class PostgresExtractionQueue(
    DocuFlowDbContext dbContext,
    IClock clock) : IExtractionQueue
{
    private static readonly SemaphoreSlim SqliteClaimLock = new(1, 1);

    public async Task<ExtractionJob> EnqueueAsync(
        Guid documentId,
        int maxAttempts,
        CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var job = new ExtractionJob
        {
            DocumentId = documentId,
            Status = ExtractionJobStatus.Pending,
            AttemptCount = 0,
            MaxAttempts = Math.Max(1, maxAttempts),
            CreatedAt = now,
            NextAttemptAt = now
        };

        dbContext.ExtractionJobs.Add(job);
        await dbContext.SaveChangesAsync(cancellationToken);
        return job;
    }

    public async Task<ExtractionJob?> ClaimNextPendingJobAsync(
        string workerId,
        CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var isPostgres = dbContext.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

        if (isPostgres)
        {
            var strategy = dbContext.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

                // Atomic job claiming in PostgreSQL using FOR UPDATE SKIP LOCKED
                var candidate = await dbContext.ExtractionJobs
                    .FromSqlInterpolated($"""
                        SELECT *
                        FROM extraction_jobs
                        WHERE "Status" = 'Pending' AND "NextAttemptAt" <= {now}
                        ORDER BY "NextAttemptAt" ASC, "CreatedAt" ASC
                        FOR UPDATE SKIP LOCKED
                        LIMIT 1
                        """)
                    .FirstOrDefaultAsync(cancellationToken);

                if (candidate is null)
                {
                    await tx.CommitAsync(cancellationToken);
                    return null;
                }

                candidate.Claim(workerId, now);
                await dbContext.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                return candidate;
            });
        }

        // Relational fallback (e.g. SQLite integration tests) protected by in-process semaphore
        await SqliteClaimLock.WaitAsync(cancellationToken);
        try
        {
            var candidate = await dbContext.ExtractionJobs
                .Where(j => j.Status == ExtractionJobStatus.Pending && j.NextAttemptAt <= now)
                .OrderBy(j => j.NextAttemptAt)
                .ThenBy(j => j.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (candidate is null)
            {
                return null;
            }

            candidate.Claim(workerId, now);
            await dbContext.SaveChangesAsync(cancellationToken);
            return candidate;
        }
        finally
        {
            SqliteClaimLock.Release();
        }
    }

    public async Task CompleteJobAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var job = await dbContext.ExtractionJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        job.Complete(clock.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> FailOrRetryJobAsync(
        Guid jobId,
        string errorMessage,
        TimeSpan retryDelay,
        bool allowRetry = true,
        CancellationToken cancellationToken = default)
    {
        var job = await dbContext.ExtractionJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null)
        {
            return false;
        }

        var willRetry = job.RecordFailureOrScheduleRetry(errorMessage, clock.UtcNow, retryDelay, allowRetry);
        await dbContext.SaveChangesAsync(cancellationToken);
        return willRetry;
    }

    public async Task<int> ReclaimStaleJobsAsync(TimeSpan staleThreshold, CancellationToken cancellationToken = default)
    {
        var cutoff = clock.UtcNow.Subtract(staleThreshold);
        var staleJobs = await dbContext.ExtractionJobs
            .Where(j => j.Status == ExtractionJobStatus.Processing && j.LockedAt != null && j.LockedAt <= cutoff)
            .ToListAsync(cancellationToken);

        foreach (var job in staleJobs)
        {
            job.RecordFailureOrScheduleRetry(
                "Reclaimed stale processing lock after worker restart or timeout.",
                clock.UtcNow,
                TimeSpan.FromSeconds(2));
        }

        if (staleJobs.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return staleJobs.Count;
    }
}
