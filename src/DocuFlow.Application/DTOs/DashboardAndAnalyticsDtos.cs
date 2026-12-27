namespace DocuFlow.Application.DTOs;

public sealed record ProcessingAttemptDto(
    Guid Id,
    Guid DocumentId,
    string DocumentName,
    int AttemptNumber,
    string ProviderName,
    string ModelName,
    bool IsSuccess,
    bool IsRecordedDemo,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    long DurationMs,
    int? PromptTokens,
    int? CompletionTokens,
    int? TotalTokens,
    string? ErrorMessage,
    string? ValidationOutcome);

public sealed record DashboardSummaryDto(
    int TotalDocuments,
    int SuccessfullyProcessedDocuments,
    int PendingDocuments,
    int FailedDocuments,
    int DocumentsRequiringReview,
    int ApprovedDocuments,
    double AverageProcessingDurationMs,
    long TotalTokensConsumed,
    int DemoDocumentsCount,
    int LiveExtractedDocumentsCount,
    SystemStatusBannerDto SystemStatus,
    IReadOnlyList<DailyActivityPointDto> RecentActivity,
    IReadOnlyList<DocumentListItemDto> RecentDocuments);

public sealed record SystemStatusBannerDto(
    bool DemoModeEnabled,
    bool LiveAiConfigured,
    string ConfiguredProvider,
    string ConfiguredModel,
    int DailyLiveQuota,
    int DailyLiveUsed,
    int MaxUploadSizeMb,
    int MaxPdfPages);

public sealed record DailyActivityPointDto(
    string Date,
    int Uploaded,
    int Completed,
    int NeedsReview,
    int Failed);

public sealed record AiAnalyticsDto(
    int TotalExtractionAttempts,
    int SuccessfulAttempts,
    int FailedAttempts,
    double ProcessingSuccessRatePercent,
    double ValidationCleanRatePercent,
    double AverageLatencyMs,
    long TotalPromptTokens,
    long TotalCompletionTokens,
    long TotalTokens,
    IReadOnlyList<ModelPerformanceDto> ModelBreakdown,
    IReadOnlyList<ValidationFailureStatDto> TopValidationFindings,
    BenchmarkSummaryDto? BenchmarkReport);

public sealed record ModelPerformanceDto(
    string ProviderName,
    string ModelName,
    bool IsRecordedDemo,
    int AttemptCount,
    int SuccessCount,
    double AverageDurationMs,
    long TotalTokens);

public sealed record ValidationFailureStatDto(
    string RuleCode,
    string Severity,
    int Count);

public sealed record BenchmarkSummaryDto(
    string GeneratedAt,
    string DatasetName,
    int InvoiceCount,
    IReadOnlyList<BenchmarkModelResultDto> Models);

public sealed record BenchmarkModelResultDto(
    string Provider,
    string Model,
    bool IsLiveInference,
    int EvaluatedDocuments,
    double OverallFieldAccuracyPercent,
    double ExactMatchAccuracyPercent,
    double NumericToleranceAccuracyPercent,
    double AverageLatencyMs,
    int TotalTokens,
    IReadOnlyDictionary<string, double> FieldAccuracies);
