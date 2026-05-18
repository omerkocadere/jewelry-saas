using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Common;

// Last-resort safety net for truly unhandled exceptions (HTTP 500).
// Domain outcomes (NotFound, Forbidden, Conflict, etc.) are handled via the Result pattern
// and never reach this handler.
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
        httpContext.Response.Headers["X-Trace-Id"] = traceId;

        // BadHttpRequestException already carries the correct status code (e.g. 400).
        var statusCode = exception is BadHttpRequestException bad
            ? bad.StatusCode
            : StatusCodes.Status500InternalServerError;

        // 4xx errors are client mistakes — don't pollute server error logs.
        if (statusCode >= StatusCodes.Status500InternalServerError)
            LogUnhandledException(LogCodes.UnhandledException, exception, exception.GetType().Name, path, traceId);

        var detail = env.IsDevelopment() ? exception.ToString() : null;

        return await problemDetailsService.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails = new ProblemDetails
                {
                    Status = statusCode,
                    Detail = detail,
                    Extensions = { ["traceId"] = traceId },
                },
            }
        );
    }

    [LoggerMessage(
        LogLevel.Error,
        "Unhandled exception [{LogCode}]. Type: {ExceptionType}, Path: {Path}, TraceId: {TraceId}"
    )]
    private partial void LogUnhandledException(
        string logCode,
        Exception exception,
        string exceptionType,
        string path,
        string traceId
    );
}
