using System.Collections.Concurrent;
using System.Diagnostics;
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
/// <remarks>
/// Every stream here runs on a clock that moves only while the stream waits on it (<see cref="RunningStream"/>), so
/// what a test counts at a given second is what the loop did by that second, however busy the machine.
/// </remarks>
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
        await using var stream = new RunningStream(
            new RateFeed(),
            new ScreenSender(_ => throw new TimeoutException("the database is unreachable"))
        );

        await stream.RunForAsync(TimeSpan.FromMinutes(2));

        // Nothing past the board it opened with.
        Assert.Equal([SseEventTypes.Board], stream.EventTypes);
    }

    [Fact]
    public async Task WhileTicksAnswer_AQuietBoardIsVouchedForByAPing()
    {
        await using var stream = new RunningStream(new RateFeed(), new ScreenSender(_ => Result.Success(Board)));

        await stream.RunForAsync(TimeSpan.FromSeconds(33));

        Assert.Equal([SseEventTypes.Board, SseEventTypes.Ping], stream.EventTypes);
    }

    /// <summary>The changed board goes out with the clock standing still: the five-second fallback never fired.</summary>
    [Fact]
    public async Task ARateChange_IsSentAtOnce()
    {
        var feed = new RateFeed();
        var price = 6_700m;
        await using var stream = new RunningStream(feed, new ScreenSender(_ => Result.Success(BoardAt(price))));

        price = 6_710m;
        feed.Advance(1);
        await stream.UntilAsync(() => stream.Sent.Count > 1);

        Assert.Equal([SseEventTypes.Board, SseEventTypes.Board], stream.EventTypes);
    }

    /// <summary>
    /// A rate row can land while the first board is still being read, the TV stamped present and the first
    /// frame flushed. The signal taken before that read has already fired, so the new board goes out at once
    /// rather than at the five-second fallback.
    /// </summary>
    [Fact]
    public async Task ARateChangeWhileTheFirstBoardIsAsked_IsSentAtOnce()
    {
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

        await using var stream = await RunningStream.OpenAsync(
            feed,
            sender,
            PriceScreenStream.Source.Screen(tenantId: 7, screenId: 11)
        );
        await stream.UntilAsync(() => stream.Sent.Count > 1);

        Assert.Equal([SseEventTypes.Board, SseEventTypes.Board], stream.EventTypes);
    }

    /// <summary>
    /// A board's stream outlives its request, so every question it asks — the first board, each tick, a TV's
    /// stamp — runs in a scope of its own: the tenant the stream is for, not the request's scope or none.
    /// </summary>
    [Fact]
    public async Task Price_screen_tick_reads_its_own_tenant()
    {
        var feed = new RateFeed();
        var sender = new ScreenSender(_ => Result.Success(Board));
        var source = PriceScreenStream.Source.Screen(tenantId: 7, screenId: 11);

        var (first, _) = await PriceScreenStream.AskFirstAsync(Scopes(sender), feed, source, CancellationToken.None);
        await PriceScreenStream.TouchAsync(Scopes(sender), 7, 11, alreadyFailing: false, NullLogger.Instance, default);
        await using var stream = new RunningStream(feed, sender, source);

        // Past the fallback, so a tick asks, and past a minute, so it stamps the TV present.
        await stream.RunForAsync(TimeSpan.FromSeconds(66));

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
        var sender = new ScreenSender(_ => Result.Success(Board));
        await using var stream = new RunningStream(new RateFeed(), sender);

        await stream.RunForAsync(TimeSpan.FromSeconds(4));
        Assert.Equal(0, sender.Asked);

        // The fallback fires at five; the next ask is not due until ten.
        await stream.RunForAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, sender.Asked);
    }

    /// <summary>A change that lands while a tick is asking is not lost — the next tick comes at once.</summary>
    [Fact]
    public async Task AChangeDuringATick_IsNotLost()
    {
        var feed = new RateFeed();
        var advancedDuringATick = 0;
        var sender = new ScreenSender(_ =>
        {
            if (Interlocked.Exchange(ref advancedDuringATick, 1) == 0)
                feed.Advance(2);

            return Result.Success(Board);
        });
        await using var stream = new RunningStream(feed, sender);

        // The clock stands still, so only the two changes can bring asks; the stream waits on its clock again before
        // the count is read, so a third would already be in it.
        feed.Advance(1);
        await stream.UntilAsync(() => sender.Asked >= 2);

        Assert.Equal(2, sender.Asked);
    }

    /// <summary>The tenant pauses at midnight and no rate moves: the fallback still closes the screen.</summary>
    [Fact]
    public async Task APausedTenant_IsClosedByTheFallback_WithoutARateChange()
    {
        await using var stream = new RunningStream(
            new RateFeed(),
            new ScreenSender(_ => Result.Failure<PriceScreenDto>(PriceScreenErrors.SubscriptionInactive))
        );

        await stream.RunForAsync(PriceScreenStream.Fallback);

        Assert.Equal([SseEventTypes.Board, SseEventTypes.ScreenClosed], stream.EventTypes);
    }

    [Fact]
    public async Task ItSaysItIsHere_OnceAMinute()
    {
        var sender = new ScreenSender(_ => Result.Success(Board));
        await using var stream = new RunningStream(new RateFeed(), sender);

        // To the third one-minute mark, its tick run: 36 ticks, a ping every thirty seconds, a stamp every sixty.
        await stream.RunForAsync(TimeSpan.FromSeconds(180));

        Assert.Equal(3, sender.Touched);
    }

    /// <summary>
    /// A person's board in the app is no screen: it asks the tenant's question every tick, and never
    /// stamps a TV as present — or a closed TV would read "online" while someone watched from a desk.
    /// </summary>
    [Fact]
    public async Task TheTenantsOwnBoard_AsksForTheTenant_AndNeverSaysAScreenIsHere()
    {
        var sender = new ScreenSender(_ => Result.Success(Board));
        await using var stream = new RunningStream(
            new RateFeed(),
            sender,
            PriceScreenStream.Source.Tenant(tenantId: 7, userId: 7)
        );

        await stream.RunForAsync(TimeSpan.FromSeconds(122));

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
        var feed = new RateFeed();
        var price = 6_700m;
        var sender = new ScreenSender(
            _ => Result.Success(BoardAt(price)),
            onTouch: () => throw new TimeoutException("the screen row is locked")
        );
        await using var stream = new RunningStream(feed, sender);

        // Past the one-minute mark, where a touch comes due and fails; then the price moves.
        await stream.RunForAsync(TimeSpan.FromSeconds(62));
        price += 10m;
        feed.Advance(1);

        // The marker price tells the changed board from the 6,700 one the first tick sent over the stream's opening
        // board, which has no rows.
        Assert.True(
            await stream.UntilAsync(() => stream.Sent.Exists(IsTheChangedBoard)),
            "the changed board never arrived"
        );
        Assert.Equal(1, sender.TouchAttempts);
        Assert.Equal(0, sender.Touched);

        static bool IsTheChangedBoard(SseItem<string> sent) =>
            sent.EventType == SseEventTypes.Board && sent.Data.Contains("6710", StringComparison.Ordinal);
    }

    /// <summary>
    /// A failing write is retried on the next stamp interval, not on every following tick — otherwise a
    /// screen stuck behind a lock spends every tick attempting the same write pointlessly.
    /// </summary>
    [Fact]
    public async Task AFailingTouchIsRetriedAMinuteLater_NotEveryTick()
    {
        var feed = new RateFeed();
        var price = 6_700m;
        var sender = new ScreenSender(
            _ => Result.Success(BoardAt(price)),
            onTouch: () => throw new TimeoutException("the screen row is locked")
        );
        await using var stream = new RunningStream(feed, sender);

        var seed = 0;
        var attemptsAtOneMinute = -1;
        var attemptsAtNinetySeconds = -1;

        // 130 s: crosses the one-minute touch mark once (one attempt) and the two-minute mark once more (a
        // second attempt), with a price change dropped in every five seconds throughout, each of which must reach
        // the board — a tick the failing touch swallowed shows up here rather than silently vanishing.
        for (var second = 1; second <= 130; second++)
        {
            await stream.RunForAsync(TimeSpan.FromSeconds(1));

            if (second % 5 == 2)
            {
                var sent = stream.Sent.Count;
                price += 1m;
                feed.Advance(++seed);
                Assert.True(await stream.UntilAsync(() => stream.Sent.Count > sent), $"The change at {second} s.");
            }

            if (second == 65)
                attemptsAtOneMinute = sender.TouchAttempts;
            if (second == 95)
                attemptsAtNinetySeconds = sender.TouchAttempts;
        }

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
        var feed = new CountingFeed();
        await using var stream = new RunningStream(feed, new ScreenSender(_ => Result.Success(Board)));

        // Twelve five-second fallback ticks, the twelfth run.
        await stream.RunForAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(1, feed.Subscriptions);
    }

    /// <summary>The scopes the stream asks in: each resolves the one sender, which notes the scope it was asked in.</summary>
    private static IDataScopeRunner Scopes(ScreenSender sender) =>
        new ServiceCollection()
            .AddDataScope()
            .AddScoped<ISender>(provider => sender.In(provider.GetRequiredService<IDataScope>()))
            .BuildServiceProvider()
            .GetRequiredService<IDataScopeRunner>();

    /// <summary>
    /// A stream under test, on a <see cref="LoopClock"/> moved only while the stream waits on it, and read as it
    /// sends: a ping or a board left unread holds the loop at its yield, where a moving clock would pass it by.
    /// </summary>
    /// <remarks>
    /// <para>The clock used to move a second for every few milliseconds of real time, whether or not the loop had
    /// caught up. On a busy machine a tick was still being answered, or a ping still unread, when the clock moved on;
    /// the next fallback was armed late, and the ticks drifted past the marks a test counts. At 100 % CPU one run in
    /// five failed.</para>
    /// <para>Disposed, it ends the stream and reads it to its end before letting it go. An enumerator disposed with a
    /// read still pending throws <see cref="NotSupportedException"/>, and that took the place of the failed assertion
    /// that had left the read pending.</para>
    /// </remarks>
    private sealed class RunningStream : IAsyncDisposable
    {
        /// <summary>
        /// How long, in real time, the loop is given to reach a step: far past what a working loop takes on a busy
        /// machine, so only a broken one meets it, and it fails rather than hangs.
        /// </summary>
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

        private readonly CancellationTokenSource _stop;
        private readonly IAsyncEnumerator<SseItem<string>> _events;
        private Task<bool> _next;
        private bool _ended;

        /// <summary>A TV's stream (screen 11) unless <paramref name="source"/> says otherwise, opening on <see cref="Board"/>.</summary>
        public RunningStream(IRateFeed feed, ScreenSender sender, PriceScreenStream.Source? source = null)
            : this(new CancellationTokenSource(), feed, sender, source, opening: null) { }

        private RunningStream(
            CancellationTokenSource stop,
            IRateFeed feed,
            ScreenSender sender,
            PriceScreenStream.Source? source,
            PriceScreenStream.Opening? opening
        )
        {
            _stop = stop;
            _events = PriceScreenStream
                .Run(
                    opening?.First.Value ?? Board,
                    opening?.Changed ?? feed.ChangedAsync(stop.Token),
                    source ?? PriceScreenStream.Source.Screen(tenantId: 7, screenId: 11),
                    Scopes(sender),
                    feed,
                    Time,
                    Json,
                    NullLogger.Instance,
                    stop.Token
                )
                .GetAsyncEnumerator(CancellationToken.None);
            _next = NextAsync();
        }

        /// <summary>A stream opened as the endpoint opens one: its first board asked, and the feed's signal taken, first.</summary>
        public static async Task<RunningStream> OpenAsync(
            IRateFeed feed,
            ScreenSender sender,
            PriceScreenStream.Source source
        )
        {
            var stop = new CancellationTokenSource();
            var opening = await PriceScreenStream.AskFirstAsync(Scopes(sender), feed, source, stop.Token);
            return new RunningStream(stop, feed, sender, source, opening);
        }

        public LoopClock Time { get; } = new();

        /// <summary>Everything the stream has sent so far, in order: the board it opened with first.</summary>
        public List<SseItem<string>> Sent { get; } = [];

        public string[] EventTypes => [.. Sent.Select(sent => sent.EventType)];

        /// <summary>
        /// Moves the clock <paramref name="span"/> on, a second at a time, each step only once the loop waits on the
        /// clock. It returns with the loop waiting again, whatever the last step woke run to its end, or ended.
        /// </summary>
        public async Task RunForAsync(TimeSpan span)
        {
            var until = Time.GetUtcNow() + span;
            while (await WaitingAsync() && Time.GetUtcNow() < until)
                Time.Advance(TimeSpan.FromSeconds(1));
        }

        /// <summary>
        /// Reads the stream, the clock standing still, until <paramref name="done"/> holds and the loop waits on the
        /// clock again: <see langword="false"/> when it did not hold within <see cref="Patience"/>, for the caller to
        /// assert on what the stream did instead.
        /// </summary>
        public async Task<bool> UntilAsync(Func<bool> done)
        {
            var waited = Stopwatch.StartNew();
            while (true)
            {
                var open = await ReadSentAsync();
                if (done())
                    break;
                if (!open || waited.Elapsed > Patience)
                    return false;

                // What it waits on may be the sender's count, not a send: looked at again every few milliseconds.
                await Task.WhenAny(_next, Task.Delay(10, CancellationToken.None));
            }

            await WaitingAsync();
            return true;
        }

        /// <summary>
        /// Ends the stream and reads it to its end, so the enumerator is disposed with no read pending and a failure
        /// in the test is the one reported.
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            try
            {
                while (!_ended && await _next)
                    _next = NextAsync();
            }
            finally
            {
                await _events.DisposeAsync();
                _stop.Dispose();
            }
        }

        /// <summary>
        /// Reads what the stream sends until its loop waits on the clock (<see langword="true"/>) or the stream ends.
        /// </summary>
        private async Task<bool> WaitingAsync()
        {
            using var patience = new CancellationTokenSource(Patience);
            var givenUp = Task.Delay(Timeout.Infinite, patience.Token);
            while (true)
            {
                // Taken before the reads, so a fallback armed while they run still wakes the wait below.
                var armed = Time.Waiting;
                if (!await ReadSentAsync())
                    return false;
                if (Time.Waiting.IsCompleted)
                    return true;
                if (givenUp.IsCompleted)
                    throw new TimeoutException(
                        $"The stream did not wait on its clock again within {Patience.TotalSeconds:0} s of real time, "
                            + $"{Time.GetUtcNow() - Start} into its run, having sent {string.Join(", ", EventTypes)}."
                    );

                await Task.WhenAny(armed, _next, givenUp);
            }
        }

        /// <summary>Takes in whatever the stream has sent: <see langword="false"/> once it has ended.</summary>
        private async Task<bool> ReadSentAsync()
        {
            while (!_ended && _next.IsCompleted)
            {
                if (await _next)
                {
                    Sent.Add(_events.Current);
                    _next = NextAsync();
                }
                else
                    _ended = true;
            }

            return !_ended;
        }

        /// <summary>
        /// A fresh <c>MoveNextAsync</c> as a <see cref="Task{T}"/>, so it may be looked at and awaited more than once;
        /// the <see cref="ValueTask{T}"/> underneath tolerates a single await.
        /// </summary>
        private Task<bool> NextAsync() => _events.MoveNextAsync().AsTask();
    }

    /// <summary>
    /// A fake clock that knows when the stream waits on it. The stream's one timer is its fallback
    /// (<see cref="PriceScreenStream.Fallback"/>), armed as the loop waits between ticks and gone once it fires or a
    /// rate change wakes the loop first, so a timer armed is the loop waiting, and the clock may move.
    /// </summary>
    private sealed class LoopClock() : FakeTimeProvider(PriceScreenStreamTests.Start)
    {
        private readonly Lock _gate = new();
        private int _armed;
        private TaskCompletionSource _waiting = NewSignal();

        /// <summary>Completes once a timer is armed: already complete while one is.</summary>
        public Task Waiting
        {
            get
            {
                lock (_gate)
                    return _waiting.Task;
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (period != Timeout.InfiniteTimeSpan)
                throw new NotSupportedException("The stream's timer is Task.Delay's, which fires once.");

            var timer = new CountedTimer(this, callback, state);
            // Counted only once the base clock holds it, so the clock is never moved before the timer can fire.
            timer.Arm(base.CreateTimer(static self => ((CountedTimer)self!).Fire(), timer, dueTime, period));
            return timer;
        }

        private void Armed()
        {
            lock (_gate)
            {
                _armed++;
                _waiting.TrySetResult();
            }
        }

        private void Disarmed()
        {
            lock (_gate)
            {
                if (--_armed == 0)
                    _waiting = NewSignal();
            }
        }

        private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>One timer of the stream's: counted from when the clock holds it until it fires or is disposed.</summary>
        private sealed class CountedTimer(LoopClock clock, TimerCallback callback, object? state) : ITimer
        {
            private const int New = 0;
            private const int Held = 1;
            private const int Gone = 2;

            private ITimer? _inner;
            private int _state = New;

            public void Arm(ITimer inner)
            {
                _inner = inner;
                if (Interlocked.CompareExchange(ref _state, Held, New) == New)
                    clock.Armed();
            }

            /// <summary>Uncounted before the stream's callback runs, so the loop it wakes is never taken for waiting.</summary>
            public void Fire()
            {
                Disarm();
                callback(state);
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) =>
                throw new NotSupportedException("The stream's timer is Task.Delay's, which is never changed.");

            public void Dispose()
            {
                _inner?.Dispose();
                Disarm();
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }

            private void Disarm()
            {
                if (Interlocked.Exchange(ref _state, Gone) == Held)
                    clock.Disarmed();
            }
        }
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
