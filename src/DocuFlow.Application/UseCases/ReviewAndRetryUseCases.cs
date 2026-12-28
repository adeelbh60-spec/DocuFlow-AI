using System.Text.Json;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.Contracts;
using DocuFlow.Application.DTOs;
using DocuFlow.Application.Mappings;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;
using DocuFlow.Domain.Services;
using DocuFlow.Domain.ValueObjects;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocuFlow.Application.UseCases;

public sealed class RetryExtractionUseCase(
    IDocumentRepository documentRepository,
    IExtractionQueue extractionQueue,
    ICurrentUser currentUser,
    IClock clock,
    IOptions<BackgroundWorkerOptions> workerOptions,
    ILogger<RetryExtractionUseCase> logger)
{
    public async Task<DocumentDetailDto> ExecuteAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        var document = await documentRepository.GetByIdAsync(documentId, includeDetails: true, cancellationToken);
        if (document is null || !document.CanBeAccessedBy(currentUser.UserId))
        {
            throw new NotFoundException("Document", documentId);
        }

        if (document.Status is DocumentStatus.Processing or DocumentStatus.Queued)
        {
            throw new ConflictAppException("Document is already queued or currently being processed.");
        }

        var now = clock.UtcNow;
        document.MarkQueued(now);
        await documentRepository.UpdateAsync(document, cancellationToken);

        var job = await extractionQueue.EnqueueAsync(document.Id, workerOptions.Value.MaxRetryAttempts, cancellationToken);

        await documentRepository.AddAuditEntryAsync(new AuditEntry
        {
            DocumentId = document.Id,
            Action = "ExtractionRetried",
            Actor = currentUser.UserId,
            Summary = $"Queued retry job {job.Id} for document extraction.",
            CreatedAt = now
        }, cancellationToken);

        logger.LogInformation("Queued manual retry. DocumentId={DocumentId} JobId={JobId}", document.Id, job.Id);

        var updated = await documentRepository.GetByIdAsync(documentId, includeDetails: true, cancellationToken)
            ?? document;
        return DtoMapper.ToDetailDto(updated);
    }
}

