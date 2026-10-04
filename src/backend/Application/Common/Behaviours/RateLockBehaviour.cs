using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// Pins a request that names a rate lock to the rate copy that lock holds, before its handler runs.
/// </summary>
/// <remarks>
/// <para><b>Here rather than in each handler</b>, because six requests carry a lock and every one of
/// them reads its rates through the one scoped <see cref="IExchangeRateService"/>. Pinned once, ahead of
/// the handler, the lock reaches the label price, the standard values, a piece's cost rates and the
/// fixed-cost conversions alike — and a handler has nothing to remember.</para>
///
/// <para><b>After validation, before anything reads a rate.</b> A malformed request is refused without
/// touching a lock, and the pin has to land before the first read of the copy or it throws
/// (<see cref="IExchangeRateService.TryPin"/>). No validator of a locked request reads the copy: the one
/// that touches rates asks for the last-known figure, which is read live and is not part of it.</para>
///
/// <para><b>A lock that does not stand refuses the request</b> — it is never priced live instead. A
/// basket whose lock has gone must not pick up a second rate for one of its lines.</para>
/// </remarks>
public sealed class RateLockBehaviour<TRequest, TResponse>(IExchangeRateService exchangeRates)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IOperationResult
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        if (request is IRateLocked { RateLockId: { } lockId } && !exchangeRates.TryPin(lockId))
            return (TResponse)TResponse.CreateFailure(RateLockErrors.Expired);

        return await next(cancellationToken);
    }
}
