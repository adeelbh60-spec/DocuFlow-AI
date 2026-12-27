namespace DocuFlow.Application.DTOs;

public sealed record ExtractionResultDto(
    Guid Id,
    Guid DocumentId,
    string DetectedDocumentType,
    InvoiceDto? Invoice,
    string ValidationOutcome,
    IReadOnlyList<ValidationFindingDto> ValidationFindings,
    IReadOnlyList<string> AiMissingFields,
    IReadOnlyList<string> AiWarnings,
    IReadOnlyList<string> CorrectedFields,
    string ProviderName,
    string ModelName,
    bool IsRecordedDemo,
    int? PromptTokens,
    int? CompletionTokens,
    int? TotalTokens,
    long ProcessingDurationMs,
    bool HasHumanCorrections,
    bool IsApproved,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAt,
    string? ReviewNotes,
    string RawAiResponseJson,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record PartyDto(
    string? Name,
    string? Address,
    string? TaxId,
    string? Email);

public sealed record InvoiceLineItemDto(
    Guid? Id,
    int LineNumber,
    string? Description,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TaxRate,
    decimal? TaxAmount,
    decimal? Total,
    bool IsHumanCorrected);

public sealed record InvoiceDto(
    string? InvoiceNumber,
    string? InvoiceDate,
    string? DueDate,
    PartyDto Supplier,
    PartyDto Customer,
    string? Currency,
    IReadOnlyList<InvoiceLineItemDto> LineItems,
    decimal? Subtotal,
    decimal? TaxAmount,
    decimal? Discount,
    decimal? Total,
    string? PaymentTerms,
    string? PaymentReference);

public sealed record ValidationFindingDto(
    string RuleCode,
    string? FieldPath,
    string Severity,
    string Message);

public sealed record ReviewExtractionRequest(
    string? DocumentType,
    string? InvoiceNumber,
    string? InvoiceDate,
    string? DueDate,
    PartyDto? Supplier,
    PartyDto? Customer,
    string? Currency,
    List<ReviewLineItemInput>? LineItems,
    decimal? Subtotal,
    decimal? TaxAmount,
    decimal? Discount,
    decimal? Total,
    string? PaymentTerms,
    string? PaymentReference,
    string? ReviewNotes,
    bool Approve = false);

public sealed record ReviewLineItemInput(
    string? Description,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TaxRate,
    decimal? TaxAmount,
    decimal? Total);

public sealed record ExportFileDto(
    string FileName,
    string ContentType,
    byte[] Content);
