using DocuFlow.Domain.ValueObjects;

namespace DocuFlow.Domain.Entities;

public class Invoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ExtractionResultId { get; set; }

    public string? InvoiceNumber { get; set; }
    public DateOnly? InvoiceDate { get; set; }
    public string? RawInvoiceDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? RawDueDate { get; set; }

    public PartyInfo Supplier { get; set; } = PartyInfo.Empty;
    public PartyInfo Customer { get; set; } = PartyInfo.Empty;

    public string? Currency { get; set; }
    public decimal? Subtotal { get; set; }
    public decimal? TaxAmount { get; set; }
    public decimal? Discount { get; set; }
    public decimal? Total { get; set; }
    public string? PaymentTerms { get; set; }
    public string? PaymentReference { get; set; }

    public List<InvoiceLineItem> LineItems { get; set; } = [];
}

public class InvoiceLineItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public int LineNumber { get; set; }
    public string? Description { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal? TaxRate { get; set; }
    public decimal? TaxAmount { get; set; }
    public decimal? Total { get; set; }
    public bool IsHumanCorrected { get; set; }
}
