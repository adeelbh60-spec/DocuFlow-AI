using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocuFlow.Infrastructure.BackgroundJobs;

public sealed class ExtractionWorkerService(
    IServiceScopeFactory scopeFactory,
    IOptions<BackgroundWorkerOptions> workerOptions,
    ILogger<ExtractionWorkerService> logger) : BackgroundService
{
    private readonly string _workerInstanceId = $"worker-{Environment.MachineName}-{Guid.NewGuid().ToString("N")[..8]}";
    private DateTimeOffset _lastMaintenanceRun = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var cfg = workerOptions.Value;
        if (!cfg.Enabled)
        {
            logger.LogInformation("Background extraction worker is disabled via configuration.");
            return;
        }

        int maxConcurrency = Math.Clamp(cfg.MaxConcurrency, 1, 16);
        using var concurrencyGate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        var activeTasks = new List<Task>();

        logger.LogInformation(
            "Started durable ExtractionWorkerService. WorkerId={WorkerId} MaxConcurrency={MaxConcurrency}",
            _workerInstanceId,
            maxConcurrency);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunPeriodicMaintenanceIfDueAsync(cfg, stoppingToken);

                // Clean up completed tasks
                activeTasks.RemoveAll(t => t.IsCompleted);

                await concurrencyGate.WaitAsync(stoppingToken);

                var claimedJob = await TryClaimJobAsync(stoppingToken);
                if (claimedJob is null)
                {
                    concurrencyGate.Release();
                    await Task.Delay(Math.Max(250, cfg.PollIntervalMilliseconds), stoppingToken);
                    continue;
                }

                var task = Task.Run(async () =>
                {
                    try
                    {
                        await ProcessClaimedJobAsync(claimedJob.Id, claimedJob.DocumentId, claimedJob.AttemptCount, stoppingToken);
                    }
                    finally
                    {
                        concurrencyGate.Release();
                    }
                }, stoppingToken);

                activeTasks.Add(task);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error in background job polling loop.");
                await Task.Delay(2000, stoppingToken);
            }
        }

        if (activeTasks.Count > 0)
        {
            await Task.WhenAll(activeTasks);
        }
    }

    private async Task<DocuFlow.Domain.Entities.ExtractionJob?> TryClaimJobAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<IExtractionQueue>();
        return await queue.ClaimNextPendingJobAsync(_workerInstanceId, cancellationToken);
    }

    private async Task ProcessClaimedJobAsync(
        Guid jobId,
        Guid documentId,
        int attemptNumber,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var processUseCase = scope.ServiceProvider.GetRequiredService<ProcessDocumentUseCase>();
        var queue = scope.ServiceProvider.GetRequiredService<IExtractionQueue>();

        var outcome = await processUseCase.ExecuteAsync(documentId, jobId, attemptNumber, cancellationToken);
        if (outcome.Succeeded)
        {
            await queue.CompleteJobAsync(jobId, cancellationToken);
            return;
        }

        var baseDelay = Math.Max(1, workerOptions.Value.BaseRetryDelaySeconds);
        var expSeconds = Math.Min(120, baseDelay * Math.Pow(2, Math.Max(0, attemptNumber - 1)));
        var jitterSeconds = Random.Shared.NextDouble() * Math.Min(3.0, baseDelay * 0.25);
        var backoffSeconds = expSeconds + jitterSeconds;

        if (outcome.SuggestedRetryDelay is { TotalSeconds: > 0 } providerDelay)
        {
            backoffSeconds = Math.Max(backoffSeconds, providerDelay.TotalSeconds + jitterSeconds);
        }

        var willRetry = await queue.FailOrRetryJobAsync(
            jobId,
            outcome.ErrorMessage ?? "Extraction failed.",
            TimeSpan.FromSeconds(backoffSeconds),
            allowRetry: true,
            cancellationToken);

        if (!willRetry)
        {
            await processUseCase.MarkDocumentTerminalFailureAsync(
                documentId,
                outcome.ErrorMessage ?? "Maximum extraction retry attempts exceeded.",
                cancellationToken);
        }
    }

    private async Task RunPeriodicMaintenanceIfDueAsync(
        BackgroundWorkerOptions cfg,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        if ((now - _lastMaintenanceRun).TotalMinutes < Math.Max(1, cfg.CleanupIntervalMinutes))
        {
            return;
        }

        _lastMaintenanceRun = now;

        using var scope = scopeFactory.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<IExtractionQueue>();
        var docRepo = scope.ServiceProvider.GetRequiredService<IDocumentRepository>();
        var storage = scope.ServiceProvider.GetRequiredService<IDocumentStorage>();

        var reclaimed = await queue.ReclaimStaleJobsAsync(TimeSpan.FromMinutes(Math.Max(1, cfg.StaleJobTimeoutMinutes)), cancellationToken);
        if (reclaimed > 0)
        {
            logger.LogWarning("Reclaimed {Count} stale extraction job(s).", reclaimed);
        }

        var expiredDocs = await docRepo.GetExpiredDocumentsAsync(now, cancellationToken);
        foreach (var doc in expiredDocs)
        {
            try
            {
                await storage.DeleteAsync(doc.StoragePath, cancellationToken);
                await docRepo.DeleteAsync(doc, cancellationToken);
                logger.LogInformation("Cleaned up expired temporary demo document. DocumentId={DocumentId}", doc.Id);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to clean up expired DocumentId={DocumentId}", doc.Id);
            }
        }
    }
}
