using DocuFlow.Application.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace DocuFlow.Api.Middleware;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, errorCode, title) = exception switch
        {
            ValidationAppException => (StatusCodes.Status400BadRequest, "validation_error", "Validation Failed"),
            UnsupportedDocumentException => (StatusCodes.Status415UnsupportedMediaType, "unsupported_document", "Unsupported Document Format"),
            NotFoundException => (StatusCodes.Status404NotFound, "not_found", "Resource Not Found"),
            ConflictAppException => (StatusCodes.Status409Conflict, "conflict", "Operation Conflict"),
            ForbiddenOperationException => (StatusCodes.Status403Forbidden, "forbidden", "Operation Forbidden"),
            AppException appEx => (appEx.StatusCode, appEx.ErrorCode, "Application Error"),
            _ => (StatusCodes.Status500InternalServerError, "internal_error", "An unexpected server error occurred.")
        };

        if (statusCode >= 500)
        {
            logger.LogError(exception, "Unhandled exception on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            logger.LogInformation("Handled client error ({StatusCode} {ErrorCode}) on {Method} {Path}: {Message}",
                statusCode, errorCode, httpContext.Request.Method, httpContext.Request.Path, exception.Message);
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = statusCode >= 500
                ? "An unexpected internal error occurred while processing the request."
                : exception.Message,
            Instance = httpContext.Request.Path
        };

        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        if (exception is ValidationAppException validationEx && validationEx.Errors.Count > 0)
        {
            problem.Extensions["errors"] = validationEx.Errors;
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}
