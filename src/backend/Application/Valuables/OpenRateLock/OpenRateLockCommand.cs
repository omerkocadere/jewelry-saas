namespace KuyumSmart.Application.Valuables.OpenRateLock;

/// <summary>A rate lock as the counter holds it.</summary>
/// <param name="Id">What the counter sends back with every price the basket asks for, and with the fiş.</param>
/// <param name="ExpiresAt">When the lock stops answering, on the server's clock.</param>
/// <param name="LifetimeSeconds">
/// How long the lock has left as this answer leaves, in whole seconds, rounded down. <b>What the counter
/// counts down from, on its own clock</b> — a phone's clock can be minutes out, and comparing it with
/// <paramref name="ExpiresAt"/> would expire a fresh lock at once or keep a dead one alive.
/// </param>
public sealed record RateLockDto(Guid Id, DateTimeOffset ExpiresAt, int LifetimeSeconds);

/// <summary>
/// Locks the rates a basket is about to be priced on.
/// </summary>
/// <remarks>
/// <para><b>Asked once per basket, by its first price.</b> Every price after it and the fiş itself carry
/// the id, so the label a customer was told, the floor it is held to and the rate the document is sealed
/// at are one reading — see <c>IExchangeRateService.OpenLockAsync</c>.</para>
///
/// <para><b>It carries no lock itself, deliberately.</b> A lock is opened on the live copy. A request
/// pinned to an old lock that opened a new one would renew a rate past its lifetime, and the service
/// refuses that.</para>
///
/// <para>Tenant-scoped for who may ask, not for what is held: the rates are the same for every tenant and
/// the lock stores nothing of this one's.</para>
/// </remarks>
public sealed record OpenRateLockCommand : ICommand<RateLockDto>, ITenantScoped;

internal sealed class OpenRateLockCommandHandler(IExchangeRateService exchangeRates, TimeProvider timeProvider)
    : ICommandHandler<OpenRateLockCommand, RateLockDto>
{
    public async Task<Result<RateLockDto>> Handle(OpenRateLockCommand request, CancellationToken cancellationToken)
    {
        var opened = await exchangeRates.OpenLockAsync(cancellationToken);

        // Rounded down: the counter is never promised a second the lock does not have.
        var left = opened.ExpiresAt - timeProvider.GetUtcNow();

        return Result.Success(new RateLockDto(opened.Id, opened.ExpiresAt, (int)left.TotalSeconds));
    }
}
