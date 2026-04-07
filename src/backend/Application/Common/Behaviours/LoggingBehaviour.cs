namespace KuyumSmart.Application.Common.Behaviours;

public sealed partial class LoggingBehaviour<TRequest, TResponse>(ILogger<TRequest> logger, ICurrentUser user)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IOperationResult
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        var requestName = typeof(TRequest).Name;
        var userId = user.UserId;
        var tenantId = user.TenantId;

        LogProcessingRequest(logger, requestName, userId, tenantId);

        var result = await next(cancellationToken);

        switch (result)
        {
            case { IsSuccess: true }:
                LogCompletedRequest(logger, requestName);
                break;
            case { Error.ValidationErrors: not null }:
                LogCompletedRequestWithValidationError(logger, requestName, result.Error.ValidationErrors.Count);
                break;
            case { Error.Type: ErrorType.Failure or ErrorType.ServiceUnavailable }:
                LogCompletedRequestWithSystemError(
                    logger,
                    requestName,
                    result.Error.Code,
                    result.Error.DeveloperMessage
                );
                break;
            case { Error.Type: ErrorType.Forbidden }:
                LogCompletedRequestForbidden(logger, requestName, result.Error.Code, result.Error.DeveloperMessage);
                break;
            default:
                // Problem, NotFound, Conflict, Unauthorized — expected domain outcomes
                LogCompletedRequestWithInformation(
                    logger,
                    requestName,
                    result.Error.Code,
                    result.Error.DeveloperMessage
                );
                break;
        }

        return result;
    }

    [LoggerMessage(LogLevel.Debug, "Processing request: {RequestName} (UserId: {UserId}, TenantId: {TenantId})")]
    private static partial void LogProcessingRequest(ILogger logger, string requestName, int? userId, int? tenantId);

    [LoggerMessage(LogLevel.Debug, "Completed request {RequestName}")]
    private static partial void LogCompletedRequest(ILogger logger, string requestName);

    [LoggerMessage(LogLevel.Information, "Completed request {RequestName} with {FieldCount} invalid field(s)")]
    private static partial void LogCompletedRequestWithValidationError(
        ILogger logger,
        string requestName,
        int fieldCount
    );

    [LoggerMessage(LogLevel.Information, "Completed request {RequestName}: {ErrorCode} — {ErrorDescription}")]
    private static partial void LogCompletedRequestWithInformation(
        ILogger logger,
        string requestName,
        string errorCode,
        string errorDescription
    );

    [LoggerMessage(LogLevel.Warning, "Completed request {RequestName} — forbidden: {ErrorCode}: {ErrorDescription}")]
    private static partial void LogCompletedRequestForbidden(
        ILogger logger,
        string requestName,
        string errorCode,
        string errorDescription
    );

    [LoggerMessage(LogLevel.Error, "Completed request {RequestName} with system error {ErrorCode}: {ErrorDescription}")]
    private static partial void LogCompletedRequestWithSystemError(
        ILogger logger,
        string requestName,
        string errorCode,
        string errorDescription
    );
}
