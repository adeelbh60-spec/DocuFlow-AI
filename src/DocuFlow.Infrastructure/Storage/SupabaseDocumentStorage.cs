using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocuFlow.Infrastructure.Storage;

public sealed class SupabaseStorageOptions
{
    public const string SectionName = "Supabase";

    public string? Url { get; set; }
    public string? ServiceRoleKey { get; set; }
    public string Bucket { get; set; } = "docuflow-documents";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Url) &&
        !string.IsNullOrWhiteSpace(ServiceRoleKey) &&
        !ServiceRoleKey.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);
}

public sealed class SupabaseDocumentStorage(
    HttpClient httpClient,
    IOptions<SupabaseStorageOptions> options,
    ILogger<SupabaseDocumentStorage> logger) : IDocumentStorage
{
    private volatile bool _bucketEnsured;
    private readonly SemaphoreSlim _bucketLock = new(1, 1);

    public async Task<string> SaveAsync(string safeFileName, Stream content, CancellationToken cancellationToken = default)
    {
        var cleanName = Path.GetFileName(safeFileName);
        if (string.IsNullOrWhiteSpace(cleanName) || cleanName != safeFileName)
        {
            throw new ValidationAppException("Invalid storage file name.");
        }

        var dateFolder = DateTime.UtcNow.ToString("yyyyMM");
        var relativeKey = $"{dateFolder}/{cleanName}";
        await SaveAtPathAsync(relativeKey, content, cancellationToken);
        return relativeKey;
    }

    public async Task SaveAtPathAsync(string storagePath, Stream content, CancellationToken cancellationToken = default)
    {
        var normalizedKey = NormalizeObjectKey(storagePath);
        await EnsureBucketExistsAsync(cancellationToken);

        var bucket = options.Value.Bucket;
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, cancellationToken);
        var bytes = ms.ToArray();

        using var req = CreateAuthorizedRequest(HttpMethod.Post, $"storage/v1/object/{bucket}/{normalizedKey}");
        req.Headers.Add("x-upsert", "true");
        req.Content = new ByteArrayContent(bytes);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue(GuessMimeType(normalizedKey));

        using var res = await httpClient.SendAsync(req, cancellationToken);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(cancellationToken);
            logger.LogError("Supabase Storage upload failed ({StatusCode}): {Body}", (int)res.StatusCode, body);
            throw new InvalidOperationException($"Failed to store document in Supabase Storage (HTTP {(int)res.StatusCode}).");
        }
    }

    public async Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var normalizedKey = NormalizeObjectKey(storagePath);
        var bucket = options.Value.Bucket;

        using var req = CreateAuthorizedRequest(HttpMethod.Get, $"storage/v1/object/{bucket}/{normalizedKey}");
        using var res = await httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (res.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            throw new NotFoundException("StoredDocument", storagePath);
        }

        res.EnsureSuccessStatusCode();
        var ms = new MemoryStream();
        await res.Content.CopyToAsync(ms, cancellationToken);
        ms.Position = 0;
        return ms;
    }

    public async Task<bool> ExistsAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var normalizedKey = NormalizeObjectKey(storagePath);
        var bucket = options.Value.Bucket;

        using var req = CreateAuthorizedRequest(HttpMethod.Head, $"storage/v1/object/{bucket}/{normalizedKey}");
        using var res = await httpClient.SendAsync(req, cancellationToken);
        if (res.IsSuccessStatusCode)
        {
            return true;
        }

        if (res.StatusCode == HttpStatusCode.MethodNotAllowed)
        {
            using var getReq = CreateAuthorizedRequest(HttpMethod.Get, $"storage/v1/object/{bucket}/{normalizedKey}");
            getReq.Headers.Range = new RangeHeaderValue(0, 0);
            using var getRes = await httpClient.SendAsync(getReq, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return getRes.IsSuccessStatusCode;
        }

        return false;
    }

    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var normalizedKey = NormalizeObjectKey(storagePath);
        var bucket = options.Value.Bucket;

        using var req = CreateAuthorizedRequest(HttpMethod.Delete, $"storage/v1/object/{bucket}");
        var payload = JsonSerializer.Serialize(new { prefixes = new[] { normalizedKey } });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var res = await httpClient.SendAsync(req, cancellationToken);
        if (!res.IsSuccessStatusCode && res.StatusCode != HttpStatusCode.NotFound)
        {
            logger.LogWarning("Supabase Storage delete returned HTTP {StatusCode} for {Key}", (int)res.StatusCode, normalizedKey);
        }
    }

    private async Task EnsureBucketExistsAsync(CancellationToken cancellationToken)
    {
        if (_bucketEnsured) return;

        await _bucketLock.WaitAsync(cancellationToken);
        try
        {
            if (_bucketEnsured) return;

            var bucket = options.Value.Bucket;
            using var getReq = CreateAuthorizedRequest(HttpMethod.Get, $"storage/v1/bucket/{bucket}");
            using var getRes = await httpClient.SendAsync(getReq, cancellationToken);

            if (!getRes.IsSuccessStatusCode)
            {
                using var createReq = CreateAuthorizedRequest(HttpMethod.Post, "storage/v1/bucket");
                var body = JsonSerializer.Serialize(new
                {
                    id = bucket,
                    name = bucket,
                    @public = false,
                    file_size_limit = 10485760
                });
                createReq.Content = new StringContent(body, Encoding.UTF8, "application/json");
                using var createRes = await httpClient.SendAsync(createReq, cancellationToken);
                if (!createRes.IsSuccessStatusCode && createRes.StatusCode != HttpStatusCode.Conflict)
                {
                    var err = await createRes.Content.ReadAsStringAsync(cancellationToken);
                    logger.LogWarning("Supabase bucket creation notice ({StatusCode}): {Error}", (int)createRes.StatusCode, err);
                }
            }

            _bucketEnsured = true;
        }
        finally
        {
            _bucketLock.Release();
        }
    }

    private HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string relativeUrl)
    {
        var key = options.Value.ServiceRoleKey?.Trim()
            ?? throw new InvalidOperationException("Supabase ServiceRoleKey is not configured.");
        var req = new HttpRequestMessage(method, relativeUrl);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        req.Headers.Add("apikey", key);
        return req;
    }

    private static string NormalizeObjectKey(string storagePath)
    {
        if (string.IsNullOrWhiteSpace(storagePath) || storagePath.Contains("..", StringComparison.Ordinal))
        {
            throw new ValidationAppException("Invalid storage object key.");
        }

        return storagePath.Replace('\\', '/').TrimStart('/');
    }

    private static string GuessMimeType(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };
    }
}
