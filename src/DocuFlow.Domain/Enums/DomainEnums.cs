namespace DocuFlow.Domain.Enums;

public enum DocumentType
{
    Unknown = 0,
    Invoice = 1,
    Receipt = 2,
    PurchaseOrder = 3,
    Contract = 4,
    Other = 99
}

public enum DocumentStatus
{
    Uploaded = 0,
    Queued = 1,
    Processing = 2,
    Completed = 3,
    NeedsReview = 4,
    Approved = 5,
    Failed = 6
}

public enum ValidationSeverity
{
    Info = 0,
    Warning = 1,
    Error = 2
}

public enum ValidationOutcome
{
    Valid = 0,
    Warning = 1,
    Error = 2,
    NeedsHumanReview = 3
}

public enum ExtractionJobStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3,
    Cancelled = 4
}
