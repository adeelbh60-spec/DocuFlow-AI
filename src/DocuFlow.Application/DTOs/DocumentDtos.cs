namespace DocuFlow.Application.DTOs;

public sealed record UploadDocumentCommand(
    string FileName,
    string DeclaredContentType,
    long FileSizeBytes,
    Stream ContentStream);

public sealed record UploadDocumentResponseDto(
    Guid Id,
    string OriginalFileName,
    string ContentType,
    long FileSizeBytes,
    int PageCount,
    string Status,
    bool IsDuplicate,
    Guid? DuplicateOfDocumentId,
    DateTimeOffset CreatedAt);

public sealed record DocumentQueryRequest(
    int Page = 1,
    int PageSize = 15,
    string? Search = null,
    string? Status = null,
    string? DocumentType = null,
    string SortBy = "createdAt",
    string SortDirection = "desc");

public sealed record PagedResultDto<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record DocumentListItemDto(
    Guid Id,
    string OriginalFileName,
    string ContentType,
    long FileSizeBytes,
    int PageCount,
    string DocumentType,
    string Status,
    string? SupplierName,
    string? InvoiceNumber,
    string? Currency,
    decimal? TotalAmount,
    string? ValidationOutcome,
    int WarningCount,
    int ErrorCount,
    bool IsDuplicate,
    bool IsDemoDocument,
    bool IsRecordedResult,
    bool HasHumanCorrections,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ProcessedAt);

public sealed record DocumentDetailDto(
    Guid Id,
    string OriginalFileName,
    string ContentType,
    long FileSizeBytes,
    string FileHashSha256,
    int PageCount,
    string DocumentType,
    string Status,
    bool IsDuplicate,
    Guid? DuplicateOfDocumentId,
    bool IsDemoDocument,
    bool IsRecordedResult,
    string? FailureReason,
    string UploadedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ProcessedAt,
    ExtractionResultDto? Extraction,
    IReadOnlyList<ProcessingAttemptDto> ProcessingAttempts,
    IReadOnlyList<AuditEntryDto> AuditHistory);

public sealed record AuditEntryDto(
    Guid Id,
    string Action,
    string Actor,
    string Summary,
    string? ChangesJson,
    DateTimeOffset CreatedAt);
