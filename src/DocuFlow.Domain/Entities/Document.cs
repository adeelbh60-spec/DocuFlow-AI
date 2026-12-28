using DocuFlow.Domain.Enums;

namespace DocuFlow.Domain.Entities;

public class Document
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public string FileHashSha256 { get; set; } = string.Empty;
    public int PageCount { get; set; } = 1;
    public DocumentType DocumentType { get; set; } = DocumentType.Unknown;
    public DocumentStatus Status { get; set; } = DocumentStatus.Uploaded;
    public bool IsDuplicate { get; set; }
    public Guid? DuplicateOfDocumentId { get; set; }
    public bool IsDemoDocument { get; set; }
    public bool IsRecordedResult { get; set; }
    public string? FailureReason { get; set; }
    public string UploadedBy { get; set; } = "anonymous";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }

    public ExtractionResult? ExtractionResult { get; set; }
    public List<ExtractionJob> Jobs { get; set; } = [];
    public List<ProcessingAttempt> ProcessingAttempts { get; set; } = [];
    public List<AuditEntry> AuditEntries { get; set; } = [];

    public bool CanBeAccessedBy(string userId) =>
        IsDemoDocument || string.Equals(UploadedBy, userId, StringComparison.Ordinal);

    public void MarkQueued(DateTimeOffset now)
    {
        Status = DocumentStatus.Queued;
        FailureReason = null;
        UpdatedAt = now;
    }

    public void MarkProcessing(DateTimeOffset now)
    {
        Status = DocumentStatus.Processing;
        FailureReason = null;
        UpdatedAt = now;
    }

    public void CompleteExtraction(
        DocumentType detectedType,
        ValidationOutcome outcome,
        bool isRecordedResult,
        DateTimeOffset now)
    {
        DocumentType = detectedType == DocumentType.Unknown ? DocumentType.Invoice : detectedType;
        IsRecordedResult = isRecordedResult;
        FailureReason = null;
        ProcessedAt = now;
        UpdatedAt = now;

        Status = outcome is ValidationOutcome.Error or ValidationOutcome.NeedsHumanReview
            ? DocumentStatus.NeedsReview
            : DocumentStatus.Completed;
    }

    public void MarkReviewed(ValidationOutcome outcome, bool approve, DateTimeOffset now)
    {
        UpdatedAt = now;
        if (approve)
        {
            Status = DocumentStatus.Approved;
            return;
        }

        Status = outcome is ValidationOutcome.Error or ValidationOutcome.NeedsHumanReview
            ? DocumentStatus.NeedsReview
            : DocumentStatus.Completed;
    }

    public void MarkFailed(string reason, DateTimeOffset now)
    {
        Status = DocumentStatus.Failed;
        FailureReason = string.IsNullOrWhiteSpace(reason) ? "Document extraction failed." : reason;
        UpdatedAt = now;
    }
}
