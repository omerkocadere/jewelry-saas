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

        LogProcessingRequest(logger, requestName, userId);

        var result = await next(cancellationToken);

        if (result.IsSuccess)
        {
            LogCompletedRequest(logger, requestName);
        }
        else if (result.Error.Fields is not null)
        {
            LogCompletedRequestWithValidationError(logger, requestName, result.Error.Fields.Count);
        }
        else
        {
            LogCompletedRequestWithError(logger, requestName, result.Error.Code, result.Error.DeveloperMessage);
        }

        return result;
    }

    [LoggerMessage(LogLevel.Information, "Processing request: {RequestName} (UserId: {UserId})")]
    private static partial void LogProcessingRequest(ILogger logger, string requestName, int? userId);

    [LoggerMessage(LogLevel.Information, "Completed request {RequestName}")]
    private static partial void LogCompletedRequest(ILogger logger, string requestName);

    [LoggerMessage(LogLevel.Warning, "Completed request {RequestName} with {FieldCount} validation error(s)")]
    private static partial void LogCompletedRequestWithValidationError(
        ILogger logger,
        string requestName,
        int fieldCount
    );

    [LoggerMessage(LogLevel.Error, "Completed request {RequestName} with error {ErrorCode}: {ErrorDescription}")]
    private static partial void LogCompletedRequestWithError(
        ILogger logger,
        string requestName,
        string errorCode,
        string errorDescription
    );
}
