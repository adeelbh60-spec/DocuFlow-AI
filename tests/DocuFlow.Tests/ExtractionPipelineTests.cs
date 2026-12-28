using System.Net;
using System.Text;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using DocuFlow.Application.Configuration;
using DocuFlow.Domain.Entities;
using DocuFlow.Infrastructure.AI;
using DocuFlow.Infrastructure.Documents;
using DocuFlow.Infrastructure.Seeding;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace DocuFlow.Tests;

public class ExtractionPipelineTests
{
    private static DocumentContentExtractor CreateExtractor(int maxPages = 5) =>
        new(
            Options.Create(new DocumentProcessingOptions
            {
                MaxPdfPages = maxPages,
                MaxUploadSizeBytes = 10 * 1024 * 1024,
                MinCharsPerDigitalPdfPage = 30,
                MaxRenderedPageDimensionPx = 1200
            }),
            NullLogger<DocumentContentExtractor>.Instance);

    [Fact]
    public async Task DocumentContentExtractor_InspectsAndExtractsRealPdfText()
    {
        var extractor = CreateExtractor();
        var pdfBytes = DemoDatabaseSeeder.BuildSyntheticInvoicePdf(
            "INVOICE #TEST-900",
            "Contoso Engineering Corp",
            "Seattle, WA | Tax ID: US-12-3456789",
            "Bill To: Fabrikam Inc",
            "Invoice Date: 2026-03-20 | Due Date: 2026-04-19 | Currency: USD",
            [("Cloud Compute Credits", "2", "$250.00", "$500.00")],
            "Subtotal: $500.00 | Tax: $50.00 | Grand Total: $550.00");

        var header = extractor.ValidateAndInspect("invoice.pdf", pdfBytes);
        Assert.Equal("application/pdf", header.CanonicalContentType);
        Assert.Equal(".pdf", header.CanonicalExtension);
        Assert.Equal(1, header.PageCount);

        var doc = new Document
        {
            OriginalFileName = "invoice.pdf",
            ContentType = "application/pdf",
            PageCount = 1
        };

        using var ms = new MemoryStream(pdfBytes);
        var prepared = await extractor.PrepareForExtractionAsync(doc, ms);

        Assert.True(prepared.HasSufficientDigitalText);
        Assert.Single(prepared.PagesText);
        Assert.Contains("INVOICE #TEST-900", prepared.PagesText[0].Text);
        Assert.Contains("Contoso Engineering Corp", prepared.PagesText[0].Text);
    }

    [Fact]
    public async Task DocumentContentExtractor_InspectsAndResizesValidPngImage()
    {
        var extractor = CreateExtractor();
        var pngBytes = DemoDatabaseSeeder.BuildSyntheticInvoicePng(
            "TEST VENDOR",
            "INVOICE: PNG-101",
            "Total: USD 120.00");

        var header = extractor.ValidateAndInspect("receipt.png", pngBytes);
        Assert.Equal("image/png", header.CanonicalContentType);
        Assert.Equal(1, header.PageCount);

        var doc = new Document
        {
            OriginalFileName = "receipt.png",
            ContentType = "image/png",
            PageCount = 1
        };

        using var ms = new MemoryStream(pngBytes);
        var prepared = await extractor.PrepareForExtractionAsync(doc, ms);

        Assert.False(prepared.HasSufficientDigitalText);
        Assert.Single(prepared.VisionImages);
        Assert.NotEmpty(prepared.VisionImages[0].ImageBytes);
    }

    [Fact]
    public void DocumentContentExtractor_RejectsSpoofedExtensionWithPlainTextBytes()
    {
        var extractor = CreateExtractor();
        var spoofedBytes = Encoding.UTF8.GetBytes("This is plain text pretending to be a PDF file.");

        Assert.Throws<UnsupportedDocumentException>(() =>
            extractor.ValidateAndInspect("malicious.pdf", spoofedBytes));
    }

    [Fact]
    public async Task GroqExtractionProvider_PerformsBoundedRepairRetry_WhenFirstResponseIsInvalidJson()
    {
        int callCount = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            callCount++;
            var contentJson = callCount == 1
                ? """{"model":"qwen/qwen3.8-27b","choices":[{"message":{"content":"NOT_VALID_JSON"}}],"usage":{"prompt_tokens":100,"completion_tokens":20,"total_tokens":120}}"""
                : """{"model":"qwen/qwen3.8-27b","choices":[{"message":{"content":"```json\n{\"document_type\":\"invoice\",\"invoice_number\":\"INV-501\",\"invoice_date\":\"2026-03-01\",\"currency\":\"USD\",\"total\":99.50}\n```"}}],"usage":{"prompt_tokens":110,"completion_tokens":40,"total_tokens":150}}""";

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(contentJson, Encoding.UTF8, "application/json")
            };
        });

        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.com/openai/v1/") };
        var provider = new GroqExtractionProvider(
            httpClient,
            Options.Create(new GroqOptions
            {
                ApiKey = "gsk_test_dummy_key_not_real",
                Model = "qwen/qwen3.8-27b",
                MaxInvalidJsonRetries = 1
            }),
            NullLogger<GroqExtractionProvider>.Instance);

        var doc = new Document { OriginalFileName = "test.pdf", ContentType = "application/pdf" };
        var prepared = new PreparedDocumentContent(doc.Id, "test.pdf", "application/pdf", 1, [new ExtractedPageText(1, "Invoice INV-501")], true, []);

        var result = await provider.ExtractAsync(new ExtractionProviderRequest(doc, prepared, "abc"));

        Assert.Equal(2, callCount);
        Assert.Equal("INV-501", result.ExtractedData.InvoiceNumber);
        Assert.Equal(99.50m, result.ExtractedData.Total);
        Assert.Equal(270, result.TotalTokens);
    }

    [Theory]
    [InlineData("14.2s", 16)]
    [InlineData("1m5.1s", 67)]
    [InlineData("850ms", 2)]
    public void TryParseGroqDurationToken_ParsesGroqResetHeadersCorrectly(string rawHeader, int expectedSeconds)
    {
        var parsed = GroqExtractionProvider.TryParseGroqDurationToken(rawHeader);
        Assert.NotNull(parsed);
        Assert.Equal(expectedSeconds, (int)parsed!.Value.TotalSeconds);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
