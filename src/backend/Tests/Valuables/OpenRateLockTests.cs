using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Valuables.OpenRateLock;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

/// <summary>Opening a lock answers with its id, its end, and how many seconds the counter may count on.</summary>
public class OpenRateLockTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 3, 10, 8, 0, TimeSpan.Zero);

    /// <summary>A rate service whose only answer is the lock it opens.</summary>
    private sealed class Locking(RateLock opened) : StubExchangeRateService(gramRate: null)
    {
        public override Task<RateLock> OpenLockAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(opened);
    }

    private static async Task<RateLockDto> OpenAsync(RateLock opened, DateTimeOffset answeredAt)
    {
        var handler = new OpenRateLockCommandHandler(new Locking(opened), new FixedTimeProvider(answeredAt));

        return (await handler.Handle(new OpenRateLockCommand(), CancellationToken.None)).Value;
    }

    [Fact]
    public async Task TheAnswerIsTheLock_AndTheSecondsItHasLeft()
    {
        var opened = new RateLock(Guid.NewGuid(), Now.AddMinutes(10));

        Assert.Equal(new RateLockDto(opened.Id, opened.ExpiresAt, LifetimeSeconds: 600), await OpenAsync(opened, Now));
    }

    /// <summary>
    /// The answer leaves a moment after the lock was opened. The counter counts the seconds on its own
    /// clock, so it is never told of a second the lock does not have.
    /// </summary>
    [Fact]
    public async Task APartOfASecond_IsNotPromised()
    {
        var opened = new RateLock(Guid.NewGuid(), Now.AddMinutes(10));

        Assert.Equal(599, (await OpenAsync(opened, Now.AddMilliseconds(250))).LifetimeSeconds);
    }
}
