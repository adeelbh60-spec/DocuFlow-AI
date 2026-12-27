using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;

namespace DocuFlow.Domain.Services;

public sealed record InvoiceValidationContext(
    bool IsFileHashDuplicate = false,
    Guid? DuplicateFileDocumentId = null,
    bool IsInvoiceNumberDuplicate = false,
    Guid? DuplicateInvoiceDocumentId = null);

public sealed record InvoiceValidationReport(
    ValidationOutcome Outcome,
    IReadOnlyList<ValidationFinding> Findings);

public static class InvoiceBusinessValidator
{
    private const decimal RoundingTolerance = 0.05m;
    private const decimal StrictExactTolerance = 0.005m;

    private static readonly HashSet<string> CommonIsoCurrencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "USD", "EUR", "GBP", "CAD", "AUD", "CHF", "JPY", "SEK", "NOK", "DKK",
        "PLN", "CZK", "HUF", "AED", "SAR", "PKR", "INR", "SGD", "NZD", "ZAR", "MXN", "BRL"
    };

    public static InvoiceValidationReport Validate(Invoice? invoice, InvoiceValidationContext? context = null)
    {
        context ??= new InvoiceValidationContext();
        var findings = new List<ValidationFinding>();

        if (invoice is null)
        {
            findings.Add(CreateFinding(
                "MISSING_INVOICE_DATA",
                null,
                ValidationSeverity.Error,
                "No structured invoice fields could be extracted from the document."));
            return new InvoiceValidationReport(ValidationOutcome.Error, findings);
        }

        // 1. Required fields
        if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
        {
            findings.Add(CreateFinding(
                "REQ_INVOICE_NUMBER",
                "invoice_number",
                ValidationSeverity.Warning,
                "Invoice number is missing."));
        }

        if (string.IsNullOrWhiteSpace(invoice.Supplier.Name))
        {
            findings.Add(CreateFinding(
                "REQ_SUPPLIER_NAME",
                "supplier.name",
                ValidationSeverity.Error,
                "Supplier name is missing."));
        }

        if (invoice.Total is null)
        {
            findings.Add(CreateFinding(
                "REQ_TOTAL_AMOUNT",
                "total",
                ValidationSeverity.Error,
                "Invoice grand total is missing."));
        }
        else if (invoice.Total < 0)
        {
            findings.Add(CreateFinding(
                "NEGATIVE_TOTAL",
                "total",
                ValidationSeverity.Warning,
                $"Invoice total is negative ({invoice.Total:0.00}); verify whether this is a credit note."));
        }

        // 2. Date presence & ISO format validation
        if (invoice.InvoiceDate is null)
        {
            if (!string.IsNullOrWhiteSpace(invoice.RawInvoiceDate))
            {
                findings.Add(CreateFinding(
                    "INVALID_INVOICE_DATE_FORMAT",
                    "invoice_date",
                    ValidationSeverity.Error,
                    $"Invoice date '{invoice.RawInvoiceDate}' could not be parsed as a valid ISO 8601 date (YYYY-MM-DD)."));
            }
            else
            {
                findings.Add(CreateFinding(
                    "REQ_INVOICE_DATE",
                    "invoice_date",
                    ValidationSeverity.Warning,
                    "Invoice date is missing."));
            }
        }

        if (invoice.DueDate is null && !string.IsNullOrWhiteSpace(invoice.RawDueDate))
        {
            findings.Add(CreateFinding(
                "INVALID_DUE_DATE_FORMAT",
                "due_date",
                ValidationSeverity.Warning,
                $"Due date '{invoice.RawDueDate}' is not a valid ISO 8601 date (YYYY-MM-DD)."));
        }

        if (invoice.InvoiceDate.HasValue && invoice.DueDate.HasValue && invoice.DueDate.Value < invoice.InvoiceDate.Value)
        {
            findings.Add(CreateFinding(
                "DATE_DUE_BEFORE_INVOICE",
                "due_date",
                ValidationSeverity.Warning,
                $"Due date ({invoice.DueDate:yyyy-MM-dd}) precedes invoice date ({invoice.InvoiceDate:yyyy-MM-dd})."));
        }

        // 3. Currency validation
        if (string.IsNullOrWhiteSpace(invoice.Currency))
        {
            findings.Add(CreateFinding(
                "MISSING_CURRENCY",
                "currency",
                ValidationSeverity.Warning,
                "Currency code is missing."));
        }
        else if (invoice.Currency.Trim().Length != 3 || !CommonIsoCurrencies.Contains(invoice.Currency.Trim()))
        {
            findings.Add(CreateFinding(
                "UNRECOGNIZED_CURRENCY",
                "currency",
                ValidationSeverity.Warning,
                $"Currency '{invoice.Currency}' is not a recognized standard 3-letter ISO 4217 currency code."));
        }

        // 4. Tax information check
        if (invoice.TaxAmount is null)
        {
            findings.Add(CreateFinding(
                "MISSING_TAX_AMOUNT",
                "tax_amount",
                ValidationSeverity.Info,
                "Tax amount is not explicitly stated on the invoice."));
        }

        if (string.IsNullOrWhiteSpace(invoice.Supplier.TaxId))
        {
            findings.Add(CreateFinding(
                "MISSING_SUPPLIER_TAX_ID",
                "supplier.tax_id",
                ValidationSeverity.Info,
                "Supplier tax/VAT registration identifier was not found."));
        }

        // 5. Line item arithmetic validation
        decimal computedLineItemsNetSum = 0m;
        decimal computedLineItemsGrossSum = 0m;
        int lineItemsWithTotals = 0;

        for (int i = 0; i < invoice.LineItems.Count; i++)
        {
            var item = invoice.LineItems[i];
            var fieldPrefix = $"line_items[{i}]";

            if (string.IsNullOrWhiteSpace(item.Description))
            {
                findings.Add(CreateFinding(
                    "LINE_ITEM_MISSING_DESCRIPTION",
                    $"{fieldPrefix}.description",
                    ValidationSeverity.Warning,
                    $"Line item #{i + 1} has no description."));
            }

            if (item.Quantity.HasValue && item.UnitPrice.HasValue && item.Total.HasValue)
            {
                var expectedNet = Math.Round(item.Quantity.Value * item.UnitPrice.Value, 2, MidpointRounding.AwayFromZero);
                var expectedWithTax = item.TaxAmount.HasValue
                    ? expectedNet + item.TaxAmount.Value
                    : item.TaxRate.HasValue
                        ? Math.Round(expectedNet * (1m + (item.TaxRate.Value / 100m)), 2, MidpointRounding.AwayFromZero)
                        : expectedNet;

                var diffNet = Math.Abs(expectedNet - item.Total.Value);
                var diffGross = Math.Abs(expectedWithTax - item.Total.Value);
                var minDiff = Math.Min(diffNet, diffGross);

                if (minDiff > RoundingTolerance)
                {
                    findings.Add(CreateFinding(
                        "MATH_LINE_ITEM_TOTAL_MISMATCH",
                        $"{fieldPrefix}.total",
                        ValidationSeverity.Error,
                        $"Line item #{i + 1} total ({item.Total.Value:0.00}) does not match quantity ({item.Quantity.Value}) × unit price ({item.UnitPrice.Value:0.00}) = {expectedNet:0.00}."));
                }
                else if (minDiff > StrictExactTolerance)
                {
                    findings.Add(CreateFinding(
                        "MATH_LINE_ITEM_ROUNDING",
                        $"{fieldPrefix}.total",
                        ValidationSeverity.Info,
                        $"Line item #{i + 1} has a minor rounding difference of {minDiff:0.00} within accepted tolerance."));
                }
            }

            if (item.Total.HasValue)
            {
                lineItemsWithTotals++;
                computedLineItemsNetSum += item.Total.Value;
                computedLineItemsGrossSum += item.Total.Value + (item.TaxAmount ?? 0m);
            }
        }

        // 6. Subtotal vs sum of line items reconciliation
        if (lineItemsWithTotals > 0 && invoice.Subtotal.HasValue)
        {
            var diffNetSubtotal = Math.Abs(computedLineItemsNetSum - invoice.Subtotal.Value);
            if (diffNetSubtotal > RoundingTolerance)
            {
                findings.Add(CreateFinding(
                    "MATH_SUBTOTAL_MISMATCH",
                    "subtotal",
                    ValidationSeverity.Error,
                    $"Sum of line items ({computedLineItemsNetSum:0.00}) differs from extracted subtotal ({invoice.Subtotal.Value:0.00}) by {diffNetSubtotal:0.00}."));
            }
            else if (diffNetSubtotal > StrictExactTolerance)
            {
                findings.Add(CreateFinding(
                    "MATH_SUBTOTAL_ROUNDING",
                    "subtotal",
                    ValidationSeverity.Info,
                    $"Minor rounding difference ({diffNetSubtotal:0.00}) between sum of line items and subtotal."));
            }
        }

        // 7. Grand total reconciliation (Subtotal + Tax - Discount == Total)
        if (invoice.Total.HasValue && (invoice.Subtotal.HasValue || lineItemsWithTotals > 0))
        {
            var baseSubtotal = invoice.Subtotal ?? computedLineItemsNetSum;
            var tax = invoice.TaxAmount ?? 0m;
            var discount = Math.Abs(invoice.Discount ?? 0m);
            var expectedTotal = Math.Round(baseSubtotal + tax - discount, 2, MidpointRounding.AwayFromZero);

            // Also support tax-inclusive subtotal layouts where line totals already include tax
            var expectedTaxInclusiveTotal = Math.Round(baseSubtotal - discount, 2, MidpointRounding.AwayFromZero);

            var diffStandard = Math.Abs(expectedTotal - invoice.Total.Value);
            var diffTaxInclusive = invoice.Subtotal is null && tax > 0
                ? Math.Abs(expectedTaxInclusiveTotal - invoice.Total.Value)
                : diffStandard;
            var bestDiff = Math.Min(diffStandard, diffTaxInclusive);

            if (bestDiff > RoundingTolerance)
            {
                findings.Add(CreateFinding(
                    "MATH_GRAND_TOTAL_MISMATCH",
                    "total",
                    ValidationSeverity.Error,
                    $"Extracted total ({invoice.Total.Value:0.00}) does not reconcile with subtotal ({baseSubtotal:0.00}) + tax ({tax:0.00}) - discount ({discount:0.00}) = {expectedTotal:0.00}."));
            }
            else if (bestDiff > StrictExactTolerance)
            {
                findings.Add(CreateFinding(
                    "MATH_GRAND_TOTAL_ROUNDING",
                    "total",
                    ValidationSeverity.Info,
                    $"Minor rounding variance ({bestDiff:0.00}) between reconciled components and grand total."));
            }
        }

        // 8. Duplicate detection
        if (context.IsFileHashDuplicate)
        {
            findings.Add(CreateFinding(
                "DUPLICATE_FILE_HASH",
                null,
                ValidationSeverity.Warning,
                $"Identical document file content was already uploaded (Document ID: {context.DuplicateFileDocumentId})."));
        }

        if (context.IsInvoiceNumberDuplicate)
        {
            findings.Add(CreateFinding(
                "DUPLICATE_INVOICE_NUMBER",
                "invoice_number",
                ValidationSeverity.Warning,
                $"Potential duplicate invoice: another document from '{invoice.Supplier.Name}' already uses invoice number '{invoice.InvoiceNumber}' (Document ID: {context.DuplicateInvoiceDocumentId})."));
        }

        // Determine overall outcome
        bool hasErrors = findings.Any(f => f.Severity == ValidationSeverity.Error);
        bool hasWarnings = findings.Any(f => f.Severity == ValidationSeverity.Warning);
        bool hasCriticalReviewTriggers = hasErrors
            || context.IsInvoiceNumberDuplicate
            || string.IsNullOrWhiteSpace(invoice.InvoiceNumber);

        var outcome = hasErrors
            ? ValidationOutcome.NeedsHumanReview
            : hasCriticalReviewTriggers
                ? ValidationOutcome.NeedsHumanReview
                : hasWarnings
                    ? ValidationOutcome.Warning
                    : ValidationOutcome.Valid;

        return new InvoiceValidationReport(outcome, findings);
    }

    private static ValidationFinding CreateFinding(
        string ruleCode,
        string? fieldPath,
        ValidationSeverity severity,
        string message) => new()
    {
        RuleCode = ruleCode,
        FieldPath = fieldPath,
        Severity = severity,
        Message = message
    };
}
