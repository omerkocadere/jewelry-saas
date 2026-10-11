using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>The rate copies baskets are priced on: held by id, for a while, and then forgotten.</summary>
public class RateLocksTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 3, 10, 8, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly ManualTimeProvider _clock = new(Start);
    private readonly RateLocks _locks;

    public RateLocksTests() => _locks = new RateLocks(_clock);

    /// <summary>A copy of the rate table. What is in it does not matter here — only which copy it is.</summary>
    private static RateSnapshot Copy(long stamp = 1) => new(stamp, []);

    [Fact]
    public void Open_GivesAnId_AndHoldsTheCopyForTheLifetimeAsked()
    {
        var copy = Copy();

        var opened = _locks.Open(copy, Lifetime);

        Assert.NotEqual(Guid.Empty, opened.Id);
        Assert.Equal(Start + Lifetime, opened.ExpiresAt);
        Assert.Same(copy, _locks.Find(opened.Id));
    }

    /// <summary>Two baskets priced in the same few seconds read one copy, and each has a lock of its own.</summary>
    [Fact]
    public void TwoBaskets_OnTheSameCopy_HoldTwoLocks()
    {
        var copy = Copy();

        var first = _locks.Open(copy, Lifetime);
        var second = _locks.Open(copy, Lifetime);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Same(_locks.Find(first.Id), _locks.Find(second.Id));
    }

    [Fact]
    public void ALock_AnswersUntilItsLastSecond_AndNotAfter()
    {
        var opened = _locks.Open(Copy(), Lifetime);

        _clock.Advance(Lifetime - TimeSpan.FromSeconds(1));
        Assert.NotNull(_locks.Find(opened.Id));

        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(_locks.Find(opened.Id));
    }

    [Fact]
    public void AnIdNobodyOpened_FindsNothing() => Assert.Null(_locks.Find(Guid.NewGuid()));

    /// <summary>
    /// A lock with no time to run is born expired: no read would ever answer it, and the counter would be
    /// handed an id that prices nothing. Refused where it is asked for, and nothing is held.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Open_RefusesALifetimeThatIsNotAboveZero(int seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _locks.Open(Copy(), TimeSpan.FromSeconds(seconds)));

        Assert.Equal(0, _locks.Count);
    }

    /// <summary>The table forgets on the next open, not on a read and not on the clock alone.</summary>
    [Fact]
    public void Opening_ForgetsEveryLockWhoseTimeIsUp()
    {
        _locks.Open(Copy(1), Lifetime);
        _locks.Open(Copy(2), Lifetime);

        _clock.Advance(Lifetime);
        Assert.Equal(2, _locks.Count);

        _locks.Open(Copy(3), Lifetime);

        Assert.Equal(1, _locks.Count);
    }

    [Fact]
    public void Opening_KeepsTheLocksStillRunning()
    {
        var early = _locks.Open(Copy(1), Lifetime);
        _clock.Advance(TimeSpan.FromMinutes(6));
        var late = _locks.Open(Copy(2), Lifetime);
        _clock.Advance(TimeSpan.FromMinutes(5));

        _locks.Open(Copy(3), Lifetime);

        Assert.Null(_locks.Find(early.Id));
        Assert.NotNull(_locks.Find(late.Id));
        Assert.Equal(2, _locks.Count);
    }
}
