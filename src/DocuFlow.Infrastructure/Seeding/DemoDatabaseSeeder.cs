using System.Security.Cryptography;
using System.Text.Json;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.Contracts;
using DocuFlow.Domain.Entities;
using DocuFlow.Domain.Enums;
using DocuFlow.Domain.Services;
using DocuFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkiaSharp;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace DocuFlow.Infrastructure.Seeding;

public sealed class DemoDatabaseSeeder(
    DocuFlowDbContext dbContext,
    IDocumentStorage storage,
    IClock clock,
    IOptions<DemoModeOptions> demoOptions,
    ILogger<DemoDatabaseSeeder> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public async Task InitializeAndSeedAsync(bool applyMigrations, CancellationToken cancellationToken = default)
    {
        if (applyMigrations && dbContext.Database.IsRelational())
        {
            var isPostgres = dbContext.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
            if (isPostgres)
            {
                await dbContext.Database.MigrateAsync(cancellationToken);
            }
            else
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }
        }

        if (!demoOptions.Value.Enabled || !demoOptions.Value.SeedSampleDocuments)
        {
            return;
        }

        if (await dbContext.Documents.AnyAsync(cancellationToken))
        {
            await EnsureExistingDemoFilesPresentAsync(cancellationToken);
            return;
        }

        logger.LogInformation("Seeding synthetic demo invoices for portfolio showcase...");
        var now = clock.UtcNow;

        // Sample 1: Clean Reconciled USD Cloud Infrastructure Invoice (PDF)
        var sample1Bytes = BuildSyntheticInvoicePdf(
            "INVOICE #INV-2026-104",
            "Northwind Cloud Infrastructure Inc.",
            "400 Pine Street, Suite 900, Seattle, WA 98101 | Tax ID: US-91-8841205",
            "Bill To: Acme Logistics GmbH, Friedrichstrasse 118, 10117 Berlin (VAT: DE298410552)",
            "Invoice Date: 2026-03-01   |   Due Date: 2026-03-31   |   Terms: Net 30   |   Currency: USD",
            [
                ("1. Managed Kubernetes Cluster - Production Tier", "1", "$1,600.00", "$1,600.00"),
                ("2. PostgreSQL High-Availability Storage (2 TB)", "2", "$425.00", "$850.00")
            ],
            "Subtotal: $2,450.00   |   Tax (10%): $245.00   |   Grand Total: $2,695.00");

        var sample1Schema = new ExtractedInvoiceSchema
        {
            DocumentType = "invoice",
            InvoiceNumber = "INV-2026-104",
            InvoiceDate = "2026-03-01",
            DueDate = "2026-03-31",
            Supplier = new ExtractedSupplierSchema
            {
                Name = "Northwind Cloud Infrastructure Inc.",
                Address = "400 Pine Street, Suite 900, Seattle, WA 98101",
                TaxId = "US-91-8841205",
                Email = "ar@northwindcloud.example"
            },
            Customer = new ExtractedCustomerSchema
            {
                Name = "Acme Logistics GmbH",
                Address = "Friedrichstrasse 118, 10117 Berlin, Germany",
                TaxId = "DE298410552"
            },
            Currency = "USD",
            Subtotal = 2450.00m,
            TaxAmount = 245.00m,
            Discount = 0m,
            Total = 2695.00m,
            PaymentTerms = "Net 30",
            PaymentReference = "NW-REF-2026-104",
            LineItems =
            [
                new ExtractedLineItemSchema { Description = "Managed Kubernetes Cluster - Production Tier", Quantity = 1, UnitPrice = 1600m, TaxRate = 10m, TaxAmount = 160m, Total = 1600m },
                new ExtractedLineItemSchema { Description = "PostgreSQL High-Availability Storage (2 TB)", Quantity = 2, UnitPrice = 425m, TaxRate = 10m, TaxAmount = 85m, Total = 850m }
            ],
            MissingFields = [],
            Warnings = ["Preloaded synthetic demo sample (recorded extraction result)."]
        };

        await SeedDocumentRecordAsync(
            "demo-northwind-cloud-inv-2026-104.pdf",
            "application/pdf",
            sample1Bytes,
            sample1Schema,
            now.AddHours(-6),
            durationMs: 1180,
            isApproved: false,
            correctedFields: null,
            cancellationToken);

        // Sample 2: EUR Invoice with Intentional Total & Due-Date Discrepancy -> NeedsReview (PDF)
        var sample2Bytes = BuildSyntheticInvoicePdf(
            "INVOICE #ALP-8891",
            "Alpine Precision Tooling AG",
            "Bahnhofstrasse 42, 8001 Zurich, Switzerland | VAT: CHE-114.892.301",
            "Bill To: Vanguard Manufacturing Ltd., 14 Industrial Park Rd, Birmingham, UK",
            "Invoice Date: 2026-03-12   |   Due Date: 2026-03-05   |   Currency: EUR",
            [
                ("1. CNC Carbide End Mill Set (12mm)", "6", "EUR 300.00", "EUR 1,800.00")
            ],
            "Subtotal: EUR 1,800.00   |   VAT (8%): EUR 144.00   |   Stated Total: EUR 2,150.00 (Discrepancy!)");

        var sample2Schema = new ExtractedInvoiceSchema
        {
            DocumentType = "invoice",
            InvoiceNumber = "ALP-8891",
            InvoiceDate = "2026-03-12",
            DueDate = "2026-03-05",
            Supplier = new ExtractedSupplierSchema
            {
                Name = "Alpine Precision Tooling AG",
                Address = "Bahnhofstrasse 42, 8001 Zurich, Switzerland",
                TaxId = "CHE-114.892.301",
                Email = "billing@alpinetooling.example"
            },
            Customer = new ExtractedCustomerSchema
            {
                Name = "Vanguard Manufacturing Ltd.",
                Address = "14 Industrial Park Rd, Birmingham, UK",
                TaxId = "GB772190411"
            },
            Currency = "EUR",
            Subtotal = 1800.00m,
            TaxAmount = 144.00m,
            Discount = 0m,
            Total = 2150.00m,
            PaymentTerms = "Due on Receipt",
            LineItems =
            [
                new ExtractedLineItemSchema { Description = "CNC Carbide End Mill Set (12mm)", Quantity = 6, UnitPrice = 300m, Total = 1800m }
            ],
            MissingFields = ["payment_reference"],
            Warnings = ["Preloaded synthetic demo sample illustrating automated validation detection of arithmetic & date anomalies."]
        };

        await SeedDocumentRecordAsync(
            "demo-alpine-discrepancy-inv-8891.pdf",
            "application/pdf",
            sample2Bytes,
            sample2Schema,
            now.AddHours(-3),
            durationMs: 1420,
            isApproved: false,
            correctedFields: null,
            cancellationToken);

        // Sample 3: Scanned PNG Image Invoice reviewed & approved with human correction
        var sample3Bytes = BuildSyntheticInvoicePng(
            "LUMINA DESIGN STUDIO",
            "INVOICE: LUM-2026-3019",
            "Date: 2026-03-18  |  Due: 2026-04-17  |  Currency: GBP",
            "Client: Horizon FinTech PLC, 22 Bishopsgate, London",
            "1x SaaS Design System & Component Audit ........ GBP 3,200.00",
            "1x Accessibility WCAG 2.2 Verification ......... GBP   800.00",
            "Subtotal: GBP 4,000.00  |  VAT (20%): GBP 800.00  |  Total: GBP 4,800.00");

        var sample3Schema = new ExtractedInvoiceSchema
        {
            DocumentType = "invoice",
            InvoiceNumber = "LUM-2026-3019",
            InvoiceDate = "2026-03-18",
            DueDate = "2026-04-17",
            Supplier = new ExtractedSupplierSchema
            {
                Name = "Lumina Design Studio Ltd.",
                Address = "19 Shoreditch High St, London, E1 6PG",
                TaxId = "GB449182003",
                Email = "accounts@luminadesign.example"
            },
            Customer = new ExtractedCustomerSchema
            {
                Name = "Horizon FinTech PLC",
                Address = "22 Bishopsgate, London, EC2N 4BQ",
                TaxId = "GB901223811"
            },
            Currency = "GBP",
            Subtotal = 4000.00m,
            TaxAmount = 800.00m,
            Discount = 0m,
            Total = 4800.00m,
            PaymentTerms = "Net 30",
            PaymentReference = "LUM-3019",
            LineItems =
            [
                new ExtractedLineItemSchema { Description = "SaaS Design System & Component Audit", Quantity = 1, UnitPrice = 3200m, TaxRate = 20m, TaxAmount = 640m, Total = 3200m },
                new ExtractedLineItemSchema { Description = "Accessibility WCAG 2.2 Verification", Quantity = 1, UnitPrice = 800m, TaxRate = 20m, TaxAmount = 160m, Total = 800m }
            ],
            MissingFields = [],
            Warnings = ["Preloaded synthetic image demo sample with human review approval."]
        };

        await SeedDocumentRecordAsync(
            "demo-lumina-design-inv-3019.png",
            "image/png",
            sample3Bytes,
            sample3Schema,
            now.AddHours(-1),
            durationMs: 1650,
            isApproved: true,
            correctedFields: ["payment_reference"],
            cancellationToken);

        logger.LogInformation("Seeded 3 synthetic demo documents successfully.");
    }

    private async Task SeedDocumentRecordAsync(
        string fileName,
        string contentType,
        byte[] fileBytes,
        ExtractedInvoiceSchema schema,
        DateTimeOffset timestamp,
        long durationMs,
        bool isApproved,
        List<string>? correctedFields,
        CancellationToken cancellationToken)
    {
        var docId = Guid.NewGuid();
        var ext = Path.GetExtension(fileName);
        var safeFileName = $"{docId:N}{ext}";

        await using var ms = new MemoryStream(fileBytes, writable: false);
        var storagePath = await storage.SaveAsync(safeFileName, ms, cancellationToken);

        var hash = Convert.ToHexStringLower(SHA256.HashData(fileBytes));
        var extractionId = Guid.NewGuid();
        var domainInvoice = schema.ToDomainInvoice(extractionId);
        var validationReport = InvoiceBusinessValidator.Validate(domainInvoice);

        var document = new Document
        {
            Id = docId,
            OriginalFileName = fileName,
            StoredFileName = safeFileName,
            StoragePath = storagePath,
            ContentType = contentType,
            FileSizeBytes = fileBytes.Length,
            FileHashSha256 = hash,
            PageCount = 1,
            DocumentType = DocumentType.Invoice,
            IsDemoDocument = true,
            IsRecordedResult = true,
            UploadedBy = "demo-seeder",
            CreatedAt = timestamp,
            UpdatedAt = timestamp.AddSeconds(2),
            ProcessedAt = timestamp.AddSeconds(2)
        };

        document.CompleteExtraction(DocumentType.Invoice, validationReport.Outcome, isRecordedResult: true, timestamp.AddSeconds(2));
        if (isApproved)
        {
            document.MarkReviewed(validationReport.Outcome, approve: true, timestamp.AddMinutes(5));
        }

        var extraction = new ExtractionResult
        {
            Id = extractionId,
            DocumentId = docId,
            DetectedDocumentType = DocumentType.Invoice,
            RawAiResponseJson = JsonSerializer.Serialize(schema, JsonOptions),
            Invoice = domainInvoice,
            ValidationOutcome = validationReport.Outcome,
            ValidationFindings = validationReport.Findings
                .Select(f => new ValidationFinding
                {
                    ExtractionResultId = extractionId,
                    RuleCode = f.RuleCode,
                    FieldPath = f.FieldPath,
                    Severity = f.Severity,
                    Message = f.Message
                })
                .ToList(),
            AiMissingFields = schema.MissingFields ?? [],
            AiWarnings = schema.Warnings ?? [],
            CorrectedFields = correctedFields ?? [],
            ProviderName = "RecordedDemo",
            ModelName = "recorded-demo-catalog-v1",
            IsRecordedDemo = true,
            PromptTokens = 0,
            CompletionTokens = 0,
            TotalTokens = 0,
            ProcessingDurationMs = durationMs,
            HasHumanCorrections = correctedFields is { Count: > 0 },
            IsApproved = isApproved,
            ReviewedBy = isApproved ? "finance-reviewer (demo)" : null,
            ReviewedAt = isApproved ? timestamp.AddMinutes(5) : null,
            ReviewNotes = isApproved ? "Verified payment reference against PO." : null,
            CreatedAt = timestamp,
            UpdatedAt = timestamp.AddSeconds(2)
        };

        document.ExtractionResult = extraction;
        document.ProcessingAttempts.Add(new ProcessingAttempt
        {
            DocumentId = docId,
            AttemptNumber = 1,
            ProviderName = "RecordedDemo",
            ModelName = "recorded-demo-catalog-v1",
            IsSuccess = true,
            IsRecordedDemo = true,
            StartedAt = timestamp,
            CompletedAt = timestamp.AddMilliseconds(durationMs),
            DurationMs = durationMs,
            PromptTokens = 0,
            CompletionTokens = 0,
            TotalTokens = 0,
            ValidationOutcome = validationReport.Outcome
        });

        document.AuditEntries.Add(new AuditEntry
        {
            DocumentId = docId,
            Action = "DemoSampleSeeded",
            Actor = "system",
            Summary = "Preloaded synthetic demo document with recorded extraction result.",
            CreatedAt = timestamp
        });

        if (isApproved)
        {
            document.AuditEntries.Add(new AuditEntry
            {
                DocumentId = docId,
                Action = "ExtractionApproved",
                Actor = "finance-reviewer (demo)",
                Summary = "Demo review completed: verified payment_reference and approved extraction.",
                ChangesJson = """{"payment_reference":{"before":null,"after":"LUM-3019"}}""",
                CreatedAt = timestamp.AddMinutes(5)
            });
        }

        dbContext.Documents.Add(document);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Re-materializes synthetic demo PDFs/PNGs if ephemeral container storage was wiped after scale-to-zero,
    /// and prunes orphaned temporary visitor records whose ephemeral files no longer exist.
    /// </summary>
    private async Task EnsureExistingDemoFilesPresentAsync(CancellationToken cancellationToken)
    {
        var allDocs = await dbContext.Documents.ToListAsync(cancellationToken);
        var orphanedVisitorDocs = new List<Document>();

        foreach (var doc in allDocs)
        {
            if (await storage.ExistsAsync(doc.StoragePath, cancellationToken))
            {
                continue;
            }

            if (!doc.IsDemoDocument)
            {
                orphanedVisitorDocs.Add(doc);
                continue;
            }

            byte[]? regenerated = doc.OriginalFileName switch
            {
                "demo-northwind-cloud-inv-2026-104.pdf" => BuildSyntheticInvoicePdf(
                    "INVOICE #INV-2026-104",
                    "Northwind Cloud Infrastructure Inc.",
                    "400 Pine Street, Suite 900, Seattle, WA 98101 | Tax ID: US-91-8841205",
                    "Bill To: Acme Logistics GmbH, Friedrichstrasse 118, 10117 Berlin (VAT: DE298410552)",
                    "Invoice Date: 2026-03-01   |   Due Date: 2026-03-31   |   Terms: Net 30   |   Currency: USD",
                    [
                        ("1. Managed Kubernetes Cluster - Production Tier", "1", "$1,600.00", "$1,600.00"),
                        ("2. PostgreSQL High-Availability Storage (2 TB)", "2", "$425.00", "$850.00")
                    ],
                    "Subtotal: $2,450.00   |   Tax (10%): $245.00   |   Grand Total: $2,695.00"),
                "demo-alpine-discrepancy-inv-8891.pdf" => BuildSyntheticInvoicePdf(
                    "INVOICE #ALP-8891",
                    "Alpine Precision Tooling AG",
                    "Bahnhofstrasse 42, 8001 Zurich, Switzerland | VAT: CHE-114.892.301",
                    "Bill To: Vanguard Manufacturing Ltd., 14 Industrial Park Rd, Birmingham, UK",
                    "Invoice Date: 2026-03-12   |   Due Date: 2026-03-05   |   Currency: EUR",
                    [
                        ("1. CNC Carbide End Mill Set (12mm)", "6", "EUR 300.00", "EUR 1,800.00")
                    ],
                    "Subtotal: EUR 1,800.00   |   VAT (8%): EUR 144.00   |   Stated Total: EUR 2,150.00 (Discrepancy!)"),
                "demo-lumina-design-inv-3019.png" => BuildSyntheticInvoicePng(
                    "LUMINA DESIGN STUDIO",
                    "INVOICE: LUM-2026-3019",
                    "Date: 2026-03-18  |  Due: 2026-04-17  |  Currency: GBP",
                    "Client: Horizon FinTech PLC, 22 Bishopsgate, London",
                    "1x SaaS Design System & Component Audit ........ GBP 3,200.00",
                    "1x Accessibility WCAG 2.2 Verification ......... GBP   800.00",
                    "Subtotal: GBP 4,000.00  |  VAT (20%): GBP 800.00  |  Total: GBP 4,800.00"),
                _ => null
            };

            if (regenerated is not null)
            {
                await using var ms = new MemoryStream(regenerated, writable: false);
                await storage.SaveAtPathAsync(doc.StoragePath, ms, cancellationToken);
                logger.LogInformation("Restored missing demo file '{FileName}' at '{StoragePath}'.", doc.OriginalFileName, doc.StoragePath);
            }
        }

        if (orphanedVisitorDocs.Count > 0)
        {
            dbContext.Documents.RemoveRange(orphanedVisitorDocs);
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Pruned {Count} temporary visitor document record(s) whose ephemeral files were cleared on container restart.",
                orphanedVisitorDocs.Count);
        }
    }

    public static byte[] BuildSyntheticInvoicePdf(
        string title,
        string supplier,
        string supplierMeta,
        string customerLine,
        string datesLine,
        IReadOnlyList<(string Description, string Qty, string UnitPrice, string LineTotal)> items,
        string totalsLine)
    {
        var builder = new PdfDocumentBuilder();
        var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var fontBold = builder.AddStandard14Font(Standard14Font.HelveticaBold);
        var fontRegular = builder.AddStandard14Font(Standard14Font.Helvetica);

        double y = 780;
        page.AddText(supplier, 18m, new PdfPoint(45, y), fontBold);
        y -= 20;
        page.AddText(supplierMeta, 9.5m, new PdfPoint(45, y), fontRegular);
        y -= 32;
        page.AddText(title, 15m, new PdfPoint(45, y), fontBold);
        y -= 22;
        page.AddText(customerLine, 10.5m, new PdfPoint(45, y), fontRegular);
        y -= 18;
        page.AddText(datesLine, 10m, new PdfPoint(45, y), fontRegular);
        y -= 32;

        page.AddText("DESCRIPTION", 10m, new PdfPoint(45, y), fontBold);
        page.AddText("QTY", 10m, new PdfPoint(340, y), fontBold);
        page.AddText("UNIT PRICE", 10m, new PdfPoint(390, y), fontBold);
        page.AddText("LINE TOTAL", 10m, new PdfPoint(475, y), fontBold);
        y -= 18;

        foreach (var item in items)
        {
            page.AddText(item.Description, 10m, new PdfPoint(45, y), fontRegular);
            page.AddText(item.Qty, 10m, new PdfPoint(345, y), fontRegular);
            page.AddText(item.UnitPrice, 10m, new PdfPoint(390, y), fontRegular);
            page.AddText(item.LineTotal, 10m, new PdfPoint(475, y), fontRegular);
            y -= 18;
        }

        y -= 26;
        page.AddText(totalsLine, 11m, new PdfPoint(45, y), fontBold);
        y -= 35;
        page.AddText("SYNTHETIC DEMO DOCUMENT - GENERATED FOR DOCUFLOW AI SHOWCASE", 8.5m, new PdfPoint(45, y), fontRegular);

        return builder.Build();
    }

    public static byte[] BuildSyntheticInvoicePng(params string[] lines)
    {
        int width = 900;
        int height = 640;
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);

        using var borderPaint = new SKPaint
        {
            Color = new SKColor(226, 232, 240),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 3
        };
        canvas.DrawRect(24, 24, width - 48, height - 48, borderPaint);

        using var headerBar = new SKPaint
        {
            Color = new SKColor(15, 23, 42),
            Style = SKPaintStyle.Fill
        };
        canvas.DrawRect(24, 24, width - 48, 72, headerBar);

        using var headerFont = new SKFont(SKTypeface.Default, 24);
        using var headerTextPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawText(lines.FirstOrDefault() ?? "INVOICE", 48, 68, SKTextAlign.Left, headerFont, headerTextPaint);

        using var bodyFont = new SKFont(SKTypeface.Default, 17);
        using var boldFont = new SKFont(SKTypeface.Default, 19);
        using var textPaint = new SKPaint { Color = new SKColor(30, 41, 59), IsAntialias = true };
        using var mutedPaint = new SKPaint { Color = new SKColor(100, 116, 139), IsAntialias = true };

        float y = 145;
        for (int i = 1; i < lines.Length; i++)
        {
            bool isLast = i == lines.Length - 1;
            canvas.DrawText(lines[i], 48, y, SKTextAlign.Left, isLast ? boldFont : bodyFont, textPaint);
            y += isLast ? 56 : 48;
        }

        using var footerFont = new SKFont(SKTypeface.Default, 13);
        canvas.DrawText("SYNTHETIC DEMO IMAGE - GENERATED FOR DOCUFLOW AI PORTFOLIO", 48, height - 48, SKTextAlign.Left, footerFont, mutedPaint);

        using var image = surface.Snapshot();
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 92);
        return encoded.ToArray();
    }
}
