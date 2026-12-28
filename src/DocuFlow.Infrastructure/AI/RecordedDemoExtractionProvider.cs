using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocuFlow.Infrastructure.AI;

/// <summary>
/// Deterministic recorded/heuristic fallback provider used when live Groq inference is unconfigured
/// or daily demo quota has been reached, ensuring zero-cost demo usability.
/// </summary>
public sealed class RecordedDemoExtractionProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly Dictionary<string, ExtractedInvoiceSchema> PrecomputedByFileKey =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["demo-northwind-cloud-inv-2026-104.pdf"] = new ExtractedInvoiceSchema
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
                Discount = 0.00m,
                Total = 2695.00m,
                PaymentTerms = "Net 30",
                PaymentReference = "NW-REF-2026-104",
                LineItems =
                [
                    new ExtractedLineItemSchema
                    {
                        Description = "Managed Kubernetes Cluster - Production Tier",
                        Quantity = 1,
                        UnitPrice = 1600.00m,
                        TaxRate = 10m,
                        TaxAmount = 160.00m,
                        Total = 1600.00m
                    },
                    new ExtractedLineItemSchema
                    {
                        Description = "PostgreSQL High-Availability Storage (2 TB)",
                        Quantity = 2,
                        UnitPrice = 425.00m,
                        TaxRate = 10m,
                        TaxAmount = 85.00m,
                        Total = 850.00m
                    }
                ],
                MissingFields = [],
                Warnings = ["Recorded demo extraction result (no live API tokens billed)."]
            },
            ["demo-alpine- discrepancy-inv-8891.pdf"] = new ExtractedInvoiceSchema
            {
                DocumentType = "invoice",
                InvoiceNumber = "ALP-8891",
                InvoiceDate = "2026-03-12",
                DueDate = "2026-03-05", // Intentional warning: due date precedes invoice date
                Supplier = new ExtractedSupplierSchema
                {
                    Name = "Alpine Precision Tooling AG",
                    Address = "Bahnhofstrasse 42, 8001 Zurich, Switzerland",
                    TaxId = "CHE-114.892.301",
                    Email = "invoices@alpinetooling.example"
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
                Total = 2150.00m, // Intentional math mismatch for review workflow showcase!
                PaymentTerms = "Due on Receipt",
                LineItems =
                [
                    new ExtractedLineItemSchema
                    {
                        Description = "CNC Carbide End Mill Set (12mm)",
                        Quantity = 6,
                        UnitPrice = 300.00m,
                        Total = 1800.00m
                    }
                ],
                MissingFields = ["payment_reference"],
                Warnings = ["Recorded demo sample containing intentional total & due-date discrepancies to demonstrate human review."]
            }
        };

    public ExtractionProviderResult ExtractRecorded(ExtractionProviderRequest request, string fallbackReason)
    {
        var sw = Stopwatch.StartNew();

        if (PrecomputedByFileKey.TryGetValue(request.Document.OriginalFileName, out var precomputed))
        {
            var raw = JsonSerializer.Serialize(precomputed, JsonOptions);
            sw.Stop();
            return new ExtractionProviderResult(
                precomputed,
                raw,
                ProviderName: "RecordedDemo",
                ModelName: "recorded-demo-catalog-v1",
                IsRecordedDemo: true,
                PromptTokens: 0,
                CompletionTokens: 0,
                TotalTokens: 0,
                DurationMs: Math.Max(12, sw.ElapsedMilliseconds));
        }

        // Heuristic text extraction fallback for user-uploaded PDFs when running offline / without API key
        var combinedText = string.Join("\n", request.Content.PagesText.Select(p => p.Text));
        var extracted = ExtractHeuristicallyFromText(combinedText, request.Document.OriginalFileName, fallbackReason);
        var json = JsonSerializer.Serialize(extracted, JsonOptions);
        sw.Stop();

        return new ExtractionProviderResult(
            extracted,
            json,
            ProviderName: "RecordedDemo",
            ModelName: "deterministic-demo-fallback-v1",
            IsRecordedDemo: true,
            PromptTokens: 0,
            CompletionTokens: 0,
            TotalTokens: 0,
            DurationMs: Math.Max(15, sw.ElapsedMilliseconds));
    }

    private static ExtractedInvoiceSchema ExtractHeuristicallyFromText(
        string text,
        string fileName,
        string fallbackReason)
    {
        var warnings = new List<string>
        {
            $"Recorded/Demo mode active ({fallbackReason}). Configure GROQ_API_KEY for multimodal LLM extraction."
        };
        var missing = new List<string>();

        if (string.IsNullOrWhiteSpace(text))
        {
            missing.AddRange(["invoice_number", "invoice_date", "supplier.name", "total", "currency"]);
            warnings.Add("Uploaded file is an image or scanned PDF without embedded digital text, and live vision AI is currently unavailable.");

            return new ExtractedInvoiceSchema
            {
                DocumentType = "invoice",
                Supplier = new ExtractedSupplierSchema { Name = Path.GetFileNameWithoutExtension(fileName) },
                MissingFields = missing,
                Warnings = warnings,
                LineItems = []
            };
        }

        var invNum = MatchFirst(text, @"(?:Invoice\s*(?:No\.?|Number|#)\s*[:\-]?\s*)([A-Z0-9][A-Z0-9\-/]{2,30})");
        var invDate = NormalizeMatchedDate(MatchFirst(text, @"(?:Invoice\s*Date|Date)\s*[:\-]?\s*(\d{4}-\d{2}-\d{2}|\d{2}/\d{2}/\d{4})"));
        var dueDate = NormalizeMatchedDate(MatchFirst(text, @"(?:Due\s*Date)\s*[:\-]?\s*(\d{4}-\d{2}-\d{2}|\d{2}/\d{2}/\d{4})"));
        var supplierName = MatchFirst(text, @"(?:Supplier|From|Vendor)\s*[:\-]?\s*([^\r\n]{3,80})")
            ?? text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        var customerName = MatchFirst(text, @"(?:Bill\s*To|Customer|Client)\s*[:\-]?\s*([^\r\n]{3,80})");

        string? currency = null;
        if (Regex.IsMatch(text, @"\bEUR\b|€")) currency = "EUR";
        else if (Regex.IsMatch(text, @"\bGBP\b|£")) currency = "GBP";
        else if (Regex.IsMatch(text, @"\bCAD\b")) currency = "CAD";
        else if (Regex.IsMatch(text, @"\bUSD\b|\$")) currency = "USD";

        decimal? subtotal = ParseDecimal(MatchFirst(text, @"Subtotal\s*[:\-]?\s*[$€£]?\s*([0-9]+(?:,[0-9]{3})*(?:\.[0-9]{2})?)"));
        decimal? tax = ParseDecimal(MatchFirst(text, @"(?:Tax|VAT)\s*(?:\([0-9.% ]+\))?\s*[:\-]?\s*[$€£]?\s*([0-9]+(?:,[0-9]{3})*(?:\.[0-9]{2})?)"));
        decimal? discount = ParseDecimal(MatchFirst(text, @"Discount\s*[:\-]?\s*\-?[$€£]?\s*([0-9]+(?:,[0-9]{3})*(?:\.[0-9]{2})?)"));
        decimal? total = ParseDecimal(MatchFirst(text, @"(?:Grand\s*Total|Total\s*Due|Amount\s*Due|Total)\s*[:\-]?\s*[$€£]?\s*([0-9]+(?:,[0-9]{3})*(?:\.[0-9]{2})?)"));

        if (invNum is null) missing.Add("invoice_number");
        if (invDate is null) missing.Add("invoice_date");
        if (total is null) missing.Add("total");
        if (currency is null) missing.Add("currency");

        return new ExtractedInvoiceSchema
        {
            DocumentType = "invoice",
            InvoiceNumber = invNum,
            InvoiceDate = invDate,
            DueDate = dueDate,
            Supplier = new ExtractedSupplierSchema { Name = supplierName },
            Customer = new ExtractedCustomerSchema { Name = customerName },
            Currency = currency,
            Subtotal = subtotal,
            TaxAmount = tax,
            Discount = discount,
            Total = total,
            LineItems = subtotal.HasValue
                ? [
                    new ExtractedLineItemSchema
                    {
                        Description = "Extracted Summary Item (Demo Heuristic Mode)",
                        Quantity = 1,
                        UnitPrice = subtotal,
                        Total = subtotal
                    }
                  ]
                : [],
            MissingFields = missing,
            Warnings = warnings
        };
    }

    private static string? MatchFirst(string input, string pattern)
    {
        var match = Regex.Match(input, pattern, RegexOptions.IgnoreCase);
        return match.Success && match.Groups.Count > 1 ? match.Groups[1].Value.Trim() : null;
    }

    private static string? NormalizeMatchedDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso))
        {
            return iso.ToString("yyyy-MM-dd");
        }

        if (DateOnly.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed.ToString("yyyy-MM-dd");
        }

        return raw;
    }

    private static decimal? ParseDecimal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = raw.Replace(",", "");
        return decimal.TryParse(clean, NumberStyles.Number, CultureInfo.InvariantCulture, out var val) ? val : null;
    }
}

