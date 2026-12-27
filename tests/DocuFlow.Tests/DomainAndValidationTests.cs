using DocuFlow.Application.Contracts;
using DocuFlow.Application.DTOs;
using DocuFlow.Application.UseCases;
using DocuFlow.Application.Validation;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;
using DocuFlow.Domain.Services;
using DocuFlow.Domain.ValueObjects;

namespace DocuFlow.Tests;

public class DomainAndValidationTests
{
    private static Invoice CreateValidInvoice() => new()
    {
        InvoiceNumber = "INV-2026-0042",
        InvoiceDate = new DateOnly(2026, 3, 10),
        DueDate = new DateOnly(2026, 4, 9),
        Supplier = new PartyInfo
        {
            Name = "Northwind Cloud Systems Ltd.",
            Address = "100 Harbor Way, Seattle, WA",
            TaxId = "US-91-4481920",
            Email = "billing@northwind.example"
        },
        Customer = new PartyInfo
        {
            Name = "Contoso Retail Group",
            Address = "450 Market St, San Francisco, CA",
            TaxId = "US-94-1122334"
        },
        Currency = "USD",
        Subtotal = 1200.00m,
        TaxAmount = 120.00m,
        Discount = 0m,
        Total = 1320.00m,
        PaymentTerms = "Net 30",
        LineItems =
        [
            new InvoiceLineItem
            {
                LineNumber = 1,
                Description = "Enterprise API Subscription",
                Quantity = 2m,
                UnitPrice = 500.00m,
                Total = 1000.00m
            },
            new InvoiceLineItem
            {
                LineNumber = 2,
                Description = "Dedicated Onboarding Package",
                Quantity = 1m,
                UnitPrice = 200.00m,
                Total = 200.00m
            }
        ]
    };

    [Fact]
    public void Validate_ValidReconciledInvoice_ReturnsValidOutcome()
    {
        var invoice = CreateValidInvoice();

        var report = InvoiceBusinessValidator.Validate(invoice);

        Assert.Equal(ValidationOutcome.Valid, report.Outcome);
        Assert.DoesNotContain(report.Findings, f => f.Severity is ValidationSeverity.Warning or ValidationSeverity.Error);
    }

    [Fact]
    public void Validate_MinorRoundingDifference_DoesNotRejectInvoice()
    {
        var invoice = CreateValidInvoice();
        invoice.LineItems[0].Quantity = 3m;
        invoice.LineItems[0].UnitPrice = 333.333m;
        invoice.LineItems[0].Total = 1000.01m; // 0.01 rounding difference
        invoice.Subtotal = 1200.01m;
        invoice.TaxAmount = 120.00m;
        invoice.Total = 1320.00m; // 0.01 rounding variance

        var report = InvoiceBusinessValidator.Validate(invoice);

        Assert.Equal(ValidationOutcome.Valid, report.Outcome);
        Assert.DoesNotContain(report.Findings, f => f.Severity == ValidationSeverity.Error);
    }

    [Fact]
    public void Validate_LineItemAndGrandTotalArithmeticMismatch_FlagsErrorsAndNeedsHumanReview()
    {
        var invoice = CreateValidInvoice();
        invoice.LineItems[0].Total = 850.00m; // Expected 2 * 500 = 1000
        invoice.Total = 1999.00m; // Does not reconcile with 1200 + 120

        var report = InvoiceBusinessValidator.Validate(invoice);

        Assert.Equal(ValidationOutcome.NeedsHumanReview, report.Outcome);
        Assert.Contains(report.Findings, f => f.RuleCode == "MATH_LINE_ITEM_TOTAL_MISMATCH" && f.Severity == ValidationSeverity.Error);
        Assert.Contains(report.Findings, f => f.RuleCode == "MATH_SUBTOTAL_MISMATCH" && f.Severity == ValidationSeverity.Error);
        Assert.Contains(report.Findings, f => f.RuleCode == "MATH_GRAND_TOTAL_MISMATCH" && f.Severity == ValidationSeverity.Error);
    }

    [Fact]
    public void Validate_DueDatePrecedesInvoiceDate_FlagsDateWarning()
    {
        var invoice = CreateValidInvoice();
        invoice.InvoiceDate = new DateOnly(2026, 5, 15);
        invoice.DueDate = new DateOnly(2026, 5, 1);

        var report = InvoiceBusinessValidator.Validate(invoice);

        Assert.Equal(ValidationOutcome.Warning, report.Outcome);
        Assert.Contains(report.Findings, f => f.RuleCode == "DATE_DUE_BEFORE_INVOICE" && f.Severity == ValidationSeverity.Warning);
    }

    [Fact]
    public void Validate_UnparseableRawInvoiceDate_FlagsInvalidDateFormatError()
    {
        var invoice = CreateValidInvoice();
        invoice.InvoiceDate = null;
        invoice.RawInvoiceDate = "32nd Octember 2026";

        var report = InvoiceBusinessValidator.Validate(invoice);

        Assert.Equal(ValidationOutcome.NeedsHumanReview, report.Outcome);
        Assert.Contains(report.Findings, f => f.RuleCode == "INVALID_INVOICE_DATE_FORMAT");
    }

