using DocuFlow.Domain.Enums;

namespace DocuFlow.Domain.Entities;

public class ExtractionJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public ExtractionJobStatus Status { get; set; } = ExtractionJobStatus.Pending;
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; } = 3;
    public string? LockedByWorker { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LastError { get; set; }

    public void Claim(string workerId, DateTimeOffset now)
    {
        Status = ExtractionJobStatus.Processing;
        LockedByWorker = workerId;
        LockedAt = now;
        StartedAt ??= now;
        AttemptCount++;
    }

    public void Complete(DateTimeOffset now)
    {
        Status = ExtractionJobStatus.Completed;
        CompletedAt = now;
        LockedByWorker = null;
        LockedAt = null;
        LastError = null;
    }

    public bool RecordFailureOrScheduleRetry(string error, DateTimeOffset now, TimeSpan retryDelay, bool allowRetry = true)
    {
        LastError = error;
        LockedByWorker = null;
        LockedAt = null;

        if (allowRetry && AttemptCount < MaxAttempts)
        {
            Status = ExtractionJobStatus.Pending;
            NextAttemptAt = now.Add(retryDelay);
            return true; // Will retry
        }

        Status = ExtractionJobStatus.Failed;
        CompletedAt = now;
        return false; // Terminal failure
    }
}

public class ProcessingAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public Guid? ExtractionJobId { get; set; }
    public int AttemptNumber { get; set; }
    public string ProviderName { get; set; } = string.Empty;
    public string ModelName { get; set; } = string.Empty;
    public bool IsSuccess { get; set; }
    public bool IsRecordedDemo { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public long DurationMs { get; set; }
    public int? PromptTokens { get; set; }
    public int? CompletionTokens { get; set; }
    public int? TotalTokens { get; set; }
    public string? ErrorMessage { get; set; }
    public ValidationOutcome? ValidationOutcome { get; set; }
}

public class AuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Actor { get; set; } = "system";
    public string Summary { get; set; } = string.Empty;
    public string? ChangesJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
