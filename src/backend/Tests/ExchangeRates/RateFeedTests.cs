using KuyumSmart.Infrastructure.Services.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>The feed's version is the newest row this process has seen; a newer one wakes whoever waits.</summary>
public class RateFeedTests
{
    [Fact]
    public async Task ANewerRow_MovesTheVersion_AndWakesTheWaiter()
    {
        var feed = new RateFeed();
        var changed = feed.ChangedAsync(CancellationToken.None);

        Assert.True(feed.Advance(42));

        await changed.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(42, feed.Version);
    }

    [Fact]
    public void TheSameOrAnOlderRow_ChangesNothing()
    {
        var feed = new RateFeed();
        feed.Advance(42);
        var changed = feed.ChangedAsync(CancellationToken.None);

        Assert.False(feed.Advance(42));
        Assert.False(feed.Advance(41));

        Assert.False(changed.IsCompleted);
        Assert.Equal(42, feed.Version);
    }

    [Fact]
    public async Task AWaiterWhoCameAfterAChange_WaitsForTheNextOne()
    {
        var feed = new RateFeed();
        feed.Advance(1);

        var changed = feed.ChangedAsync(CancellationToken.None);
        Assert.False(changed.IsCompleted);

        feed.Advance(2);
        await changed.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task AWaiterWhoLeaves_IsReleased()
    {
        var feed = new RateFeed();
        using var leave = new CancellationTokenSource();
        var changed = feed.ChangedAsync(leave.Token);

        await leave.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => changed);
    }
}
