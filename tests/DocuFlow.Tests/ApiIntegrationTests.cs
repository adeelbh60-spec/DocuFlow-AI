using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Configuration;
using DocuFlow.Application.Contracts;
using DocuFlow.Application.DTOs;
using DocuFlow.Infrastructure.Persistence;
using DocuFlow.Infrastructure.Seeding;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DocuFlow.Tests;

public sealed class ControllableFakeExtractionProvider : IDocumentExtractionProvider
{
    public string ProviderName => "FakeTestProvider";
    public string ConfiguredModel => "fake-qwen-vision-test";
    public bool IsLiveConfigured => true;

    public bool ShouldFailNext { get; set; }

    public Task<ExtractionProviderResult> ExtractAsync(
        ExtractionProviderRequest request,
        CancellationToken cancellationToken = default)
    {
        if (ShouldFailNext)
        {
            throw new InvalidOperationException("Simulated upstream AI provider failure.");
        }

        var schema = new ExtractedInvoiceSchema
        {
            DocumentType = "invoice",
            InvoiceNumber = "INV-INT-2026-01",
            InvoiceDate = "2026-03-15",
            DueDate = "2026-04-14",
            Supplier = new ExtractedSupplierSchema
            {
                Name = "Tailspin Cloud Solutions",
                Address = "88 Innovation Blvd, Austin, TX",
                TaxId = "US-77-9988776",
                Email = "billing@tailspin.example"
            },
            Customer = new ExtractedCustomerSchema
            {
                Name = "AdventureWorks Corp",
                Address = "10 Enterprise Way, Denver, CO",
                TaxId = "US-84-1234567"
            },
            Currency = "USD",
            Subtotal = 1000.00m,
            TaxAmount = 80.00m,
            Discount = 0m,
            Total = 1080.00m,
            PaymentTerms = "Net 30",
            LineItems =
            [
                new ExtractedLineItemSchema
                {
                    Description = "API Platform Subscription",
                    Quantity = 2,
                    UnitPrice = 500.00m,
                    TaxRate = 8m,
                    TaxAmount = 80.00m,
                    Total = 1000.00m
                }
            ],
            MissingFields = [],
            Warnings = []
        };

        var rawJson = JsonSerializer.Serialize(schema);
        return Task.FromResult(new ExtractionProviderResult(
            schema,
            rawJson,
            ProviderName,
            ConfiguredModel,
            IsRecordedDemo: false,
            PromptTokens: 420,
            CompletionTokens: 180,
            TotalTokens: 600,
            DurationMs: 45));
    }
}

public sealed class DocuFlowApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _tempStorageDir = Path.Combine(Path.GetTempPath(), $"docuflow-tests-{Guid.NewGuid():N}");
    private string DbFilePath => Path.Combine(_tempStorageDir, "integration-tests.db");
    public ControllableFakeExtractionProvider FakeProvider { get; } = new();

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_tempStorageDir);
        return Task.CompletedTask;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "TestingCustom");
        builder.UseSetting("DocumentProcessing:StorageRootPath", _tempStorageDir);
        builder.UseSetting("BackgroundWorker:PollIntervalMilliseconds", "80");
        builder.UseSetting("BackgroundWorker:MaxRetryAttempts", "1");
        builder.UseSetting("BackgroundWorker:BaseRetryDelaySeconds", "1");
        builder.UseSetting("Groq:MinRequestIntervalMilliseconds", "0");
        builder.UseSetting("DemoMode:Enabled", "true");
        builder.UseSetting("DemoMode:SeedSampleDocuments", "true");
        builder.UseSetting("DemoMode:ProtectSeededDocumentsFromDeletion", "true");
        builder.UseSetting("RateLimiting:ApiRequestsPerMinute", "500");
        builder.UseSetting("RateLimiting:UploadsPerMinute", "200");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<DocuFlowDbContext>>();
            services.RemoveAll<DocuFlowDbContext>();

            services.AddDbContext<DocuFlowDbContext>(options =>
            {
                options.UseSqlite($"Data Source={DbFilePath}");
            });

            services.RemoveAll<IDocumentExtractionProvider>();
            services.AddSingleton<IDocumentExtractionProvider>(FakeProvider);
        });
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteConnection.ClearAllPools();

        if (Directory.Exists(_tempStorageDir))
        {
            try { Directory.Delete(_tempStorageDir, recursive: true); } catch { /* ignore */ }
        }
    }
}

public class ApiIntegrationTests(DocuFlowApiFactory factory) : IClassFixture<DocuFlowApiFactory>
{
    [Fact]
    public async Task HealthAndDashboardSummary_ReturnSeededDemoDataAndConnectedStatus()
    {
        var client = factory.CreateClient();

        var healthRes = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, healthRes.StatusCode);

