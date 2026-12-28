namespace DocuFlow.Application.Configuration;

public sealed class DocumentProcessingOptions
{
    public const string SectionName = "DocumentProcessing";

    public long MaxUploadSizeBytes { get; set; } = 10 * 1024 * 1024; // 10 MB
    public int MaxPdfPages { get; set; } = 5;
    public int MinCharsPerDigitalPdfPage { get; set; } = 40;
    public int MaxRenderedPageDimensionPx { get; set; } = 1600;
    public int MaxVisionImagesPerRequest { get; set; } = 3;
    public int TempDocumentRetentionHours { get; set; } = 24;
    public string StorageRootPath { get; set; } = "uploads";
}

public sealed class DemoModeOptions
{
    public const string SectionName = "DemoMode";

    public bool Enabled { get; set; } = true;
    public bool SeedSampleDocuments { get; set; } = true;
    public bool AllowLiveInferenceWhenConfigured { get; set; } = true;
    public int DailyLiveInferenceQuota { get; set; } = 25; // Safe cap under Groq's 100 RPD free limit
    public long DailyLiveTokenQuota { get; set; } = 140_000; // Safe cap under Groq's 200K TPD free limit
    public bool FallbackToRecordedOnQuotaOrUnconfigured { get; set; } = true;
    public bool ProtectSeededDocumentsFromDeletion { get; set; } = true;
}

public sealed class BackgroundWorkerOptions
{
    public const string SectionName = "BackgroundWorker";

    public bool Enabled { get; set; } = true;
    public int MaxConcurrency { get; set; } = 1; // Serialized by default to respect Groq 8K TPM / 10 RPM free limits
    public int PollIntervalMilliseconds { get; set; } = 1500;
    public int MaxRetryAttempts { get; set; } = 4;
    public int BaseRetryDelaySeconds { get; set; } = 12;
    public int StaleJobTimeoutMinutes { get; set; } = 5;
    public int CleanupIntervalMinutes { get; set; } = 30;
}
