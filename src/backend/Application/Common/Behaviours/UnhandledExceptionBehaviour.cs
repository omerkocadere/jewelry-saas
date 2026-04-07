namespace KuyumSmart.Application.Common.Behaviours;

public sealed partial class UnhandledExceptionBehaviour<TRequest, TResponse>(ILogger<TRequest> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await next(cancellationToken);
        }
        catch (Exception ex) when (LogException(ex, request))
        {
            throw;
        }
    }

    private bool LogException(Exception ex, TRequest request)
    {
        LogUnhandledException(logger, ex, typeof(TRequest).Name, request);
        return false; // Never handle, always rethrow
    }

    [LoggerMessage(LogLevel.Error, "Request: Unhandled Exception for Request {Name} {@Request}")]
    private static partial void LogUnhandledException(ILogger logger, Exception ex, string name, TRequest request);
}
