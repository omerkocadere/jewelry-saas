using System.Collections.Concurrent;
using System.Net.ServerSentEvents;
using System.Text.Json;
using KuyumSmart.Api.Common;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.GetLivePrices;
using KuyumSmart.Application.PriceScreens.Touch;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Infrastructure.Tenancy;
using MediatR;
using Microsoft.AspNetCore.Http;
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
                new PriceScreenRowDto(
                    "GOLD:24",
                    PriceScreenLineKind.Gold,
                    Karat.Karat24,
                    null,
                    null,
                    price,
                    price + 30m
                ),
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

        var next = NextAsync(events);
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

        var next = NextAsync(events);
        await RunForAsync(time, TimeSpan.FromSeconds(33));

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(2)));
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

        var next = NextAsync(events);
        price = 6_710m;
        feed.Advance(1);

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(SseEventTypes.Board, events.Current.EventType);
    }

    /// <summary>
    /// A rate row can land while the first board is still being read, the TV stamped present and the first
    /// frame flushed. The signal taken before that read has already fired, so the new board goes out at once
    /// rather than at the five-second fallback.
    /// </summary>
    [Fact]
    public async Task ARateChangeWhileTheFirstBoardIsAsked_IsSentAtOnce()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new RateFeed();
        var asked = 0;
        var sender = new ScreenSender(_ =>
        {
            if (Interlocked.Increment(ref asked) == 1)
            {
                feed.Advance(1);
                return Result.Success(Board);
            }

            return Result.Success(BoardAt(6_710m));
        });
        var source = PriceScreenStream.Source.Screen(tenantId: 7, screenId: 11);

        var (first, changed) = await PriceScreenStream.AskFirstAsync(
            Scopes(sender),
            feed,
            source,
            CancellationToken.None
        );
        await using var events = PriceScreenStream
            .Run(
                first.Value,
                changed,
                source,
                Scopes(sender),
                feed,
                time,
                Json,
                NullLogger.Instance,
                CancellationToken.None
            )
            .GetAsyncEnumerator(CancellationToken.None);
        Assert.True(await events.MoveNextAsync());

        Assert.True(await NextAsync(events).WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(SseEventTypes.Board, events.Current.EventType);
    }

    /// <summary>
    /// A board's stream outlives its request, so every question it asks — the first board, each tick, a TV's
    /// stamp — runs in a scope of its own: the tenant the stream is for, not the request's scope or none.
    /// </summary>
    [Fact]
    public async Task Price_screen_tick_reads_its_own_tenant()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new RateFeed();
        var sender = new ScreenSender(_ => Result.Success(Board));
        var source = PriceScreenStream.Source.Screen(tenantId: 7, screenId: 11);

        var (first, _) = await PriceScreenStream.AskFirstAsync(Scopes(sender), feed, source, CancellationToken.None);
        await PriceScreenStream.TouchAsync(Scopes(sender), 7, 11, alreadyFailing: false, NullLogger.Instance, default);
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, feed, sender, stop.Token, source);
        Assert.True(await events.MoveNextAsync());
        var next = NextAsync(events);

        // Past the fallback, so a tick asks, and past a minute, so it stamps the TV present.
        await RunForAsync(time, TimeSpan.FromSeconds(66));
        await UntilAsync(() => sender.TouchAttempts > 1);
        await stop.CancelAsync();
        while (await next)
            next = NextAsync(events);

        Assert.True(first.IsSuccess);
        Assert.True(sender.Asked > 1, "No tick asked.");
        Assert.True(sender.TouchAttempts > 1, "No tick stamped the screen.");
        Assert.All(sender.AskedIn, scope => Assert.Equal(DataScope.Tenant(7), scope));
    }

    /// <summary>
    /// A TV's own request authenticates under its screen cookie only at authorization, after the request's data
    /// scope is set from the staff session it does not have — so its board is read in its tenant explicitly.
    /// </summary>
    [Fact]
    public async Task A_TVs_board_request_reads_in_its_tenant()
    {
        var sender = new ScreenSender(_ => Result.Success(Board));
        await using var services = new ServiceCollection()
            .AddDataScope()
            .AddScoped<ISender>(provider => sender.In(provider.GetRequiredService<IDataScope>()))
            .BuildServiceProvider(validateScopes: true);
        await using var request = services.CreateAsyncScope();
        // What DataScopeMiddleware leaves a TV's request: no staff session, so no one's rows.
        request.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(DataScope.None);
        var tv = PriceScreenAuthentication.CreatePrincipal(new PairedScreen(TenantId: 7, StoreId: 3, ScreenId: 11));
        var http = new DefaultHttpContext { RequestServices = request.ServiceProvider, User = tv };

        var answer = await Api.Endpoints.PriceScreens.GetPriceScreen(
            tv,
            request.ServiceProvider.GetRequiredService<IDataScopeRunner>(),
            http,
            NullLogger<Api.Endpoints.PriceScreens>.Instance,
            CancellationToken.None
        );

        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.Ok<PriceScreenDto>>(answer);
        Assert.Equal(2, sender.AskedIn.Count());
        Assert.All(sender.AskedIn, scope => Assert.Equal(DataScope.Tenant(7), scope));
    }

    [Fact]
    public async Task WithNoChange_ItAsksAgainAfterFiveSeconds()
    {
        var time = new FakeTimeProvider(Start);
        var sender = new ScreenSender(_ => Result.Success(Board));
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, new RateFeed(), sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = NextAsync(events);

        await RunForAsync(time, TimeSpan.FromSeconds(4));
        Assert.Equal(0, sender.Asked);

        // Two seconds' slack: the fallback fires at five, but the next ask is not due until ten. The fired
        // tick asks on the thread pool, which a full test run can keep busy past the clock's few real
        // milliseconds — so wait for the ask in real time, then end and drain before asserting.
        await RunForAsync(time, TimeSpan.FromSeconds(2));
        await UntilAsync(() => sender.Asked > 0);

        await stop.CancelAsync();
        await next;
        Assert.Equal(1, sender.Asked);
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
        var next = NextAsync(events);

        feed.Advance(1);
        await Task.Delay(200);

        Assert.Equal(2, sender.Asked);

        await stop.CancelAsync();
        await next;
    }

    /// <summary>The tenant pauses at midnight and no rate moves: the fallback still closes the screen.</summary>
    [Fact]
    public async Task APausedTenant_IsClosedByTheFallback_WithoutARateChange()
    {
        var time = new FakeTimeProvider(Start);
        await using var events = Stream(
            time,
            new RateFeed(),
            _ => Result.Failure<PriceScreenDto>(PriceScreenErrors.SubscriptionInactive),
            CancellationToken.None
        );
        Assert.True(await events.MoveNextAsync());

        var next = NextAsync(events);
        // One second's slack past the five-second fallback, so the tick has certainly run.
        await RunForAsync(time, TimeSpan.FromSeconds(6));

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(2)));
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
        var next = NextAsync(events);

        // Two seconds' slack past the third one-minute mark (180 s), short of the next five-second tick.
        // A ping every thirty seconds would otherwise leave the enumerator suspended at that yield — an
        // unread MoveNextAsync — so pings are drained as they land, keeping the loop behind it running.
        for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromSeconds(182); elapsed += TimeSpan.FromSeconds(1))
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2);

            if (next.IsCompleted)
                next = NextAsync(events);
        }

        Assert.Equal(3, sender.Touched);

        // Pings may have come meanwhile; drain them until the cancelled stream ends.
        await stop.CancelAsync();
        while (await next)
            next = NextAsync(events);
    }

    /// <summary>
    /// A person's board in the app is no screen: it asks the tenant's question every tick, and never
    /// stamps a TV as present — or a closed TV would read "online" while someone watched from a desk.
    /// </summary>
    [Fact]
    public async Task TheTenantsOwnBoard_AsksForTheTenant_AndNeverSaysAScreenIsHere()
    {
        var time = new FakeTimeProvider(Start);
        var sender = new ScreenSender(_ => Result.Success(Board));
        using var stop = new CancellationTokenSource();
        await using var events = Stream(
            time,
            new RateFeed(),
            sender,
            stop.Token,
            PriceScreenStream.Source.Tenant(tenantId: 7, userId: 7)
        );
        Assert.True(await events.MoveNextAsync());
        var next = NextAsync(events);

        for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromSeconds(122); elapsed += TimeSpan.FromSeconds(1))
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2);

            if (next.IsCompleted)
                next = NextAsync(events);
        }

        // Ended and drained before asserting: a failed assertion with a MoveNextAsync still pending would
        // surface as the enumerator's NotSupportedException on disposal instead of the real failure.
        await stop.CancelAsync();
        while (await next)
            next = NextAsync(events);

        Assert.NotEmpty(sender.Questions);
        Assert.All(sender.Questions, question => Assert.IsType<GetLivePricesQuery>(question));
        Assert.Equal(0, sender.TouchAttempts);
    }

    /// <summary>
    /// Presence is best-effort: a tick that can answer must answer, whether or not it can also stamp
    /// <c>LastSeenAt</c>. A locked screen row or a full transaction log must not turn a good board into
    /// nothing.
    /// </summary>
    [Fact]
    public async Task AFailingTouch_StillSendsTheBoard()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new RateFeed();
        var price = 6_700m;
        var sender = new ScreenSender(
            _ => Result.Success(BoardAt(price)),
            onTouch: () => throw new TimeoutException("the screen row is locked")
        );
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, feed, sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = NextAsync(events);

        var sawTheChangedBoard = false;
        var seed = 0;

        // Past the one-minute mark — where a touch comes due and fails — change the price and confirm
        // the changed board still arrives. Pings (and any other yield) are drained as they land, the same
        // way ItSaysItIsHere_OnceAMinute keeps the loop behind them running.
        for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromSeconds(70); elapsed += TimeSpan.FromSeconds(1))
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2);

            if (elapsed == TimeSpan.FromSeconds(62))
            {
                price += 10m;
                feed.Advance(++seed);
            }

            if (next.IsCompleted)
            {
                // The marker price identifies the specific changed board, not the board the connect-time
                // fill already sent at the very first tick (the stream's stub "first" board starts empty).
                if (
                    await next
                    && events.Current.EventType == SseEventTypes.Board
                    && events.Current.Data.Contains("6710")
                )
                    sawTheChangedBoard = true;

                next = NextAsync(events);
            }
        }

        await stop.CancelAsync();
        while (await next)
            next = NextAsync(events);

        Assert.True(sender.TouchAttempts > 0, "the touch never came due in the test window");
        Assert.Equal(0, sender.Touched);
        Assert.True(sawTheChangedBoard, "the changed board never arrived");
    }

    /// <summary>
    /// A failing write is retried on the next stamp interval, not on every following tick — otherwise a
    /// screen stuck behind a lock spends every tick attempting the same write pointlessly.
    /// </summary>
    [Fact]
    public async Task AFailingTouchIsRetriedAMinuteLater_NotEveryTick()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new RateFeed();
        var price = 6_700m;
        var sender = new ScreenSender(
            _ => Result.Success(BoardAt(price)),
            onTouch: () => throw new TimeoutException("the screen row is locked")
        );
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, feed, sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = NextAsync(events);

        var seed = 0;
        var attemptsAtOneMinute = -1;
        var attemptsAtNinetySeconds = -1;

        // 130 s: crosses the one-minute touch mark once (one attempt) and the two-minute mark once more
        // (a second attempt), with a price change dropped in every five seconds throughout so a tick the
        // bug drops shows up as a stall rather than silently vanishing. Every yield is drained as it
        // lands, the same way ItSaysItIsHere_OnceAMinute keeps the loop behind it running.
        for (var elapsed = TimeSpan.Zero; elapsed < TimeSpan.FromSeconds(130); elapsed += TimeSpan.FromSeconds(1))
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2);

            if ((int)elapsed.TotalSeconds % 5 == 0)
            {
                price += 1m;
                feed.Advance(++seed);
            }

            if (next.IsCompleted)
            {
                Assert.True(await next);
                next = NextAsync(events);
            }

            if (elapsed == TimeSpan.FromSeconds(65))
                attemptsAtOneMinute = sender.TouchAttempts;
            if (elapsed == TimeSpan.FromSeconds(95))
                attemptsAtNinetySeconds = sender.TouchAttempts;
        }

        await stop.CancelAsync();
        while (await next)
            next = NextAsync(events);

        Assert.Equal(1, attemptsAtOneMinute);
        Assert.Equal(1, attemptsAtNinetySeconds);
        Assert.Equal(2, sender.TouchAttempts);
        Assert.Equal(0, sender.Touched);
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
        var next = NextAsync(events);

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
                    next = NextAsync(events);
            }

            Assert.Equal(1, feed.Subscriptions);
        }
        finally
        {
            // Always cancel and drain before disposal, win or lose the assertion above — an
            // undisposed MoveNextAsync() throws NotSupportedException and masks the real failure.
            await stop.CancelAsync();
            while (await next)
                next = NextAsync(events);
        }
    }

    private static IAsyncEnumerator<SseItem<string>> Stream(
        TimeProvider time,
        IRateFeed feed,
        Func<IQuery<PriceScreenDto>, Result<PriceScreenDto>> answer,
        CancellationToken stop
    ) => Stream(time, feed, new ScreenSender(answer), stop);

    /// <summary>A TV's stream (screen 11) unless <paramref name="source"/> says otherwise.</summary>
    private static IAsyncEnumerator<SseItem<string>> Stream(
        TimeProvider time,
        IRateFeed feed,
        ScreenSender sender,
        CancellationToken stop,
        PriceScreenStream.Source? source = null
    )
    {
        return PriceScreenStream
            .Run(
                Board,
                feed.ChangedAsync(stop),
                source ?? PriceScreenStream.Source.Screen(tenantId: 7, screenId: 11),
                Scopes(sender),
                feed,
                time,
                Json,
                NullLogger.Instance,
                stop
            )
            .GetAsyncEnumerator(CancellationToken.None);
    }

    /// <summary>The scopes the stream asks in: each resolves the one sender, which notes the scope it was asked in.</summary>
    private static IDataScopeRunner Scopes(ScreenSender sender) =>
        new ServiceCollection()
            .AddDataScope()
            .AddScoped<ISender>(provider => sender.In(provider.GetRequiredService<IDataScope>()))
            .BuildServiceProvider()
            .GetRequiredService<IDataScopeRunner>();

    /// <summary>
    /// A fresh <c>MoveNextAsync</c> held in a variable and consumed exactly once, as a <see cref="Task{T}"/> —
    /// so a caller may check <c>IsCompleted</c> and reassign in a loop without ever re-touching the
    /// <see cref="ValueTask{T}"/> underneath, which only tolerates a single await.
    /// </summary>
    private static Task<bool> NextAsync(IAsyncEnumerator<SseItem<string>> events)
    {
        ValueTask<bool> pending = events.MoveNextAsync();
        return pending.AsTask();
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

    /// <summary>
    /// Waits in real time, up to two seconds, for what the loop does on the thread pool once the clock has
    /// moved. Never throws: the caller ends the stream and asserts, so a miss reads as the real failure.
    /// </summary>
    private static async Task UntilAsync(Func<bool> done)
    {
        for (var waited = 0; waited < 2_000 && !done(); waited += 10)
            await Task.Delay(10);
    }

    /// <summary>
    /// Answers a stream's two questions — the board (whichever board the stream carries), and the
    /// presence stamp. <paramref name="onTouch"/> runs on every touch attempt and may throw, standing in
    /// for a write that fails (a locked row, a full log) while the board keeps answering fine.
    /// </summary>
    private sealed class ScreenSender(
        Func<IQuery<PriceScreenDto>, Result<PriceScreenDto>> answer,
        Action? onTouch = null
    ) : ISender
    {
        private readonly ConcurrentQueue<IQuery<PriceScreenDto>> _questions = new();
        private readonly ConcurrentQueue<DataScope> _askedIn = new();
        private int _touched;
        private int _touchAttempts;

        public int Asked => _questions.Count;
        public IEnumerable<IQuery<PriceScreenDto>> Questions => _questions;
        public int Touched => Volatile.Read(ref _touched);
        public int TouchAttempts => Volatile.Read(ref _touchAttempts);

        /// <summary>The data scope each question and each stamp was sent in, when sent through <see cref="In"/>.</summary>
        public IEnumerable<DataScope> AskedIn => _askedIn;

        /// <summary>This sender as one DI scope resolves it: every request notes the scope it is sent in.</summary>
        public ISender In(IDataScope scope) => new Noting(this, scope);

        public Task<TResponse> Send<TResponse>(
            IRequest<TResponse> request,
            CancellationToken cancellationToken = default
        )
        {
            switch (request)
            {
                case TouchPriceScreenCommand:
                    Interlocked.Increment(ref _touchAttempts);
                    onTouch?.Invoke();
                    Interlocked.Increment(ref _touched);
                    return Task.FromResult((TResponse)(object)Result.Success());
                case IQuery<PriceScreenDto> query:
                    _questions.Enqueue(query);
                    return Task.FromResult((TResponse)(object)answer(query));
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

        private sealed class Noting(ScreenSender sender, IDataScope scope) : ISender
        {
            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request,
                CancellationToken cancellationToken = default
            )
            {
                sender._askedIn.Enqueue(scope.Current);
                return sender.Send(request, cancellationToken);
            }

            public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
                where TRequest : IRequest => throw new NotSupportedException();

            public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request,
                CancellationToken cancellationToken = default
            ) => throw new NotSupportedException();

            public IAsyncEnumerable<object?> CreateStream(
                object request,
                CancellationToken cancellationToken = default
            ) => throw new NotSupportedException();
        }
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
