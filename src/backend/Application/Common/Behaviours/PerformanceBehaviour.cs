namespace KuyumSmart.Application.Common.Behaviours;

public sealed partial class PerformanceBehaviour<TRequest, TResponse>(
    ILogger<PerformanceBehaviour<TRequest, TResponse>> logger,
    TimeProvider timeProvider,
    ICurrentUser user
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    // Requests slower than this threshold are logged as a "long running request" warning.
    private const int LongRunningThresholdMs = 500;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        // Measure via TimeProvider rather than DateTime.Now for testability and a monotonic clock.
        var startTime = timeProvider.GetTimestamp();

        var response = await next(cancellationToken);

        var elapsed = timeProvider.GetElapsedTime(startTime);
        var elapsedMilliseconds = elapsed.TotalMilliseconds;

        // Only log requests that exceed the threshold — avoid noise for normal requests.
        if (elapsedMilliseconds > LongRunningThresholdMs)
        {
            LogLongRunningRequest(logger, typeof(TRequest).Name, elapsedMilliseconds, user.UserId, user.TenantId);
        }

        return response;
    }

    [LoggerMessage(
        LogLevel.Warning,
        "Long Running Request: {Name} ({ElapsedMilliseconds} ms) UserId: {UserId} TenantId: {TenantId}"
    )]
    private static partial void LogLongRunningRequest(
        ILogger logger,
        string name,
        double elapsedMilliseconds,
        int? userId,
        int? tenantId
    );
}
