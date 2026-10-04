using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Tests.TestSupport;
using MediatR;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A request that names a rate lock is pinned to it before its handler runs — or refused, and the
/// handler never runs at all.
/// </summary>
public class RateLockBehaviourTests
{
    private static readonly Guid Known = Guid.NewGuid();

    /// <summary>A request that can carry a lock, the way a price query does.</summary>
    private sealed record Priced(Guid? RateLockId) : IQuery<int>, IRateLocked;

    /// <summary>A request that has nothing to do with rates.</summary>
    private sealed record Plain : IQuery<int>;

    /// <summary>Knows one lock, and records every id it was asked to pin.</summary>
    private sealed class Pinning() : StubExchangeRateService(gramRate: null)
    {
        public List<Guid> Asked { get; } = [];

        public override bool TryPin(Guid lockId)
        {
            Asked.Add(lockId);
            return lockId == Known;
        }
    }

    /// <summary>The handler at the end of the pipeline: answers 7, and says whether it ran.</summary>
    private sealed class Handler
    {
        public bool Ran { get; private set; }

        public Task<Result<int>> Handle()
        {
            Ran = true;
            return Task.FromResult(Result.Success(7));
        }
    }

    private static Task<Result<int>> SendAsync<TRequest>(TRequest request, Pinning rates, Handler handler)
        where TRequest : notnull =>
        new RateLockBehaviour<TRequest, Result<int>>(rates).Handle(request, _ => handler.Handle(), CancellationToken.None);

    [Fact]
    public async Task ARequestThatCannotCarryALock_GoesStraightThrough()
    {
        var rates = new Pinning();
        var handler = new Handler();

        var result = await SendAsync(new Plain(), rates, handler);

        Assert.Equal(7, result.Value);
        Assert.Empty(rates.Asked);
    }

    /// <summary>The lock is optional on every read: without one the request is priced live, as it always was.</summary>
    [Fact]
    public async Task ARequestThatNamesNoLock_GoesStraightThrough()
    {
        var rates = new Pinning();
        var handler = new Handler();

        var result = await SendAsync(new Priced(RateLockId: null), rates, handler);

        Assert.Equal(7, result.Value);
        Assert.Empty(rates.Asked);
    }

    [Fact]
    public async Task ALockThatStands_IsPinned_AndTheHandlerRuns()
    {
        var rates = new Pinning();
        var handler = new Handler();

        var result = await SendAsync(new Priced(Known), rates, handler);

        Assert.Equal([Known], rates.Asked);
        Assert.True(handler.Ran);
        Assert.Equal(7, result.Value);
    }

    /// <summary>
    /// Refused rather than priced live: a basket whose lock has gone must not quietly pick up a second
    /// rate for one of its lines.
    /// </summary>
    [Fact]
    public async Task ALockThatIsUnknownOrExpired_IsRefused_AndTheHandlerNeverRuns()
    {
        var rates = new Pinning();
        var handler = new Handler();

        var result = await SendAsync(new Priced(Guid.NewGuid()), rates, handler);

        Assert.True(result.IsFailure);
        Assert.Equal(RateLockErrors.Expired, result.Error);
        Assert.Equal("RateLock.Expired", result.Error.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.False(handler.Ran);
    }

    /// <summary>
    /// A cached answer is keyed by the query, not by the rate copy it was priced on: a cacheable request
    /// that carried a lock would hand one basket another basket's prices.
    /// </summary>
    [Fact]
    public void NoRequestThatCarriesALock_IsCacheable()
    {
        var both = typeof(IRateLocked)
            .Assembly.GetTypes()
            .Where(type => !type.IsInterface)
            .Where(type => typeof(IRateLocked).IsAssignableFrom(type) && typeof(ICacheableQuery).IsAssignableFrom(type))
            .Select(type => type.Name);

        Assert.Empty(both);
    }
}
