using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Common;

/// <summary>
/// Last-resort safety net for truly unhandled exceptions (HTTP 500).
/// Domain outcomes (NotFound, Forbidden, Conflict, etc.) are handled via the Result pattern
/// and never reach this handler.
/// </summary>
public sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger,
    IWebHostEnvironment env
) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        var path = httpContext.Request.Path;
        var traceId = httpContext.TraceIdentifier;

        LogUnhandledException(exception, exception.GetType().Name, path, traceId);

        // Never leak internal exception messages in production.
        var detail = env.IsDevelopment() ? exception.ToString() : "An unexpected error occurred.";

        httpContext.Response.Headers["X-Trace-Id"] = traceId;

        return await problemDetailsService.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Detail = detail,
                    Extensions = { ["traceId"] = traceId },
                },
            }
        );
    }

    [LoggerMessage(LogLevel.Error, "Unhandled exception. Type: {ExceptionType}, Path: {Path}, TraceId: {TraceId}")]
    private partial void LogUnhandledException(Exception exception, string exceptionType, string path, string traceId);
}
