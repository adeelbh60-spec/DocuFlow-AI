using System.Globalization;
using System.Text;
using System.Text.Json;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.DTOs;
using DocuFlow.Application.Mappings;
using DocuFlow.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocuFlow.Application.UseCases;

public sealed class DeleteDocumentUseCase(
    IDocumentRepository documentRepository,
    IDocumentStorage documentStorage,
    ICurrentUser currentUser,
    IOptions<DemoModeOptions> demoOptions,
    ILogger<DeleteDocumentUseCase> logger)
{
    public async Task ExecuteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var document = await documentRepository.GetByIdAsync(id, includeDetails: false, cancellationToken);
        if (document is null || !document.CanBeAccessedBy(currentUser.UserId))
        {
            throw new NotFoundException("Document", id);
        }

        if (document.IsDemoDocument
            && demoOptions.Value.Enabled
            && demoOptions.Value.ProtectSeededDocumentsFromDeletion)
        {
            throw new ForbiddenOperationException(
                "Preloaded demo sample documents are read-only from deletion in public demo mode. Upload your own document to test deletion.");
        }

        await documentStorage.DeleteAsync(document.StoragePath, cancellationToken);
        await documentRepository.DeleteAsync(document, cancellationToken);

        logger.LogInformation("Deleted document and storage object. DocumentId={DocumentId}", id);
    }
}

public sealed class ExportExtractionUseCase(
    IDocumentRepository documentRepository,
    IExtractionRepository extractionRepository,
    ICurrentUser currentUser,
    IClock clock)
{
    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<ExportFileDto> ExecuteAsync(
        Guid documentId,
        string format,
        CancellationToken cancellationToken = default)
    {
        var normalizedFormat = (format ?? "json").Trim().ToLowerInvariant();
        if (normalizedFormat is not ("json" or "csv"))
        {
            throw new ValidationAppException("Export format must be either 'json' or 'csv'.");
        }

        var document = await documentRepository.GetByIdAsync(documentId, includeDetails: false, cancellationToken);
        if (document is null || !document.CanBeAccessedBy(currentUser.UserId))
        {
            throw new NotFoundException("Document", documentId);
        }

        var extraction = await extractionRepository.GetByDocumentIdAsync(documentId, cancellationToken)
            ?? throw new ConflictAppException("Document has no completed extraction result to export.");

        var baseName = Path.GetFileNameWithoutExtension(document.OriginalFileName);
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = $"document-{document.Id:N}";
        }

        ExportFileDto exportFile = normalizedFormat == "csv"
            ? BuildCsvExport(document, extraction, baseName)
            : BuildJsonExport(document, extraction, baseName);

        await documentRepository.AddAuditEntryAsync(new AuditEntry
        {
            DocumentId = document.Id,
            Action = "DocumentExported",
            Actor = currentUser.UserId,
            Summary = $"Exported extraction data as {normalizedFormat.ToUpperInvariant()}.",
            CreatedAt = clock.UtcNow
        }, cancellationToken);

        return exportFile;
    }

    private static ExportFileDto BuildJsonExport(Document document, ExtractionResult extraction, string baseName)
    {
        var payload = new
        {
            document_id = document.Id,
            original_file_name = document.OriginalFileName,
            document_type = extraction.DetectedDocumentType.ToString().ToLowerInvariant(),
            status = document.Status.ToString(),
            is_recorded_demo = extraction.IsRecordedDemo,
            has_human_corrections = extraction.HasHumanCorrections,
            corrected_fields = extraction.CorrectedFields,
            is_approved = extraction.IsApproved,
            provider = extraction.ProviderName,
            model = extraction.ModelName,
            validation_outcome = extraction.ValidationOutcome.ToString(),
            validation_findings = extraction.ValidationFindings.Select(f => new
            {
                rule_code = f.RuleCode,
                field_path = f.FieldPath,
                severity = f.Severity.ToString(),
                message = f.Message
            }),
            invoice = extraction.Invoice is null ? null : DtoMapper.ToInvoiceDto(extraction.Invoice),
            exported_at = DateTimeOffset.UtcNow
        };

        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, PrettyJsonOptions);
        return new ExportFileDto($"{baseName}-extraction.json", "application/json", bytes);
    }

    private static ExportFileDto BuildCsvExport(Document document, ExtractionResult extraction, string baseName)
    {
        var sb = new StringBuilder();
        sb.AppendLine("document_id,file_name,document_type,invoice_number,invoice_date,due_date,supplier_name,supplier_tax_id,customer_name,currency,subtotal,tax_amount,discount,invoice_total,payment_terms,line_number,line_description,line_quantity,line_unit_price,line_tax_rate,line_tax_amount,line_total,has_human_corrections,validation_outcome");

        var inv = extraction.Invoice;
        var lineItems = inv?.LineItems.OrderBy(x => x.LineNumber).ToList() ?? [];

        if (lineItems.Count == 0)
        {
            AppendCsvRow(sb, document, extraction, inv, null);
        }
        else
        {
            foreach (var item in lineItems)
            {
                AppendCsvRow(sb, document, extraction, inv, item);
            }
        }

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        return new ExportFileDto($"{baseName}-extraction.csv", "text/csv; charset=utf-8", bytes);
    }

    private static void AppendCsvRow(
        StringBuilder sb,
        Document document,
        ExtractionResult extraction,
        Invoice? inv,
        InvoiceLineItem? item)
    {
        var cells = new[]
        {
            document.Id.ToString(),
            EscapeCsv(document.OriginalFileName),
            EscapeCsv(extraction.DetectedDocumentType.ToString()),
            EscapeCsv(inv?.InvoiceNumber),
            EscapeCsv(inv?.InvoiceDate?.ToString("yyyy-MM-dd") ?? inv?.RawInvoiceDate),
            EscapeCsv(inv?.DueDate?.ToString("yyyy-MM-dd") ?? inv?.RawDueDate),
            EscapeCsv(inv?.Supplier.Name),
            EscapeCsv(inv?.Supplier.TaxId),
            EscapeCsv(inv?.Customer.Name),
            EscapeCsv(inv?.Currency),
            FormatDecimal(inv?.Subtotal),
            FormatDecimal(inv?.TaxAmount),
            FormatDecimal(inv?.Discount),
            FormatDecimal(inv?.Total),
            EscapeCsv(inv?.PaymentTerms),
            item?.LineNumber.ToString(CultureInfo.InvariantCulture) ?? "",
            EscapeCsv(item?.Description),
            FormatDecimal(item?.Quantity),
            FormatDecimal(item?.UnitPrice),
            FormatDecimal(item?.TaxRate),
            FormatDecimal(item?.TaxAmount),
            FormatDecimal(item?.Total),
            extraction.HasHumanCorrections ? "true" : "false",
            extraction.ValidationOutcome.ToString()
        };

        sb.AppendLine(string.Join(",", cells));
    }

    private static string FormatDecimal(decimal? value) =>
        value?.ToString("0.####", CultureInfo.InvariantCulture) ?? "";

    public static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        // Prevent CSV spreadsheet formula injection when opened in Excel/Sheets
        var sanitized = value;
        if (sanitized[0] is '=' or '+' or '-' or '@')
        {
            sanitized = "'" + sanitized;
        }

        if (sanitized.IndexOfAny([',', '"', '\r', '\n']) >= 0)
        {
            return $"\"{sanitized.Replace("\"", "\"\"")}\"";
        }

        return sanitized;
    }
}
