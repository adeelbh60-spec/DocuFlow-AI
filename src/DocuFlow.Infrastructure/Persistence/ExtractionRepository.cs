using DocuFlow.Application.Abstractions;
using DocuFlow.Application.DTOs;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace DocuFlow.Infrastructure.Persistence;

public sealed class ExtractionRepository(DocuFlowDbContext dbContext) : IExtractionRepository
{
    public Task<ExtractionResult?> GetByDocumentIdAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        return dbContext.ExtractionResults
            .AsSplitQuery()
            .Include(er => er.Invoice!)
                .ThenInclude(inv => inv.LineItems)
            .Include(er => er.ValidationFindings)
            .FirstOrDefaultAsync(er => er.DocumentId == documentId, cancellationToken);
    }

    public async Task SaveExtractionResultAsync(ExtractionResult result, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.ExtractionResults
            .AsSplitQuery()
            .Include(er => er.Invoice!)
                .ThenInclude(inv => inv.LineItems)
            .Include(er => er.ValidationFindings)
            .FirstOrDefaultAsync(er => er.DocumentId == result.DocumentId, cancellationToken);

        if (existing is null)
        {
            dbContext.ExtractionResults.Add(result);
        }
        else if (!ReferenceEquals(existing, result))
        {
            dbContext.ExtractionResults.Remove(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ExtractionResults.Add(result);
        }
        else
        {
            // Updating tracked entity in-place (e.g. ReviewExtractionUseCase)
            var currentFindings = await dbContext.ValidationFindings
                .Where(vf => vf.ExtractionResultId == existing.Id)
                .ToListAsync(cancellationToken);
            dbContext.ValidationFindings.RemoveRange(currentFindings);
            dbContext.ValidationFindings.AddRange(result.ValidationFindings);

            if (existing.Invoice is not null)
            {
                var currentItems = await dbContext.InvoiceLineItems
                    .Where(li => li.InvoiceId == existing.Invoice.Id)
                    .ToListAsync(cancellationToken);
                dbContext.InvoiceLineItems.RemoveRange(currentItems);
                dbContext.InvoiceLineItems.AddRange(existing.Invoice.LineItems);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddProcessingAttemptAsync(ProcessingAttempt attempt, CancellationToken cancellationToken = default)
    {
        dbContext.ProcessingAttempts.Add(attempt);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedResultDto<ProcessingAttemptDto>> GetProcessingHistoryAsync(
        int page,
        int pageSize,
        string viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var query = from attempt in dbContext.ProcessingAttempts.AsNoTracking()
                    join doc in dbContext.Documents.AsNoTracking() on attempt.DocumentId equals doc.Id
                    where doc.IsDemoDocument || doc.UploadedBy == viewerUserId
                    orderby attempt.StartedAt descending
                    select new ProcessingAttemptDto(
                        attempt.Id,
                        attempt.DocumentId,
                        doc.OriginalFileName,
                        attempt.AttemptNumber,
                        attempt.ProviderName,
                        attempt.ModelName,
                        attempt.IsSuccess,
                        attempt.IsRecordedDemo,
                        attempt.StartedAt,
                        attempt.CompletedAt,
                        attempt.DurationMs,
                        attempt.PromptTokens,
                        attempt.CompletionTokens,
                        attempt.TotalTokens,
                        attempt.ErrorMessage,
                        attempt.ValidationOutcome != null ? attempt.ValidationOutcome.ToString() : null);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        return new PagedResultDto<ProcessingAttemptDto>(items, page, pageSize, totalCount, totalPages);
    }

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(
        SystemStatusBannerDto systemStatus,
        string viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var visibleDocsQuery = dbContext.Documents
            .AsNoTracking()
            .Where(d => d.IsDemoDocument || d.UploadedBy == viewerUserId);

        var docs = await visibleDocsQuery
            .Select(d => new
            {
                d.Status,
                d.IsDemoDocument,
                d.IsRecordedResult,
                d.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var extractionStats = await (
            from er in dbContext.ExtractionResults.AsNoTracking()
            join d in visibleDocsQuery on er.DocumentId equals d.Id
            select new { er.ProcessingDurationMs, Tokens = er.TotalTokens ?? 0 }
        ).ToListAsync(cancellationToken);

        int totalDocs = docs.Count;
        int completed = docs.Count(d => d.Status is DocumentStatus.Completed or DocumentStatus.Approved);
        int pending = docs.Count(d => d.Status is DocumentStatus.Uploaded or DocumentStatus.Queued or DocumentStatus.Processing);
        int failed = docs.Count(d => d.Status == DocumentStatus.Failed);
        int needsReview = docs.Count(d => d.Status == DocumentStatus.NeedsReview);
        int approved = docs.Count(d => d.Status == DocumentStatus.Approved);
        int demoDocs = docs.Count(d => d.IsDemoDocument || d.IsRecordedResult);
        int liveDocs = docs.Count(d => !d.IsDemoDocument && !d.IsRecordedResult && d.Status is DocumentStatus.Completed or DocumentStatus.NeedsReview or DocumentStatus.Approved);

        double avgDuration = extractionStats.Count > 0
            ? Math.Round(extractionStats.Average(x => x.ProcessingDurationMs), 1)
            : 0;
        long totalTokens = extractionStats.Sum(x => (long)x.Tokens);

        // Last 7 days activity
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var activityPoints = new List<DailyActivityPointDto>(7);
        for (int offset = 6; offset >= 0; offset--)
        {
            var day = today.AddDays(-offset);
            var dayDocs = docs.Where(d => DateOnly.FromDateTime(d.CreatedAt.UtcDateTime) == day).ToList();
            activityPoints.Add(new DailyActivityPointDto(
                day.ToString("yyyy-MM-dd"),
                Uploaded: dayDocs.Count,
                Completed: dayDocs.Count(d => d.Status is DocumentStatus.Completed or DocumentStatus.Approved),
                NeedsReview: dayDocs.Count(d => d.Status == DocumentStatus.NeedsReview),
                Failed: dayDocs.Count(d => d.Status == DocumentStatus.Failed)));
        }

        var recentDocs = await visibleDocsQuery
            .Include(d => d.ExtractionResult!)
                .ThenInclude(er => er.Invoice)
            .Include(d => d.ExtractionResult!)
                .ThenInclude(er => er.ValidationFindings)
            .OrderByDescending(d => d.CreatedAt)
            .Take(6)
            .Select(d => new DocumentListItemDto(
                d.Id,
                d.OriginalFileName,
                d.ContentType,
                d.FileSizeBytes,
                d.PageCount,
                d.DocumentType.ToString(),
                d.Status.ToString(),
                d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Supplier.Name : null,
                d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.InvoiceNumber : null,
                d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Currency : null,
                d.ExtractionResult != null && d.ExtractionResult.Invoice != null ? d.ExtractionResult.Invoice.Total : null,
                d.ExtractionResult != null ? d.ExtractionResult.ValidationOutcome.ToString() : null,
                d.ExtractionResult != null ? d.ExtractionResult.ValidationFindings.Count(f => f.Severity == ValidationSeverity.Warning) : 0,
                d.ExtractionResult != null ? d.ExtractionResult.ValidationFindings.Count(f => f.Severity == ValidationSeverity.Error) : 0,
                d.IsDuplicate,
                d.IsDemoDocument,
                d.IsRecordedResult,
                d.ExtractionResult != null && d.ExtractionResult.HasHumanCorrections,
                d.CreatedAt,
                d.ProcessedAt))
            .ToListAsync(cancellationToken);

        return new DashboardSummaryDto(
            totalDocs,
            completed,
            pending,
            failed,
            needsReview,
            approved,
            avgDuration,
            totalTokens,
            demoDocs,
            liveDocs,
            systemStatus,
            activityPoints,
            recentDocs);
    }

    public async Task<AiAnalyticsDto> GetAiAnalyticsAsync(
        BenchmarkSummaryDto? benchmarkReport,
        string viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var visibleDocIds = dbContext.Documents
            .AsNoTracking()
            .Where(d => d.IsDemoDocument || d.UploadedBy == viewerUserId)
            .Select(d => d.Id);

        var attempts = await dbContext.ProcessingAttempts
            .AsNoTracking()
            .Where(a => visibleDocIds.Contains(a.DocumentId))
            .ToListAsync(cancellationToken);

        var visibleExtractionIds = dbContext.ExtractionResults
            .AsNoTracking()
            .Where(er => visibleDocIds.Contains(er.DocumentId))
            .Select(er => er.Id);

        var extractions = await dbContext.ExtractionResults
            .AsNoTracking()
            .Where(er => visibleDocIds.Contains(er.DocumentId))
            .Select(er => er.ValidationOutcome)
            .ToListAsync(cancellationToken);

        var rawFindings = await dbContext.ValidationFindings
            .AsNoTracking()
            .Where(f => visibleExtractionIds.Contains(f.ExtractionResultId) && f.Severity != ValidationSeverity.Info)
            .GroupBy(f => new { f.RuleCode, f.Severity })
            .Select(g => new
            {
                g.Key.RuleCode,
                g.Key.Severity,
                Count = g.Count()
            })
            .OrderByDescending(x => x.Count)
            .Take(10)
            .ToListAsync(cancellationToken);

        var findings = rawFindings
            .Select(x => new ValidationFailureStatDto(x.RuleCode, x.Severity.ToString(), x.Count))
            .ToList();

        int totalAttempts = attempts.Count;
        int succeeded = attempts.Count(a => a.IsSuccess);
        int failed = totalAttempts - succeeded;
        double successRate = totalAttempts > 0 ? Math.Round((succeeded * 100.0) / totalAttempts, 1) : 0;

        int cleanValidations = extractions.Count(o => o is ValidationOutcome.Valid or ValidationOutcome.Warning);
        double validationCleanRate = extractions.Count > 0
            ? Math.Round((cleanValidations * 100.0) / extractions.Count, 1)
            : 0;

        double avgLatency = attempts.Count > 0
            ? Math.Round(attempts.Average(a => a.DurationMs), 1)
            : 0;

        long promptTokens = attempts.Sum(a => (long)(a.PromptTokens ?? 0));
        long completionTokens = attempts.Sum(a => (long)(a.CompletionTokens ?? 0));
        long totalTokens = attempts.Sum(a => (long)(a.TotalTokens ?? 0));

        var modelBreakdown = attempts
            .GroupBy(a => new { a.ProviderName, a.ModelName, a.IsRecordedDemo })
            .Select(g => new ModelPerformanceDto(
                g.Key.ProviderName,
                g.Key.ModelName,
                g.Key.IsRecordedDemo,
                g.Count(),
                g.Count(x => x.IsSuccess),
                Math.Round(g.Average(x => x.DurationMs), 1),
                g.Sum(x => (long)(x.TotalTokens ?? 0))))
            .OrderByDescending(m => m.AttemptCount)
            .ToList();

        return new AiAnalyticsDto(
            totalAttempts,
            succeeded,
            failed,
            successRate,
            validationCleanRate,
            avgLatency,
            promptTokens,
            completionTokens,
            totalTokens,
            modelBreakdown,
            findings,
            benchmarkReport);
    }
}
