using System.Globalization;
using System.Text.Json.Serialization;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;
using DocuFlow.Domain.ValueObjects;

namespace DocuFlow.Application.Contracts;

public sealed class ExtractedInvoiceSchema
{
    [JsonPropertyName("document_type")]
    public string? DocumentType { get; set; } = "invoice";

    [JsonPropertyName("invoice_number")]
    public string? InvoiceNumber { get; set; }

    [JsonPropertyName("invoice_date")]
    public string? InvoiceDate { get; set; }

    [JsonPropertyName("due_date")]
    public string? DueDate { get; set; }

    [JsonPropertyName("supplier")]
    public ExtractedSupplierSchema? Supplier { get; set; }

    [JsonPropertyName("customer")]
    public ExtractedCustomerSchema? Customer { get; set; }

    [JsonPropertyName("currency")]
    public string? Currency { get; set; }

    [JsonPropertyName("line_items")]
    public List<ExtractedLineItemSchema>? LineItems { get; set; }

    [JsonPropertyName("subtotal")]
    public decimal? Subtotal { get; set; }

    [JsonPropertyName("tax_amount")]
    public decimal? TaxAmount { get; set; }

    [JsonPropertyName("discount")]
    public decimal? Discount { get; set; }

    [JsonPropertyName("total")]
    public decimal? Total { get; set; }

    [JsonPropertyName("payment_terms")]
    public string? PaymentTerms { get; set; }

    [JsonPropertyName("payment_reference")]
    public string? PaymentReference { get; set; }

    [JsonPropertyName("missing_fields")]
    public List<string>? MissingFields { get; set; }

    [JsonPropertyName("warnings")]
    public List<string>? Warnings { get; set; }

    public DocumentType MapDocumentType()
    {
        return DocumentType?.Trim().ToLowerInvariant() switch
        {
            "invoice" => DocuFlow.Domain.Enums.DocumentType.Invoice,
            "receipt" => DocuFlow.Domain.Enums.DocumentType.Receipt,
            "purchase_order" or "purchaseorder" or "po" => DocuFlow.Domain.Enums.DocumentType.PurchaseOrder,
            "contract" => DocuFlow.Domain.Enums.DocumentType.Contract,
            null or "" => DocuFlow.Domain.Enums.DocumentType.Invoice,
            _ => DocuFlow.Domain.Enums.DocumentType.Other
        };
    }

    public Invoice ToDomainInvoice(Guid extractionResultId)
    {
        var invoiceDateParsed = TryParseIsoDate(InvoiceDate);
        var dueDateParsed = TryParseIsoDate(DueDate);

        var invoice = new Invoice
        {
            ExtractionResultId = extractionResultId,
            InvoiceNumber = NullIfBlank(InvoiceNumber),
            InvoiceDate = invoiceDateParsed,
            RawInvoiceDate = NullIfBlank(InvoiceDate),
            DueDate = dueDateParsed,
            RawDueDate = NullIfBlank(DueDate),
            Supplier = new PartyInfo
            {
                Name = NullIfBlank(Supplier?.Name),
                Address = NullIfBlank(Supplier?.Address),
                TaxId = NullIfBlank(Supplier?.TaxId),
                Email = NullIfBlank(Supplier?.Email)
            },
            Customer = new PartyInfo
            {
                Name = NullIfBlank(Customer?.Name),
                Address = NullIfBlank(Customer?.Address),
                TaxId = NullIfBlank(Customer?.TaxId)
            },
            Currency = NormalizeCurrency(Currency),
            Subtotal = Subtotal,
            TaxAmount = TaxAmount,
            Discount = Discount,
            Total = Total,
            PaymentTerms = NullIfBlank(PaymentTerms),
            PaymentReference = NullIfBlank(PaymentReference)
        };

        if (LineItems is { Count: > 0 })
        {
            for (int i = 0; i < LineItems.Count; i++)
            {
                var item = LineItems[i];
                invoice.LineItems.Add(new InvoiceLineItem
                {
                    InvoiceId = invoice.Id,
                    LineNumber = i + 1,
                    Description = NullIfBlank(item.Description),
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                    TaxRate = item.TaxRate,
                    TaxAmount = item.TaxAmount,
                    Total = item.Total,
                    IsHumanCorrected = false
                });
            }
        }

        return invoice;
    }

    public static DateOnly? TryParseIsoDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
        {
            return exact;
        }

        if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto)
            && trimmed.Length >= 10
            && char.IsDigit(trimmed[0]) && char.IsDigit(trimmed[1]) && char.IsDigit(trimmed[2]) && char.IsDigit(trimmed[3])
            && trimmed[4] == '-')
        {
            return DateOnly.FromDateTime(dto.UtcDateTime);
        }

        return null;
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeCurrency(string? currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            return null;
        }

        var trimmed = currency.Trim();
        return trimmed switch
        {
            "$" => "USD",
            "€" => "EUR",
            "£" => "GBP",
            _ => trimmed.ToUpperInvariant()
        };
    }
}

public sealed class ExtractedSupplierSchema
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("address")]
    public string? Address { get; set; }

    [JsonPropertyName("tax_id")]
    public string? TaxId { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }
}

public sealed class ExtractedCustomerSchema
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("address")]
    public string? Address { get; set; }

    [JsonPropertyName("tax_id")]
    public string? TaxId { get; set; }
}

public sealed class ExtractedLineItemSchema
{
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("quantity")]
    public decimal? Quantity { get; set; }

    [JsonPropertyName("unit_price")]
    public decimal? UnitPrice { get; set; }

    [JsonPropertyName("tax_rate")]
    public decimal? TaxRate { get; set; }

    [JsonPropertyName("tax_amount")]
    public decimal? TaxAmount { get; set; }

    [JsonPropertyName("total")]
    public decimal? Total { get; set; }
}
