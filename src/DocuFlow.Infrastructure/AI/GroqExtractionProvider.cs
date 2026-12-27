using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DocuFlow.Infrastructure.AI;

public sealed class GroqExtractionProvider(
    HttpClient httpClient,
    IOptions<GroqOptions> groqOptions,
    ILogger<GroqExtractionProvider> logger) : IDocumentExtractionProvider
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public string ProviderName => "Groq";
    public string ConfiguredModel => groqOptions.Value.Model;
    public bool IsLiveConfigured => !string.IsNullOrWhiteSpace(groqOptions.Value.ResolveApiKey());

    public async Task<ExtractionProviderResult> ExtractAsync(
        ExtractionProviderRequest request,
        CancellationToken cancellationToken = default)
    {
        var options = groqOptions.Value;
        var apiKey = options.ResolveApiKey()
            ?? throw new InvalidOperationException("Groq API key is not configured.");

        int maxAttempts = Math.Max(1, options.MaxInvalidJsonRetries + 1);
        Exception? lastParseError = null;
        int accumulatedPromptTokens = 0;
        int accumulatedCompletionTokens = 0;
        int accumulatedTotalTokens = 0;
        var sw = Stopwatch.StartNew();

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var payload = BuildChatCompletionPayload(options.Model, request.Content, attempt > 1);
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            using var response = await httpClient.SendAsync(httpRequest, cancellationToken);
            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAfterSec = response.Headers.RetryAfter?.Delta?.TotalSeconds ?? 5;
                logger.LogWarning(
                    "Groq API rate limit (429) hit for DocumentId={DocumentId}. RetryAfterSeconds={RetryAfter}",
                    request.Document.Id,
                    retryAfterSec);
                throw new HttpRequestException($"Groq rate limit reached (HTTP 429). Retry after {retryAfterSec:0}s.", null, HttpStatusCode.TooManyRequests);
            }

            if ((int)response.StatusCode >= 500)
            {
                throw new HttpRequestException($"Groq upstream transient error (HTTP {(int)response.StatusCode}).", null, response.StatusCode);
            }

            if (!response.IsSuccessStatusCode)
            {
                // Never log full payloads or secrets; extract concise API error message
                var errorDetail = TryExtractApiErrorMessage(responseText) ?? $"HTTP {(int)response.StatusCode}";
                throw new InvalidOperationException($"Groq API rejected extraction request: {errorDetail}");
            }

            var completion = JsonSerializer.Deserialize<GroqChatCompletionResponse>(responseText, SerializerOptions);
            var actualModel = completion?.Model ?? options.Model;
            var rawContent = completion?.Choices?.FirstOrDefault()?.Message?.Content;

            if (completion?.Usage is not null)
            {
                accumulatedPromptTokens += completion.Usage.PromptTokens;
                accumulatedCompletionTokens += completion.Usage.CompletionTokens;
                accumulatedTotalTokens += completion.Usage.TotalTokens;
            }

            if (string.IsNullOrWhiteSpace(rawContent))
            {
                lastParseError = new InvalidOperationException("Groq returned an empty message content.");
                continue;
            }

            var cleanedJson = StripMarkdownCodeFences(rawContent);
            if (TryParseExtractedSchema(cleanedJson, out var parsedSchema, out var parseError))
            {
                sw.Stop();
                return new ExtractionProviderResult(
                    ExtractedData: parsedSchema!,
                    RawJson: cleanedJson,
                    ProviderName: ProviderName,
                    ModelName: actualModel,
                    IsRecordedDemo: false,
                    PromptTokens: accumulatedPromptTokens > 0 ? accumulatedPromptTokens : null,
                    CompletionTokens: accumulatedCompletionTokens > 0 ? accumulatedCompletionTokens : null,
                    TotalTokens: accumulatedTotalTokens > 0 ? accumulatedTotalTokens : null,
                    DurationMs: sw.ElapsedMilliseconds);
            }

            lastParseError = parseError;
            logger.LogWarning(
                "Groq returned malformed JSON on attempt {Attempt}/{MaxAttempts} for DocumentId={DocumentId}.",
                attempt,
                maxAttempts,
                request.Document.Id);
        }

        throw new InvalidOperationException(
            $"AI provider failed to return valid structured invoice JSON after {maxAttempts} attempt(s): {lastParseError?.Message}");
    }

    public static bool TryParseExtractedSchema(
        string json,
        out ExtractedInvoiceSchema? schema,
        out Exception? error)
    {
        try
        {
            // Verify JSON root is an object before deserializing
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                schema = null;
                error = new JsonException("Root JSON element must be an object.");
                return false;
            }

            schema = JsonSerializer.Deserialize<ExtractedInvoiceSchema>(json, SerializerOptions);
            if (schema is null)
            {
                error = new JsonException("Deserialized invoice schema was null.");
                return false;
            }

            error = null;
            return true;
        }
        catch (Exception ex)
        {
            schema = null;
            error = ex;
            return false;
        }
    }

    public static string StripMarkdownCodeFences(string raw)
    {
        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var firstNewLine = trimmed.IndexOf('\n');
        if (firstNewLine > 0)
        {
            trimmed = trimmed[(firstNewLine + 1)..];
        }

        if (trimmed.EndsWith("```", StringComparison.Ordinal))
        {
            trimmed = trimmed[..^3];
        }

        return trimmed.Trim();
    }

    private static object BuildChatCompletionPayload(string model, PreparedDocumentContent content, bool isRepairRetry)
    {
        var userText = InvoiceExtractionPrompts.BuildUserPrompt(content);
        if (isRepairRetry)
        {
            userText += "\nIMPORTANT: Your previous response was invalid JSON. Output ONLY a single strictly valid JSON object with no extra commentary.";
        }

        // Attach vision images whenever rendered images are available (up to 3 per Groq vision constraint)
        var userContentParts = new List<object>
        {
            new { type = "text", text = userText }
        };

        // If scanned PDF or image upload, send all rendered images; if digital PDF with rich text, send page 1 visual context if available
        var imagesToAttach = content.HasSufficientDigitalText
            ? content.VisionImages.Take(1)
            : content.VisionImages.Take(3);

        foreach (var img in imagesToAttach)
        {
            var base64 = Convert.ToBase64String(img.ImageBytes);
            userContentParts.Add(new
            {
                type = "image_url",
                image_url = new
                {
                    url = $"data:{img.MimeType};base64,{base64}"
                }
            });
        }

        return new
        {
            model,
            temperature = 0,
            max_completion_tokens = 800,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = InvoiceExtractionPrompts.SystemPrompt },
                new { role = "user", content = userContentParts }
            }
        };
    }

    private static string? TryExtractApiErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err)
                && err.TryGetProperty("message", out var msg))
            {
                return msg.GetString();
            }
        }
        catch
        {
            // Ignore parse error on non-JSON error responses
        }

        return null;
    }

    private sealed class GroqChatCompletionResponse
    {
        [JsonPropertyName("model")]
        public string? Model { get; set; }

        [JsonPropertyName("choices")]
        public List<GroqChoice>? Choices { get; set; }

        [JsonPropertyName("usage")]
        public GroqUsage? Usage { get; set; }
    }

    private sealed class GroqChoice
    {
        [JsonPropertyName("message")]
        public GroqMessage? Message { get; set; }
    }

    private sealed class GroqMessage
    {
        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }

    private sealed class GroqUsage
    {
        [JsonPropertyName("prompt_tokens")]
        public int PromptTokens { get; set; }

        [JsonPropertyName("completion_tokens")]
        public int CompletionTokens { get; set; }

        [JsonPropertyName("total_tokens")]
        public int TotalTokens { get; set; }
    }
}
