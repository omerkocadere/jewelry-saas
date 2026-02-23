using KuyumSmart.Application.Common.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace KuyumSmart.Api.Common;

public sealed class GlobalExceptionHandler(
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
        var innerException = exception.InnerException?.ToString();

        logger.LogError(
            exception,
            "KuyumSmart unhandled exception. Type: {ExceptionType}, Path: {Path}, TraceIdentifier: {TraceId}, InnerException: {InnerException}",
            exception.GetType().Name,
            path,
            traceId,
            innerException
        );

        var showStackTrace = env.IsDevelopment();

        // Determine status code based on exception type
        var statusCode = exception switch
        {
            ForbiddenAccessException => StatusCodes.Status403Forbidden,
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status500InternalServerError,
        };

        // Never leak internal exception messages in production.
        // Use the full exception string only in Development; return a generic safe message otherwise.
        var detail = showStackTrace ? exception.ToString() : "An unexpected error occurred.";

        httpContext.Response.Headers["X-Trace-Id"] = traceId;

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
}
