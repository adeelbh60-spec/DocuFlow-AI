using DocuFlow.Domain.Enums;

namespace DocuFlow.Domain.Entities;

public class ExtractionResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public DocumentType DetectedDocumentType { get; set; } = DocumentType.Invoice;

    /// <summary>
    /// Immutable raw JSON returned by the extraction provider. Never silently overwritten.
    /// </summary>
    public string RawAiResponseJson { get; set; } = "{}";

    public Invoice? Invoice { get; set; }
    public List<ValidationFinding> ValidationFindings { get; set; } = [];
    public ValidationOutcome ValidationOutcome { get; set; } = ValidationOutcome.Valid;

    public List<string> AiMissingFields { get; set; } = [];
    public List<string> AiWarnings { get; set; } = [];
    public List<string> CorrectedFields { get; set; } = [];

    public string ProviderName { get; set; } = string.Empty;
    public string ModelName { get; set; } = string.Empty;
    public bool IsRecordedDemo { get; set; }
    public int? PromptTokens { get; set; }
    public int? CompletionTokens { get; set; }
    public int? TotalTokens { get; set; }
    public long ProcessingDurationMs { get; set; }

    public bool HasHumanCorrections { get; set; }
    public bool IsApproved { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNotes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class ValidationFinding
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ExtractionResultId { get; set; }
    public string RuleCode { get; set; } = string.Empty;
    public string? FieldPath { get; set; }
    public ValidationSeverity Severity { get; set; }
    public string Message { get; set; } = string.Empty;
}