    [Fact]
    public void Validate_DuplicateInvoiceNumber_FlagsDuplicateAndNeedsHumanReview()
    {
        var invoice = CreateValidInvoice();
        var duplicateId = Guid.NewGuid();

        var report = InvoiceBusinessValidator.Validate(
            invoice,
            new InvoiceValidationContext(IsInvoiceNumberDuplicate: true, DuplicateInvoiceDocumentId: duplicateId));

        Assert.Equal(ValidationOutcome.NeedsHumanReview, report.Outcome);
        Assert.Contains(report.Findings, f => f.RuleCode == "DUPLICATE_INVOICE_NUMBER");
    }

    [Fact]
    public void ExtractedInvoiceSchema_ParsesIsoDates_AndPreservesNullsWithoutInventingZeroes()
    {
        var schema = new ExtractedInvoiceSchema
        {
            DocumentType = "invoice",
            InvoiceNumber = " INV-77 ",
            InvoiceDate = "2026-04-01",
            DueDate = null,
            Currency = "€",
            Subtotal = null,
            TaxAmount = null,
            Total = 450.50m
        };

        var domain = schema.ToDomainInvoice(Guid.NewGuid());

        Assert.Equal("INV-77", domain.InvoiceNumber);
        Assert.Equal(new DateOnly(2026, 4, 1), domain.InvoiceDate);
        Assert.Null(domain.DueDate);
        Assert.Equal("EUR", domain.Currency);
        Assert.Null(domain.Subtotal);
        Assert.Null(domain.TaxAmount);
        Assert.Equal(450.50m, domain.Total);
    }

    [Fact]
    public void ExtractionJob_RetryPolicy_SchedulesRetriesUntilMaxAttemptsReached()
    {
        var now = DateTimeOffset.UtcNow;
        var job = new ExtractionJob
        {
            DocumentId = Guid.NewGuid(),
            MaxAttempts = 3,
            CreatedAt = now,
            NextAttemptAt = now
        };

        job.Claim("worker-1", now);
        Assert.Equal(1, job.AttemptCount);
        Assert.Equal(ExtractionJobStatus.Processing, job.Status);

        var willRetry1 = job.RecordFailureOrScheduleRetry("Rate limit 429", now, TimeSpan.FromSeconds(5));
        Assert.True(willRetry1);
        Assert.Equal(ExtractionJobStatus.Pending, job.Status);

        job.Claim("worker-1", now.AddSeconds(6));
        var willRetry2 = job.RecordFailureOrScheduleRetry("Timeout", now.AddSeconds(7), TimeSpan.FromSeconds(10));
        Assert.True(willRetry2);

        job.Claim("worker-1", now.AddSeconds(20));
        Assert.Equal(3, job.AttemptCount);
        var willRetry3 = job.RecordFailureOrScheduleRetry("Persistent upstream failure", now.AddSeconds(21), TimeSpan.FromSeconds(20));
        Assert.False(willRetry3);
        Assert.Equal(ExtractionJobStatus.Failed, job.Status);
    }

    [Theory]
    [InlineData("../../etc/passwd", ".pdf", "passwd")]
    [InlineData("..\\..\\Windows\\System32\\cmd.exe", ".pdf", "cmd.exe")]
    [InlineData("   ", ".png", "document.png")]
    [InlineData("Invoice_March_2026.pdf", ".pdf", "Invoice_March_2026.pdf")]
    public void SanitizeDisplayFileName_PreventsPathTraversal(string input, string ext, string expected)
    {
        var actual = UploadDocumentUseCase.SanitizeDisplayFileName(input, ext);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void EscapeCsv_NeutralizesSpreadsheetFormulaInjection()
    {
        var dangerous = "=CMD|' /C calc'!A0";
        var escaped = ExportExtractionUseCase.EscapeCsv(dangerous);
        Assert.StartsWith("'=", escaped.Trim('"'));
    }

    [Fact]
    public async Task RequestValidators_RejectInvalidCurrencyAndInvalidDateFormats()
    {
        var reviewValidator = new ReviewExtractionRequestValidator();
        var invalidRequest = new ReviewExtractionRequest(
            DocumentType: "Invoice",
            InvoiceNumber: "INV-1",
            InvoiceDate: "15/03/2026", // non-ISO
            DueDate: "2026-04-01",
            Supplier: null,
            Customer: null,
            Currency: "DOLLARS", // not 3-letter ISO
            LineItems: null,
            Subtotal: 100m,
            TaxAmount: 10m,
            Discount: null,
            Total: 110m,
            PaymentTerms: null,
            PaymentReference: null,
            ReviewNotes: null,
            Approve: false);

        var result = await reviewValidator.ValidateAsync(invalidRequest);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == "InvoiceDate");
        Assert.Contains(result.Errors, e => e.PropertyName == "Currency");
    }
}
