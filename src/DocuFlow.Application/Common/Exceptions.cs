namespace DocuFlow.Application.Common;

public class AppException(string message, int statusCode = 400, string errorCode = "bad_request")
    : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string ErrorCode { get; } = errorCode;
}

public sealed class NotFoundException(string resource, object key)
    : AppException($"{resource} '{key}' was not found.", 404, "not_found");

public sealed class UnsupportedDocumentException(string message)
    : AppException(message, 415, "unsupported_document");

public sealed class ValidationAppException(string message, IDictionary<string, string[]>? errors = null)
    : AppException(message, 400, "validation_error")
{
    public IDictionary<string, string[]> Errors { get; } = errors ?? new Dictionary<string, string[]>();
}

public sealed class ConflictAppException(string message)
    : AppException(message, 409, "conflict");

public sealed class ForbiddenOperationException(string message)
    : AppException(message, 403, "forbidden");

public sealed class ProviderRateLimitException(string message, TimeSpan retryAfter)
    : HttpRequestException(message, null, System.Net.HttpStatusCode.TooManyRequests)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
