using System.Net.ServerSentEvents;
using System.Text.Json;
using KuyumSmart.Api.Common;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.GetScreen;
using KuyumSmart.Application.PriceScreens.Touch;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>
/// The TV trusts its figures for as long as the stream keeps talking. So the stream may only keep
/// talking while it can still answer for them.
/// </summary>
public class PriceScreenStreamTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly PriceScreenDto Board = new(
        "Goldman",
        "Avcılar",
        null,
        PriceScreenTheme.Dark,
        null,
        DisplayCurrency.TRY,
        [],
        Start,
        Start
    );

    private static PriceScreenDto BoardAt(decimal price) =>
        Board with
        {
            Rows =
            [
                new PriceScreenRowDto("BAR:24", ValuableKind.GoldBar, Karat.Karat24, null, null, price, price + 30m),
            ],
        };

    /// <summary>
    /// The database unreachable, every tick throwing: a ping would tell the TV its figures still stand,
    /// and it would show them under a green dot for as long as the outage lasted.
    /// </summary>
    [Fact]
    public async Task WhileEveryTickFails_TheStreamFallsSilent()
    {
        var time = new FakeTimeProvider(Start);
        using var stop = new CancellationTokenSource();
        await using var events = Stream(
            time,
            new RateFeed(),
            _ => throw new TimeoutException("the database is unreachable"),
            stop.Token
        );
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        await RunForAsync(time, TimeSpan.FromMinutes(2));

        var sentSomething = next.IsCompleted;
        await stop.CancelAsync();
        Assert.False(sentSomething, $"sent a {(await next ? events.Current.EventType : "nothing")}");
    }

    [Fact]
    public async Task WhileTicksAnswer_AQuietBoardIsVouchedForByAPing()
    {
        var time = new FakeTimeProvider(Start);
        await using var events = Stream(time, new RateFeed(), _ => Result.Success(Board), CancellationToken.None);
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        await RunForAsync(time, TimeSpan.FromSeconds(33));

        Assert.True(next.IsCompleted && next.Result);
        Assert.Equal(SseEventTypes.Ping, events.Current.EventType);
    }

    [Fact]
    public async Task ARateChange_IsSentAtOnce()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new RateFeed();
        var price = 6_700m;
        await using var events = Stream(time, feed, _ => Result.Success(BoardAt(price)), CancellationToken.None);
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        price = 6_710m;
        feed.Advance(1);

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(SseEventTypes.Board, events.Current.EventType);
    }

    [Fact]
    public async Task WithNoChange_ItAsksAgainAfterFiveSeconds()
    {
        var time = new FakeTimeProvider(Start);
        var sender = new ScreenSender(_ => Result.Success(Board));
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, new RateFeed(), sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();

        await RunForAsync(time, TimeSpan.FromSeconds(4));
        Assert.Equal(0, sender.Asked);

        // Two seconds' slack: the fallback fires at five, but the next ask is not due until ten.
        await RunForAsync(time, TimeSpan.FromSeconds(2));
        Assert.Equal(1, sender.Asked);

        await stop.CancelAsync();
        await next;
    }

    /// <summary>A change that lands while a tick is asking is not lost — the next tick comes at once.</summary>
    [Fact]
    public async Task AChangeDuringATick_IsNotLost()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new RateFeed();
        var advancedDuringATick = 0;
        var sender = new ScreenSender(_ =>
        {
            if (Interlocked.Exchange(ref advancedDuringATick, 1) == 0)
                feed.Advance(2);

            return Result.Success(Board);
        });
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, feed, sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();

        feed.Advance(1);
        await Task.Delay(200);

        Assert.Equal(2, sender.Asked);

        await stop.CancelAsync();
        await next;
    }

    /// <summary>The shop pauses at midnight and no rate moves: the fallback still closes the screen.</summary>
    [Fact]
    public async Task APausedShop_IsClosedByTheFallback_WithoutARateChange()
    {
        var time = new FakeTimeProvider(Start);
        await using var events = Stream(
            time,
            new RateFeed(),
            _ => Result.Failure<PriceScreenDto>(PriceScreenErrors.SubscriptionInactive),
            CancellationToken.None
        );
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        // One second's slack past the five-second fallback, so the tick has certainly run.
        await RunForAsync(time, TimeSpan.FromSeconds(6));

        Assert.True(next.IsCompleted && next.Result);
        Assert.Equal(SseEventTypes.ScreenClosed, events.Current.EventType);
    }

    [Fact]
    public async Task ItSaysItIsHere_OnceAMinute()
    {
        var time = new FakeTimeProvider(Start);
        var sender = new ScreenSender(_ => Result.Success(Board));
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, new RateFeed(), sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();

        // Two seconds' slack past the third one-minute mark (180 s), short of the next five-second tick.
        // A ping every thirty seconds would otherwise leave the enumerator suspended at that yield — an
        // unread MoveNextAsync — so pings are drained as they land, keeping the loop behind it running.
        for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromSeconds(182); elapsed += TimeSpan.FromSeconds(1))
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2);

            if (next.IsCompleted)
                next = events.MoveNextAsync().AsTask();
        }

        Assert.Equal(3, sender.Touched);

        // Pings may have come meanwhile; drain them until the cancelled stream ends.
        await stop.CancelAsync();
        while (await next)
            next = events.MoveNextAsync().AsTask();
    }

    /// <summary>
    /// A wake from the fallback leaves the old signal still pending; resubscribing then would abandon it
    /// as an unreleased waiter on the shared feed — twelve fallback ticks in a minute must not create
    /// twelve more waiters, only the one subscription taken before the loop starts.
    /// </summary>
    [Fact]
    public async Task FallbackWakes_DoNotPileUpWaitersOnTheFeed()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new CountingFeed();
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, feed, _ => Result.Success(Board), stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();

        try
        {
            // One second's slack past the twelfth five-second fallback tick (60 s), so it has certainly run.
            // A ping every thirty seconds would otherwise leave the enumerator suspended at that yield, so
            // pings are drained as they land, keeping the loop behind them — and the fallback ticks — running.
            for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromSeconds(61); elapsed += TimeSpan.FromSeconds(1))
            {
                time.Advance(TimeSpan.FromSeconds(1));
                await Task.Delay(2);

                if (next.IsCompleted)
                    next = events.MoveNextAsync().AsTask();
            }

            Assert.Equal(1, feed.Subscriptions);
        }
        finally
        {
            // Always cancel and drain before disposal, win or lose the assertion above — an
            // undisposed MoveNextAsync() throws NotSupportedException and masks the real failure.
            await stop.CancelAsync();
            while (await next)
                next = events.MoveNextAsync().AsTask();
        }
    }

    private static IAsyncEnumerator<SseItem<string>> Stream(
        TimeProvider time,
        IRateFeed feed,
        Func<GetPriceScreenQuery, Result<PriceScreenDto>> answer,
        CancellationToken stop
    ) => Stream(time, feed, new ScreenSender(answer), stop);

    private static IAsyncEnumerator<SseItem<string>> Stream(
        TimeProvider time,
        IRateFeed feed,
        ScreenSender sender,
        CancellationToken stop
    )
    {
        var scopes = new ServiceCollection()
            .AddSingleton<ISender>(sender)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        return PriceScreenStream
            .Run(Board, 11, scopes, feed, time, Json, NullLogger.Instance, stop, CancellationToken.None)
            .GetAsyncEnumerator(CancellationToken.None);
    }

    /// <summary>Moves the clock a tick at a time, letting the loop run between steps.</summary>
    private static async Task RunForAsync(FakeTimeProvider time, TimeSpan span)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < span; elapsed += TimeSpan.FromSeconds(1))
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2);
        }
    }

    /// <summary>Answers the screen's two questions — the board, and the presence stamp.</summary>
    private sealed class ScreenSender(Func<GetPriceScreenQuery, Result<PriceScreenDto>> answer) : ISender
    {
        private int _asked;
        private int _touched;

        public int Asked => Volatile.Read(ref _asked);
        public int Touched => Volatile.Read(ref _touched);

        public Task<TResponse> Send<TResponse>(
            IRequest<TResponse> request,
            CancellationToken cancellationToken = default
        )
        {
            switch (request)
            {
                case GetPriceScreenQuery query:
                    Interlocked.Increment(ref _asked);
                    return Task.FromResult((TResponse)(object)answer(query));
                case TouchPriceScreenCommand:
                    Interlocked.Increment(ref _touched);
                    return Task.FromResult((TResponse)(object)Result.Success());
                default:
                    throw new NotSupportedException(request.GetType().Name);
            }
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>Counts how many times it is subscribed; its signal only ever fires by cancellation.</summary>
    private sealed class CountingFeed : IRateFeed
    {
        private int _subscriptions;

        public int Subscriptions => Volatile.Read(ref _subscriptions);

        public long Version => 0;

        public Task ChangedAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _subscriptions);
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }
}
