using DocuFlow.Application.DTOs;
using DocuFlow.Domain.Entities;

namespace DocuFlow.Application.Mappings;

public static class DtoMapper
{
    public static DocumentDetailDto ToDetailDto(Document document)
    {
        return new DocumentDetailDto(
            document.Id,
            document.OriginalFileName,
            document.ContentType,
            document.FileSizeBytes,
            document.FileHashSha256,
            document.PageCount,
            document.DocumentType.ToString(),
            document.Status.ToString(),
            document.IsDuplicate,
            document.DuplicateOfDocumentId,
            document.IsDemoDocument,
            document.IsRecordedResult,
            document.FailureReason,
            document.UploadedBy,
            document.CreatedAt,
            document.UpdatedAt,
            document.ProcessedAt,
            document.ExtractionResult is null ? null : ToExtractionDto(document.ExtractionResult),
            document.ProcessingAttempts
                .OrderByDescending(a => a.StartedAt)
                .Select(a => ToAttemptDto(a, document.OriginalFileName))
                .ToList(),
            document.AuditEntries
                .OrderByDescending(a => a.CreatedAt)
                .Select(a => new AuditEntryDto(a.Id, a.Action, a.Actor, a.Summary, a.ChangesJson, a.CreatedAt))
                .ToList());
    }

    public static ExtractionResultDto ToExtractionDto(ExtractionResult result)
    {
        return new ExtractionResultDto(
            result.Id,
            result.DocumentId,
            result.DetectedDocumentType.ToString(),
            result.Invoice is null ? null : ToInvoiceDto(result.Invoice),
            result.ValidationOutcome.ToString(),
            result.ValidationFindings
                .Select(f => new ValidationFindingDto(f.RuleCode, f.FieldPath, f.Severity.ToString(), f.Message))
                .ToList(),
            result.AiMissingFields,
            result.AiWarnings,
            result.CorrectedFields,
            result.ProviderName,
            result.ModelName,
            result.IsRecordedDemo,
            result.PromptTokens,
            result.CompletionTokens,
            result.TotalTokens,
            result.ProcessingDurationMs,
            result.HasHumanCorrections,
            result.IsApproved,
            result.ReviewedBy,
            result.ReviewedAt,
            result.ReviewNotes,
            result.RawAiResponseJson,
            result.CreatedAt,
            result.UpdatedAt);
    }

    public static InvoiceDto ToInvoiceDto(Invoice invoice)
    {
        return new InvoiceDto(
            invoice.InvoiceNumber,
            invoice.InvoiceDate?.ToString("yyyy-MM-dd") ?? invoice.RawInvoiceDate,
            invoice.DueDate?.ToString("yyyy-MM-dd") ?? invoice.RawDueDate,
            new PartyDto(
                invoice.Supplier.Name,
                invoice.Supplier.Address,
                invoice.Supplier.TaxId,
                invoice.Supplier.Email),
            new PartyDto(
                invoice.Customer.Name,
                invoice.Customer.Address,
                invoice.Customer.TaxId,
                invoice.Customer.Email),
            invoice.Currency,
            invoice.LineItems
                .OrderBy(li => li.LineNumber)
                .Select(li => new InvoiceLineItemDto(
                    li.Id,
                    li.LineNumber,
                    li.Description,
                    li.Quantity,
                    li.UnitPrice,
                    li.TaxRate,
                    li.TaxAmount,
                    li.Total,
                    li.IsHumanCorrected))
                .ToList(),
            invoice.Subtotal,
            invoice.TaxAmount,
            invoice.Discount,
            invoice.Total,
            invoice.PaymentTerms,
            invoice.PaymentReference);
    }

    public static ProcessingAttemptDto ToAttemptDto(ProcessingAttempt attempt, string documentName)
    {
        return new ProcessingAttemptDto(
            attempt.Id,
            attempt.DocumentId,
            documentName,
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
            attempt.ValidationOutcome?.ToString());
    }
}