public sealed class ReviewExtractionUseCase(
    IDocumentRepository documentRepository,
    IExtractionRepository extractionRepository,
    IValidator<ReviewExtractionRequest> validator,
    ICurrentUser currentUser,
    IClock clock,
    ILogger<ReviewExtractionUseCase> logger)
{
    public async Task<ExtractionResultDto> ExecuteAsync(
        Guid documentId,
        ReviewExtractionRequest request,
        CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw new ValidationAppException("Invalid review submission.", validation.ToDictionary());
        }

        var document = await documentRepository.GetByIdAsync(documentId, includeDetails: true, cancellationToken);
        if (document is null || !document.CanBeAccessedBy(currentUser.UserId))
        {
            throw new NotFoundException("Document", documentId);
        }

        var extraction = await extractionRepository.GetByDocumentIdAsync(documentId, cancellationToken)
            ?? throw new NotFoundException("ExtractionResult", documentId);

        var invoice = extraction.Invoice ?? new Invoice { ExtractionResultId = extraction.Id };
        var correctedFields = new HashSet<string>(extraction.CorrectedFields, StringComparer.OrdinalIgnoreCase);
        var fieldChanges = new Dictionary<string, object?>();

        void TrackString(string fieldPath, string? current, string? updated, Action<string?> apply)
        {
            var normCurrent = string.IsNullOrWhiteSpace(current) ? null : current.Trim();
            var normUpdated = string.IsNullOrWhiteSpace(updated) ? null : updated.Trim();
            if (!string.Equals(normCurrent, normUpdated, StringComparison.Ordinal))
            {
                correctedFields.Add(fieldPath);
                fieldChanges[fieldPath] = new { before = normCurrent, after = normUpdated };
                apply(normUpdated);
            }
        }

        void TrackDecimal(string fieldPath, decimal? current, decimal? updated, Action<decimal?> apply)
        {
            if (current != updated)
            {
                correctedFields.Add(fieldPath);
                fieldChanges[fieldPath] = new { before = current, after = updated };
                apply(updated);
            }
        }

        TrackString("invoice_number", invoice.InvoiceNumber, request.InvoiceNumber, v => invoice.InvoiceNumber = v);

        var currentInvDate = invoice.InvoiceDate?.ToString("yyyy-MM-dd") ?? invoice.RawInvoiceDate;
        TrackString("invoice_date", currentInvDate, request.InvoiceDate, v =>
        {
            invoice.InvoiceDate = ExtractedInvoiceSchema.TryParseIsoDate(v);
            invoice.RawInvoiceDate = v;
        });

        var currentDueDate = invoice.DueDate?.ToString("yyyy-MM-dd") ?? invoice.RawDueDate;
        TrackString("due_date", currentDueDate, request.DueDate, v =>
        {
            invoice.DueDate = ExtractedInvoiceSchema.TryParseIsoDate(v);
            invoice.RawDueDate = v;
        });

        if (request.Supplier is not null)
        {
            var supName = invoice.Supplier.Name;
            var supAddr = invoice.Supplier.Address;
            var supTax = invoice.Supplier.TaxId;
            var supEmail = invoice.Supplier.Email;

            TrackString("supplier.name", supName, request.Supplier.Name, v => supName = v);
            TrackString("supplier.address", supAddr, request.Supplier.Address, v => supAddr = v);
            TrackString("supplier.tax_id", supTax, request.Supplier.TaxId, v => supTax = v);
            TrackString("supplier.email", supEmail, request.Supplier.Email, v => supEmail = v);

            invoice.Supplier = new PartyInfo
            {
                Name = supName,
                Address = supAddr,
                TaxId = supTax,
                Email = supEmail
            };
        }

        if (request.Customer is not null)
        {
            var custName = invoice.Customer.Name;
            var custAddr = invoice.Customer.Address;
            var custTax = invoice.Customer.TaxId;
            var custEmail = invoice.Customer.Email;

            TrackString("customer.name", custName, request.Customer.Name, v => custName = v);
            TrackString("customer.address", custAddr, request.Customer.Address, v => custAddr = v);
            TrackString("customer.tax_id", custTax, request.Customer.TaxId, v => custTax = v);
            TrackString("customer.email", custEmail, request.Customer.Email, v => custEmail = v);

            invoice.Customer = new PartyInfo
            {
                Name = custName,
                Address = custAddr,
                TaxId = custTax,
                Email = custEmail
            };
        }

        TrackString("currency", invoice.Currency, request.Currency?.ToUpperInvariant(), v => invoice.Currency = v);
        TrackDecimal("subtotal", invoice.Subtotal, request.Subtotal, v => invoice.Subtotal = v);
        TrackDecimal("tax_amount", invoice.TaxAmount, request.TaxAmount, v => invoice.TaxAmount = v);
        TrackDecimal("discount", invoice.Discount, request.Discount, v => invoice.Discount = v);
        TrackDecimal("total", invoice.Total, request.Total, v => invoice.Total = v);
        TrackString("payment_terms", invoice.PaymentTerms, request.PaymentTerms, v => invoice.PaymentTerms = v);
        TrackString("payment_reference", invoice.PaymentReference, request.PaymentReference, v => invoice.PaymentReference = v);

        if (request.LineItems is not null)
        {
            var existingOrdered = invoice.LineItems.OrderBy(x => x.LineNumber).ToList();
            bool lineItemsChanged = existingOrdered.Count != request.LineItems.Count;
            var newItems = new List<InvoiceLineItem>(request.LineItems.Count);

            for (int i = 0; i < request.LineItems.Count; i++)
            {
                var input = request.LineItems[i];
                var prev = i < existingOrdered.Count ? existingOrdered[i] : null;
                var desc = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();

                bool rowModified = prev is null
                    || !string.Equals(prev.Description, desc, StringComparison.Ordinal)
                    || prev.Quantity != input.Quantity
                    || prev.UnitPrice != input.UnitPrice
                    || prev.TaxRate != input.TaxRate
                    || prev.TaxAmount != input.TaxAmount
                    || prev.Total != input.Total;

                if (rowModified)
                {
                    lineItemsChanged = true;
                    correctedFields.Add($"line_items[{i}]");
                }

                newItems.Add(new InvoiceLineItem
                {
                    InvoiceId = invoice.Id,
                    LineNumber = i + 1,
                    Description = desc,
                    Quantity = input.Quantity,
                    UnitPrice = input.UnitPrice,
                    TaxRate = input.TaxRate,
                    TaxAmount = input.TaxAmount,
                    Total = input.Total,
                    IsHumanCorrected = rowModified || (prev?.IsHumanCorrected ?? false)
                });
            }

            if (lineItemsChanged)
            {
                fieldChanges["line_items"] = new { previousCount = existingOrdered.Count, updatedCount = newItems.Count };
            }

            invoice.LineItems = newItems;
        }

        if (!string.IsNullOrWhiteSpace(request.DocumentType)
            && Enum.TryParse<DocumentType>(request.DocumentType, ignoreCase: true, out var parsedType))
        {
            extraction.DetectedDocumentType = parsedType;
            document.DocumentType = parsedType;
        }

        var duplicateInvoiceDocId = await documentRepository.FindDuplicateInvoiceAsync(
            invoice.Supplier.Name,
            invoice.InvoiceNumber,
            document.Id,
            currentUser.UserId,
            cancellationToken);

        var validationReport = InvoiceBusinessValidator.Validate(
            invoice,
            new InvoiceValidationContext(
                IsFileHashDuplicate: document.IsDuplicate,
                DuplicateFileDocumentId: document.DuplicateOfDocumentId,
                IsInvoiceNumberDuplicate: duplicateInvoiceDocId.HasValue,
                DuplicateInvoiceDocumentId: duplicateInvoiceDocId));

        var now = clock.UtcNow;
        extraction.Invoice = invoice;
        extraction.CorrectedFields = correctedFields.OrderBy(x => x).ToList();
        extraction.HasHumanCorrections = extraction.CorrectedFields.Count > 0;
        extraction.ValidationOutcome = validationReport.Outcome;
        extraction.ValidationFindings = validationReport.Findings
            .Select(f => new ValidationFinding
            {
                ExtractionResultId = extraction.Id,
                RuleCode = f.RuleCode,
                FieldPath = f.FieldPath,
                Severity = f.Severity,
                Message = f.Message
            })
            .ToList();
        extraction.IsApproved = request.Approve;
        extraction.ReviewedBy = currentUser.UserId;
        extraction.ReviewedAt = now;
        extraction.ReviewNotes = request.ReviewNotes;
        extraction.UpdatedAt = now;

        await extractionRepository.SaveExtractionResultAsync(extraction, cancellationToken);

        document.MarkReviewed(validationReport.Outcome, request.Approve, now);
        await documentRepository.UpdateAsync(document, cancellationToken);

        var actionName = request.Approve ? "ExtractionApproved" : "ExtractionCorrected";
        await documentRepository.AddAuditEntryAsync(new AuditEntry
        {
            DocumentId = document.Id,
            Action = actionName,
            Actor = currentUser.UserId,
            Summary = request.Approve
                ? $"Extraction reviewed and approved ({fieldChanges.Count} field update(s))."
                : $"Saved human corrections ({fieldChanges.Count} field update(s)). Validation outcome: {validationReport.Outcome}.",
            ChangesJson = fieldChanges.Count > 0 ? JsonSerializer.Serialize(fieldChanges) : null,
            CreatedAt = now
        }, cancellationToken);

        logger.LogInformation(
            "Saved extraction review. DocumentId={DocumentId} Approved={Approved} ModifiedFieldsCount={ModifiedCount} ValidationOutcome={ValidationOutcome}",
            document.Id,
            request.Approve,
            fieldChanges.Count,
            validationReport.Outcome);

        return DtoMapper.ToExtractionDto(extraction);
    }
}
