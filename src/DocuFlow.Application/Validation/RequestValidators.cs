using DocuFlow.Application.Contracts;
using DocuFlow.Application.DTOs;
using FluentValidation;

namespace DocuFlow.Application.Validation;

public sealed class DocumentQueryRequestValidator : AbstractValidator<DocumentQueryRequest>
{
    private static readonly string[] AllowedSortFields = ["createdAt", "fileName", "status", "totalAmount", "supplierName", "invoiceNumber"];
    private static readonly string[] AllowedSortDirections = ["asc", "desc"];

    public DocumentQueryRequestValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search).MaximumLength(200);
        RuleFor(x => x.SortBy)
            .Must(s => AllowedSortFields.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"SortBy must be one of: {string.Join(", ", AllowedSortFields)}");
        RuleFor(x => x.SortDirection)
            .Must(d => AllowedSortDirections.Contains(d, StringComparer.OrdinalIgnoreCase))
            .WithMessage("SortDirection must be 'asc' or 'desc'.");
    }
}

public sealed class ReviewExtractionRequestValidator : AbstractValidator<ReviewExtractionRequest>
{
    public ReviewExtractionRequestValidator()
    {
        RuleFor(x => x.InvoiceNumber).MaximumLength(120);
        RuleFor(x => x.Currency)
            .MaximumLength(10)
            .Must(c => string.IsNullOrWhiteSpace(c) || c.Trim().Length == 3)
            .WithMessage("Currency must be a 3-letter ISO 4217 currency code (e.g., USD, EUR, GBP).");

        RuleFor(x => x.InvoiceDate)
            .Must(d => string.IsNullOrWhiteSpace(d) || ExtractedInvoiceSchema.TryParseIsoDate(d).HasValue)
            .WithMessage("InvoiceDate must be formatted as YYYY-MM-DD.");

        RuleFor(x => x.DueDate)
            .Must(d => string.IsNullOrWhiteSpace(d) || ExtractedInvoiceSchema.TryParseIsoDate(d).HasValue)
            .WithMessage("DueDate must be formatted as YYYY-MM-DD.");

        RuleFor(x => x.ReviewNotes).MaximumLength(2000);

        When(x => x.LineItems is not null, () =>
        {
            RuleForEach(x => x.LineItems!).ChildRules(item =>
            {
                item.RuleFor(li => li.Description).MaximumLength(500);
            });
        });
    }
}
