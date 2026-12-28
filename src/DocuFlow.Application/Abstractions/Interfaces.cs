using DocuFlow.Application.Contracts;
using DocuFlow.Application.DTOs;
using DocuFlow.Domain.Entities;

namespace DocuFlow.Application.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public interface ICurrentUser
{
    string UserId { get; }
    string DisplayName { get; }
    string IpAddress { get; }
    bool IsAuthenticated { get; }
}

public interface IDocumentStorage
{
    Task<string> SaveAsync(string safeFileName, Stream content, CancellationToken cancellationToken = default);
    Task SaveAtPathAsync(string storagePath, Stream content, CancellationToken cancellationToken = default);
    Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(string storagePath, CancellationToken cancellationToken = default);
    Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default);
}

public sealed record ExtractedPageText(int PageNumber, string Text);

public sealed record RenderedPageImage(int PageNumber, string MimeType, byte[] ImageBytes);

public sealed record ValidatedUploadHeader(
    string CanonicalContentType,
    string CanonicalExtension,
    int PageCount);

public sealed record PreparedDocumentContent(
    Guid DocumentId,
    string OriginalFileName,
    string ContentType,
    int PageCount,
    IReadOnlyList<ExtractedPageText> PagesText,
    bool HasSufficientDigitalText,
    IReadOnlyList<RenderedPageImage> VisionImages);

public interface IDocumentContentExtractor
{
    ValidatedUploadHeader ValidateAndInspect(string originalFileName, byte[] fileBytes);
    Task<PreparedDocumentContent> PrepareForExtractionAsync(
        Document document,
        Stream fileStream,
        CancellationToken cancellationToken = default);
}

public sealed record ExtractionProviderRequest(
    Document Document,
    PreparedDocumentContent Content,
    string FileHashSha256);

public sealed record ExtractionProviderResult(
    ExtractedInvoiceSchema ExtractedData,
    string RawJson,
    string ProviderName,
    string ModelName,
    bool IsRecordedDemo,
    int? PromptTokens,
    int? CompletionTokens,
    int? TotalTokens,
    long DurationMs);

public interface IDocumentExtractionProvider
{
    string ProviderName { get; }
    string ConfiguredModel { get; }
    bool IsLiveConfigured { get; }

    Task<ExtractionProviderResult> ExtractAsync(
        ExtractionProviderRequest request,
        CancellationToken cancellationToken = default);
}

public interface IDemoQuotaService
{
    Task<bool> TryConsumeLiveQuotaAsync(CancellationToken cancellationToken = default);
    Task RefundLiveQuotaSlotAsync(CancellationToken cancellationToken = default);
    Task RecordLiveTokensAsync(int tokensUsed, CancellationToken cancellationToken = default);
    Task<int> GetUsedTodayAsync(CancellationToken cancellationToken = default);
    int GetDailyLimit();
}

public interface IExtractionQueue
{
    Task<ExtractionJob> EnqueueAsync(Guid documentId, int maxAttempts, CancellationToken cancellationToken = default);
    Task<ExtractionJob?> ClaimNextPendingJobAsync(string workerId, CancellationToken cancellationToken = default);
    Task CompleteJobAsync(Guid jobId, CancellationToken cancellationToken = default);
    Task<bool> FailOrRetryJobAsync(Guid jobId, string errorMessage, TimeSpan retryDelay, bool allowRetry = true, CancellationToken cancellationToken = default);
    Task<int> ReclaimStaleJobsAsync(TimeSpan staleThreshold, CancellationToken cancellationToken = default);
}

public interface IDocumentRepository
{
    Task AddAsync(Document document, CancellationToken cancellationToken = default);
    Task<Document?> GetByIdAsync(Guid id, bool includeDetails = true, CancellationToken cancellationToken = default);
    Task<Document?> FindFirstByHashAsync(string sha256Hash, Guid? excludeDocumentId = null, string? viewerUserId = null, CancellationToken cancellationToken = default);
    Task<Guid?> FindDuplicateInvoiceAsync(string? supplierName, string? invoiceNumber, Guid excludeDocumentId, string? viewerUserId = null, CancellationToken cancellationToken = default);
    Task<PagedResultDto<DocumentListItemDto>> GetPagedAsync(DocumentQueryRequest query, string viewerUserId, CancellationToken cancellationToken = default);
    Task UpdateAsync(Document document, CancellationToken cancellationToken = default);
    Task DeleteAsync(Document document, CancellationToken cancellationToken = default);
    Task AddAuditEntryAsync(AuditEntry auditEntry, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Document>> GetExpiredDocumentsAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);
    Task<int> CountAllAsync(CancellationToken cancellationToken = default);
}

public interface IExtractionRepository
{
    Task<ExtractionResult?> GetByDocumentIdAsync(Guid documentId, CancellationToken cancellationToken = default);
    Task SaveExtractionResultAsync(ExtractionResult result, CancellationToken cancellationToken = default);
    Task AddProcessingAttemptAsync(ProcessingAttempt attempt, CancellationToken cancellationToken = default);
    Task<PagedResultDto<ProcessingAttemptDto>> GetProcessingHistoryAsync(int page, int pageSize, string viewerUserId, CancellationToken cancellationToken = default);
    Task<DashboardSummaryDto> GetDashboardSummaryAsync(SystemStatusBannerDto systemStatus, string viewerUserId, CancellationToken cancellationToken = default);
    Task<AiAnalyticsDto> GetAiAnalyticsAsync(BenchmarkSummaryDto? benchmarkReport, string viewerUserId, CancellationToken cancellationToken = default);
}

public interface IBenchmarkReportReader
{
    Task<BenchmarkSummaryDto?> ReadLatestBenchmarkAsync(CancellationToken cancellationToken = default);
}