        var summary = await client.GetFromJsonAsync<DashboardSummaryDto>("/api/dashboard/summary");
        Assert.NotNull(summary);
        Assert.True(summary!.TotalDocuments >= 3);
        Assert.True(summary.DemoDocumentsCount >= 3);

        var analytics = await client.GetFromJsonAsync<AiAnalyticsDto>("/api/analytics");
        Assert.NotNull(analytics);
        Assert.True(analytics!.TotalExtractionAttempts >= 3);

        var history = await client.GetFromJsonAsync<PagedResultDto<ProcessingAttemptDto>>("/api/processing-history");
        Assert.NotNull(history);
        Assert.True(history!.TotalCount >= 3);
    }

    [Fact]
    public async Task FullDocumentLifecycle_Upload_Process_DuplicateCheck_Review_Export_And_Delete()
    {
        factory.FakeProvider.ShouldFailNext = false;
        var client = factory.CreateClient();

        var pdfBytes = DemoDatabaseSeeder.BuildSyntheticInvoicePdf(
            "INVOICE #INV-INT-2026-01",
            "Tailspin Cloud Solutions",
            "88 Innovation Blvd, Austin, TX",
            "Bill To: AdventureWorks Corp",
            "Invoice Date: 2026-03-15 | Due Date: 2026-04-14 | Currency: USD",
            [("API Platform Subscription", "2", "$500.00", "$1,000.00")],
            "Subtotal: $1,000.00 | Tax: $80.00 | Grand Total: $1,080.00");

        // 1. Upload document
        using var form1 = new MultipartFormDataContent();
        var fileContent1 = new ByteArrayContent(pdfBytes);
        fileContent1.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form1.Add(fileContent1, "file", "tailspin-invoice.pdf");

        var uploadRes = await client.PostAsync("/api/documents", form1);
        Assert.Equal(HttpStatusCode.Created, uploadRes.StatusCode);
        var uploaded = await uploadRes.Content.ReadFromJsonAsync<UploadDocumentResponseDto>();
        Assert.NotNull(uploaded);

        // 2. Poll until background worker completes extraction
        var detail = await WaitForTerminalStatusAsync(client, uploaded!.Id);
        Assert.Equal("Completed", detail.Status);
        Assert.NotNull(detail.Extraction);
        Assert.Equal("INV-INT-2026-01", detail.Extraction!.Invoice!.InvoiceNumber);
        Assert.Equal(1080.00m, detail.Extraction.Invoice.Total);
        Assert.Equal(600, detail.Extraction.TotalTokens);

        // 3. Upload identical bytes again -> detects SHA-256 duplicate
        using var form2 = new MultipartFormDataContent();
        var fileContent2 = new ByteArrayContent(pdfBytes);
        fileContent2.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form2.Add(fileContent2, "file", "tailspin-copy.pdf");

        var dupRes = await client.PostAsync("/api/documents", form2);
        Assert.Equal(HttpStatusCode.Created, dupRes.StatusCode);
        var dupUploaded = await dupRes.Content.ReadFromJsonAsync<UploadDocumentResponseDto>();
        Assert.True(dupUploaded!.IsDuplicate);
        Assert.Equal(uploaded.Id, dupUploaded.DuplicateOfDocumentId);
        await WaitForTerminalStatusAsync(client, dupUploaded.Id);

        // 4. Stream original file securely
        var fileStreamRes = await client.GetAsync($"/api/documents/{uploaded.Id}/file");
        Assert.Equal(HttpStatusCode.OK, fileStreamRes.StatusCode);
        Assert.Equal("application/pdf", fileStreamRes.Content.Headers.ContentType?.MediaType);

        // 5. Save human correction & approve
        var originalRawAiJson = detail.Extraction.RawAiResponseJson;
        var reviewPayload = new ReviewExtractionRequest(
            DocumentType: "Invoice",
            InvoiceNumber: "INV-INT-2026-01-REV",
            InvoiceDate: "2026-03-15",
            DueDate: "2026-04-14",
            Supplier: detail.Extraction.Invoice.Supplier,
            Customer: detail.Extraction.Invoice.Customer,
            Currency: "USD",
            LineItems:
            [
                new ReviewLineItemInput("API Platform Subscription", 2m, 500m, 8m, 80m, 1000m)
            ],
            Subtotal: 1000.00m,
            TaxAmount: 80.00m,
            Discount: 0m,
            Total: 1080.00m,
            PaymentTerms: "Net 30",
            PaymentReference: "PO-9988",
            ReviewNotes: "Corrected invoice number suffix and added PO reference.",
            Approve: true);

        var patchRes = await client.PatchAsJsonAsync($"/api/documents/{uploaded.Id}/extraction", reviewPayload);
        Assert.Equal(HttpStatusCode.OK, patchRes.StatusCode);
        var reviewedExtraction = await patchRes.Content.ReadFromJsonAsync<ExtractionResultDto>();
        Assert.NotNull(reviewedExtraction);
        Assert.True(reviewedExtraction!.HasHumanCorrections);
        Assert.True(reviewedExtraction.IsApproved);
        Assert.Contains("invoice_number", reviewedExtraction.CorrectedFields);
        Assert.Contains("payment_reference", reviewedExtraction.CorrectedFields);
        // Raw AI extraction payload must never be silently overwritten
        Assert.Equal(originalRawAiJson, reviewedExtraction.RawAiResponseJson);

        // 6. Export JSON & CSV
        var jsonExportRes = await client.GetAsync($"/api/documents/{uploaded.Id}/export?format=json");
        Assert.Equal(HttpStatusCode.OK, jsonExportRes.StatusCode);
        var jsonText = await jsonExportRes.Content.ReadAsStringAsync();
        Assert.Contains("INV-INT-2026-01-REV", jsonText);

        var csvExportRes = await client.GetAsync($"/api/documents/{uploaded.Id}/export?format=csv");
        Assert.Equal(HttpStatusCode.OK, csvExportRes.StatusCode);
        var csvText = await csvExportRes.Content.ReadAsStringAsync();
        Assert.Contains("INV-INT-2026-01-REV", csvText);
        Assert.Contains("Tailspin Cloud Solutions", csvText);

        // 7. Delete user-uploaded document -> 204 NoContent, subsequent GET -> 404
        var delRes = await client.DeleteAsync($"/api/documents/{dupUploaded.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delRes.StatusCode);
        var getDeletedRes = await client.GetAsync($"/api/documents/{dupUploaded.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getDeletedRes.StatusCode);
    }

    [Fact]
    public async Task FailedExtraction_CanBeRetriedAndSucceeds()
    {
        var client = factory.CreateClient();
        factory.FakeProvider.ShouldFailNext = true;

        var pngBytes = DemoDatabaseSeeder.BuildSyntheticInvoicePng("RETRY VENDOR", "INV-RETRY-1", "Total: $300.00");
        using var form = new MultipartFormDataContent();
        var imgContent = new ByteArrayContent(pngBytes);
        imgContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(imgContent, "file", "retry-test.png");

        var uploadRes = await client.PostAsync("/api/documents", form);
        Assert.Equal(HttpStatusCode.Created, uploadRes.StatusCode);
        var uploaded = await uploadRes.Content.ReadFromJsonAsync<UploadDocumentResponseDto>();

        var failedDetail = await WaitForTerminalStatusAsync(client, uploaded!.Id);
        Assert.Equal("Failed", failedDetail.Status);
        Assert.NotNull(failedDetail.FailureReason);

        // Now allow provider to succeed and trigger retry endpoint
        factory.FakeProvider.ShouldFailNext = false;
        var retryRes = await client.PostAsync($"/api/documents/{uploaded.Id}/retry", null);
        Assert.Equal(HttpStatusCode.Accepted, retryRes.StatusCode);

        var recoveredDetail = await WaitForTerminalStatusAsync(client, uploaded.Id);
        Assert.True(recoveredDetail.Status is "Completed" or "NeedsReview");
        Assert.True(recoveredDetail.ProcessingAttempts.Count >= 2);
    }

    [Fact]
    public async Task Upload_SpoofedNonPdfContent_Returns415UnsupportedMediaType()
    {
        var client = factory.CreateClient();
        using var form = new MultipartFormDataContent();
        var badContent = new ByteArrayContent(Encoding.UTF8.GetBytes("<html>not a pdf</html>"));
        badContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(badContent, "file", "spoofed.pdf");

        var res = await client.PostAsync("/api/documents", form);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, res.StatusCode);
    }

    [Fact]
    public async Task ConcurrentAnonymousSessions_IsolateUploadedDocumentsAndFiles()
    {
        factory.FakeProvider.ShouldFailNext = false;

        var clientAlpha = factory.CreateClient();
        clientAlpha.DefaultRequestHeaders.Add("X-Demo-Session-Id", "session-alpha-111111111111");

        var clientBravo = factory.CreateClient();
        clientBravo.DefaultRequestHeaders.Add("X-Demo-Session-Id", "session-bravo-222222222222");

        var pdfBytes = DemoDatabaseSeeder.BuildSyntheticInvoicePdf(
            "INVOICE #ALPHA-PRIVATE-01",
            "Alpha Private Vendor",
            "Austin, TX",
            "Bill To: Alpha Client",
            "Invoice Date: 2026-03-15 | Currency: USD",
            [("Confidential Service", "1", "$500.00", "$500.00")],
            "Subtotal: $500.00 | Tax: $0.00 | Grand Total: $500.00");

        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(pdfBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(fileContent, "file", "alpha-confidential.pdf");

        var uploadRes = await clientAlpha.PostAsync("/api/documents", form);
        Assert.Equal(HttpStatusCode.Created, uploadRes.StatusCode);
        var uploaded = await uploadRes.Content.ReadFromJsonAsync<UploadDocumentResponseDto>();
        Assert.NotNull(uploaded);

        await WaitForTerminalStatusAsync(clientAlpha, uploaded!.Id);

        // Alpha can stream its own file and see it in its list
        var alphaFileRes = await clientAlpha.GetAsync($"/api/documents/{uploaded.Id}/file");
        Assert.Equal(HttpStatusCode.OK, alphaFileRes.StatusCode);

        var alphaList = await clientAlpha.GetFromJsonAsync<PagedResultDto<DocumentListItemDto>>("/api/documents");
        Assert.Contains(alphaList!.Items, d => d.Id == uploaded.Id);

        // Concurrent visitor Bravo sees the 3 shared demo samples, NOT Alpha's upload
        var bravoList = await clientBravo.GetFromJsonAsync<PagedResultDto<DocumentListItemDto>>("/api/documents");
        Assert.NotNull(bravoList);
        Assert.True(bravoList!.TotalCount >= 3);
        Assert.DoesNotContain(bravoList.Items, d => d.Id == uploaded.Id);

        // Bravo gets 404 NotFound when attempting direct IDOR access to Alpha's metadata, PDF file, export, or delete
        Assert.Equal(HttpStatusCode.NotFound, (await clientBravo.GetAsync($"/api/documents/{uploaded.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientBravo.GetAsync($"/api/documents/{uploaded.Id}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientBravo.GetAsync($"/api/documents/{uploaded.Id}/export?format=csv")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientBravo.DeleteAsync($"/api/documents/{uploaded.Id}")).StatusCode);
    }

    [Fact]
    public async Task CorsPreflightAndErrorResponses_AllowDeleteAndPatchAndRetainCorsHeaders()
    {
        var client = factory.CreateClient();
        var allowedOrigin = "http://localhost:3000";

        // 1. OPTIONS preflight for DELETE
        using var deletePreflight = new HttpRequestMessage(HttpMethod.Options, $"/api/documents/{Guid.NewGuid()}");
        deletePreflight.Headers.Add("Origin", allowedOrigin);
        deletePreflight.Headers.Add("Access-Control-Request-Method", "DELETE");
        deletePreflight.Headers.Add("Access-Control-Request-Headers", "x-demo-session-id");

        var delPreflightRes = await client.SendAsync(deletePreflight);
        Assert.Equal(HttpStatusCode.NoContent, delPreflightRes.StatusCode);
        Assert.Contains(allowedOrigin, delPreflightRes.Headers.GetValues("Access-Control-Allow-Origin"));

        // 2. OPTIONS preflight for PATCH
        using var patchPreflight = new HttpRequestMessage(HttpMethod.Options, $"/api/documents/{Guid.NewGuid()}/extraction");
        patchPreflight.Headers.Add("Origin", allowedOrigin);
        patchPreflight.Headers.Add("Access-Control-Request-Method", "PATCH");
        patchPreflight.Headers.Add("Access-Control-Request-Headers", "content-type,x-demo-session-id");

        var patchPreflightRes = await client.SendAsync(patchPreflight);
        Assert.Equal(HttpStatusCode.NoContent, patchPreflightRes.StatusCode);
        Assert.Contains(allowedOrigin, patchPreflightRes.Headers.GetValues("Access-Control-Allow-Origin"));

        // 3. Error responses (404 NotFound) must still carry Access-Control-Allow-Origin so browsers don't mask them as "Failed to fetch"
        using var missingDelete = new HttpRequestMessage(HttpMethod.Delete, $"/api/documents/{Guid.NewGuid()}");
        missingDelete.Headers.Add("Origin", allowedOrigin);

        var missingDeleteRes = await client.SendAsync(missingDelete);
        Assert.Equal(HttpStatusCode.NotFound, missingDeleteRes.StatusCode);
        Assert.True(missingDeleteRes.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private static async Task<DocumentDetailDto> WaitForTerminalStatusAsync(HttpClient client, Guid documentId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        DocumentDetailDto? latest = null;

        while (DateTime.UtcNow < deadline)
        {
            latest = await client.GetFromJsonAsync<DocumentDetailDto>($"/api/documents/{documentId}");
            if (latest is not null && latest.Status is not ("Uploaded" or "Queued" or "Processing"))
            {
                return latest;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Document {documentId} did not reach terminal status (last={latest?.Status}).");
    }
}
