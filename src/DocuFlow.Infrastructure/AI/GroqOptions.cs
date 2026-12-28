namespace DocuFlow.Infrastructure.AI;

public sealed class GroqOptions
{
    public const string SectionName = "Groq";

    public string? ApiKey { get; set; }
    public string Model { get; set; } = "qwen/qwen3.8-27b";
    public string BaseUrl { get; set; } = "https://api.groq.com/openai/v1/";
    public int TimeoutSeconds { get; set; } = 45;
    public int MaxInvalidJsonRetries { get; set; } = 1;
    public int MinRequestIntervalMilliseconds { get; set; } = 0; // Set to e.g. 6500ms in production to stay below 10 RPM

    public string? ResolveApiKey()
    {
        if (!string.IsNullOrWhiteSpace(ApiKey) && !ApiKey.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase))
        {
            return ApiKey.Trim();
        }

        var envKey = Environment.GetEnvironmentVariable("GROQ_API_KEY");
        if (!string.IsNullOrWhiteSpace(envKey) && !envKey.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase))
        {
            return envKey.Trim();
        }

        return null;
    }
}
