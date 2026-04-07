namespace KuyumSmart.Application.Common.Behaviours;

public sealed partial class PerformanceBehaviour<TRequest, TResponse>(
    ILogger<TRequest> logger,
    TimeProvider timeProvider,
    ICurrentUser user
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private const int LongRunningThresholdMs = 500;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        var startTime = timeProvider.GetTimestamp();

        var response = await next(cancellationToken);

        var elapsed = timeProvider.GetElapsedTime(startTime);
        var elapsedMilliseconds = elapsed.TotalMilliseconds;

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