/// <summary>
/// Orchestrates live Groq multimodal inference with configurable Demo Mode daily quota enforcement
/// and recorded fallback when live AI is unconfigured or unavailable.
/// </summary>
public sealed class AdaptiveDocumentExtractionProvider(
    GroqExtractionProvider groqProvider,
    RecordedDemoExtractionProvider recordedDemoProvider,
    IDemoQuotaService demoQuotaService,
    IOptions<DemoModeOptions> demoOptions,
    ILogger<AdaptiveDocumentExtractionProvider> logger) : IDocumentExtractionProvider
{
    public string ProviderName => groqProvider.IsLiveConfigured ? groqProvider.ProviderName : "RecordedDemo";
    public string ConfiguredModel => groqProvider.IsLiveConfigured ? groqProvider.ConfiguredModel : "recorded-demo-v1";
    public bool IsLiveConfigured => groqProvider.IsLiveConfigured;

    public async Task<ExtractionProviderResult> ExtractAsync(
        ExtractionProviderRequest request,
        CancellationToken cancellationToken = default)
    {
        var demo = demoOptions.Value;

        if (!groqProvider.IsLiveConfigured)
        {
            if (demo.Enabled && demo.FallbackToRecordedOnQuotaOrUnconfigured)
            {
                logger.LogInformation(
                    "GROQ_API_KEY is not configured; serving recorded/demo extraction for DocumentId={DocumentId}",
                    request.Document.Id);
                return recordedDemoProvider.ExtractRecorded(request, "live Groq API key not configured");
            }

            throw new InvalidOperationException("Live AI extraction is not configured (missing Groq API key).");
        }

        if (!await demoQuotaService.TryConsumeLiveQuotaAsync(cancellationToken))
        {
            if (demo.FallbackToRecordedOnQuotaOrUnconfigured)
            {
                logger.LogWarning(
                    "Daily live demo inference quota ({Limit} req / {TokenLimit} tok) exhausted; falling back to recorded demo provider for DocumentId={DocumentId}",
                    demoQuotaService.GetDailyLimit(),
                    demo.DailyLiveTokenQuota,
                    request.Document.Id);
                return recordedDemoProvider.ExtractRecorded(request, $"daily live inference quota ({demoQuotaService.GetDailyLimit()} req / {demo.DailyLiveTokenQuota:N0} tokens) reached");
            }

            throw new InvalidOperationException($"Daily live inference quota ({demoQuotaService.GetDailyLimit()}) has been exhausted.");
        }

        try
        {
            var result = await groqProvider.ExtractAsync(request, cancellationToken);
            if (result.TotalTokens is > 0)
            {
                await demoQuotaService.RecordLiveTokensAsync(result.TotalTokens.Value, cancellationToken);
            }

            return result;
        }
        catch (HttpRequestException)
        {
            // Refund uncompleted rate-limited/transient slot so background retry can use it
            await demoQuotaService.RefundLiveQuotaSlotAsync(cancellationToken);
            throw;
        }
    }
}
