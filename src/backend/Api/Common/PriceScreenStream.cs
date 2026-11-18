using System.Diagnostics;
using System.Globalization;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.GetLivePrices;
using KuyumSmart.Application.PriceScreens.GetScreen;

namespace KuyumSmart.Api.Common;

/// <summary>A live price board — a paired TV's, or the app's own: asked every tick, sent only when it changed.</summary>
/// <remarks>
/// <para><b>A signal, then a fallback.</b> The prices come from a table an outside job writes;
/// <c>RateFeedWatcher</c> notices a new row within a second and every open stream wakes on it. With no
/// new row a stream still asks every five seconds, for what a row does not announce. The board is
/// cached per tenant and rate copy, so ten TVs of one tenant cost one count.</para>
///
/// <para><b>A fresh scope per tick, in the stream's tenant.</b> The stream lives for hours; a DbContext must
/// not. Each tick opens its own scope through <see cref="IDataScopeRunner.InTenantAsync{T}"/>, in the tenant the
/// <see cref="Source"/> names, so the tenant filter narrows every query to it. A new scope has no data scope
/// of its own, and a TV's principal reaches the request only at authorization, after the request's was set.
/// The request's <see cref="HttpContext"/> still flows with the async call chain, so the handlers see the
/// stream's principal — a screen's, or a person's — when they ask who is asking.</para>
///
/// <para><b>Silence means something.</b> A board is sent when it changes, and a <c>ping</c> when nothing
/// has been sent for thirty seconds — so a board that hears nothing for a minute knows it is cut off, and
/// says "ask for a price" rather than showing a figure the market has left behind. A ping vouches for
/// the board on screen, so only a tick that answered sends one: a stream whose ticks keep failing falls
/// silent, and the board takes its figures down.</para>
///
/// <para><b>One bad tick is not a dead board.</b> A tick that throws is skipped; the next one tries
/// again. The first failure of a run is a warning, the rest of the run debug — an outage is one line per
/// board, not one every few seconds. Only the board's own answer — a TV's screen removed, or its tenant
/// paused — ends the stream, with a <c>screen-closed</c> event that sends the client back to ask again.</para>
/// </remarks>
internal static partial class PriceScreenStream
{
    /// <summary>
    /// How long a stream waits with no rate change before it asks anyway — for everything a new row does not
    /// announce: the board's settings, the tenant's subscription, midnight, a rate ageing out, a watcher that stopped.
    /// </summary>
    internal static readonly TimeSpan Fallback = TimeSpan.FromSeconds(5);

    /// <summary>What one stream carries: the question it asks every tick, and the TV it keeps present, if it is one.</summary>
    /// <param name="Name">How the stream names itself in the logs.</param>
    /// <param name="Query">Asked again on every tick, in a fresh scope.</param>
    /// <param name="TenantId">The tenant whose rows every question reads: the TV's, or the person's.</param>
    /// <param name="ScreenId">
    /// The TV whose <c>LastSeenAt</c> the stream stamps once a minute, or <c>null</c> for a person's board in
    /// the app — which is no screen, and must not mark a closed TV online while someone watches from a desk.
    /// </param>
    internal sealed record Source(string Name, IQuery<PriceScreenDto> Query, int TenantId, int? ScreenId)
    {
        public static Source Screen(int tenantId, int screenId) =>
            new($"price-screen {screenId}", new GetPriceScreenQuery(screenId), tenantId, screenId);

        public static Source Tenant(int tenantId, int userId) =>
            new($"live-prices user {userId}", new GetLivePricesQuery(), tenantId, ScreenId: null);
    }

    /// <summary>A stream's first board, and the rate feed's signal taken before it was asked — what <see cref="Run"/> waits on first.</summary>
    internal sealed record Opening(Result<PriceScreenDto> First, Task Changed);

    /// <summary>
    /// The stream's first board, asked before it opens so a refusal is still a real HTTP status — and asked
    /// in a scope of its own, as every tick is.
    /// </summary>
    /// <remarks>
    /// <para>Not through the request's own services: an SSE response holds the request's scope for as long as
    /// the stream runs — hours, on a TV — and with it everything the question resolved there: its DbContext,
    /// the rate snapshot and rate sheet it memoised.</para>
    ///
    /// <para><b>Subscribed before it asks.</b> A rate row that lands while the first board is read, the TV
    /// stamped present and the first frame flushed has then already fired the signal the loop waits on —
    /// taken only once the loop starts, it would leave that row to the five-second fallback.</para>
    /// </remarks>
    public static async Task<Opening> AskFirstAsync(
        IDataScopeRunner scopes,
        IRateFeed feed,
        Source source,
        CancellationToken ct
    )
    {
        var changed = feed.ChangedAsync(ct);

        return new Opening(await AskInTenantAsync(scopes, source, ct), changed);
    }

    /// <summary>
    /// Stamps a TV present in a scope of its own (<see cref="PriceScreenTouch"/>), so a locked screen row
    /// holds no lock a price query took out, and the stream's request keeps nothing the stamp resolved.
    /// </summary>
    public static Task<bool> TouchAsync(
        IDataScopeRunner scopes,
        int tenantId,
        int screenId,
        bool alreadyFailing,
        ILogger logger,
        CancellationToken ct
    ) =>
        scopes.InTenantAsync(
            tenantId,
            services =>
                PriceScreenTouch.BestEffortAsync(
                    services.GetRequiredService<ISender>(),
                    screenId,
                    alreadyFailing,
                    logger,
                    ct
                )
        );

    /// <summary>The source's question, in a scope of its own, in the source's tenant.</summary>
    private static Task<Result<PriceScreenDto>> AskInTenantAsync(
        IDataScopeRunner scopes,
        Source source,
        CancellationToken ct
    ) =>
        scopes.InTenantAsync(
            source.TenantId,
            services => services.GetRequiredService<ISender>().Send(source.Query, ct)
        );

    /// <summary>
    /// The stream itself, from the <see cref="Opening"/> <see cref="AskFirstAsync"/> returned: its first board,
    /// then the feed's signal taken before that board was read.
    /// </summary>
    public static async IAsyncEnumerable<SseItem<string>> Run(
        PriceScreenDto first,
        Task changed,
        Source source,
        IDataScopeRunner scopes,
        IRateFeed feed,
        TimeProvider time,
        JsonSerializerOptions json,
        ILogger logger,
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        // The client leaving ends the stream; so does the server going down (StreamShutdownMiddleware).
        var started = Stopwatch.GetTimestamp();
        LogOpened(logger, source.Name);

        try
        {
            yield return Board(first, json);

            var sent = first;
            var lastSentAt = time.GetUtcNow();
            var lastTouchAt = lastSentAt;
            var failing = false;
            var touchFailing = false;

            while (await WaitAsync(changed, time, ct))
            {
                // Resubscribed before this tick asks, so a change that lands while it asks is already waiting.
                // A fallback wake leaves the old signal still pending — resubscribing then would abandon
                // it as an unreleased waiter on the shared feed; only a fired signal needs a fresh one.
                if (changed.IsCompleted)
                    changed = feed.ChangedAsync(ct);

                var tick = await AskAsync(scopes, source, failing, logger, ct);

                if (tick is null)
                {
                    if (ct.IsCancellationRequested)
                        break;

                    // No answer, so nothing to vouch for: no ping, and the board's silence rule takes over.
                    failing = true;
                    continue;
                }

                failing = false;

                if (tick is { IsFailure: true } refused)
                {
                    yield return new SseItem<string>(refused.Error.Code, eventType: SseEventTypes.ScreenClosed);
                    break;
                }

                var answered = tick.Value;

                if (!SameBoard(answered, sent))
                {
                    yield return Board(answered, json);
                    sent = answered;
                    lastSentAt = time.GetUtcNow();
                }
                else if (time.GetUtcNow() - lastSentAt >= ServerSentEventStream.KeepAliveInterval)
                {
                    // The server's clock rides the ping, so a board whose own clock drifts keeps a true time.
                    yield return new SseItem<string>(
                        time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
                        eventType: SseEventTypes.Ping
                    );
                    lastSentAt = time.GetUtcNow();
                }

                // Presence is a TV's alone, best-effort, and never costs a board: the tick above has already
                // been answered — sent as a board, a ping, or neither if quiet and not yet due for one — before
                // this is even considered. lastTouchAt advances whether the write succeeds or fails, so a
                // failing stamp is retried a minute later, not on every following tick.
                if (
                    source.ScreenId is not { } screenId
                    || time.GetUtcNow() - lastTouchAt < PriceScreenPresence.TouchEvery
                )
                    continue;

                try
                {
                    touchFailing = !await TouchAsync(scopes, source.TenantId, screenId, touchFailing, logger, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    // Ending anyway — the next WaitAsync check closes the stream quietly.
                }
                finally
                {
                    lastTouchAt = time.GetUtcNow();
                }
            }
        }
        finally
        {
            LogClosed(logger, source.Name, Stopwatch.GetElapsedTime(started).TotalSeconds);
        }
    }

    /// <returns>
    /// <c>null</c> when the tick produced no answer — cancelled, or failed and logged: loudly the first
    /// time, quietly while <c>alreadyFailing</c>. Asks for the board only; presence is a separate,
    /// best-effort step the caller takes after a tick answers.
    /// </returns>
    private static async Task<Result<PriceScreenDto>?> AskAsync(
        IDataScopeRunner scopes,
        Source source,
        bool alreadyFailing,
        ILogger logger,
        CancellationToken ct
    )
    {
        try
        {
            return await AskInTenantAsync(scopes, source, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            if (alreadyFailing)
                LogTickFailedAgain(logger, ex, source.Name);
            else
                LogTickFailed(logger, ex, source.Name);

            return null;
        }
    }

    /// <returns><c>false</c> once the stream is cancelled — the loop's signal to end quietly.</returns>
    private static async Task<bool> WaitAsync(Task changed, TimeProvider time, CancellationToken ct)
    {
        using var fallback = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var delay = Task.Delay(Fallback, time, fallback.Token);

        await Task.WhenAny(changed, delay);
        await fallback.CancelAsync();

        return !ct.IsCancellationRequested;
    }

    private static SseItem<string> Board(PriceScreenDto board, JsonSerializerOptions json) =>
        new(JsonSerializer.Serialize(board, json), eventType: SseEventTypes.Board);

    /// <summary>
    /// The same board but for its clock — a tick whose only change is the time is no change. Compared as
    /// values, field by field and row by row, rather than serialized on every tick of every board.
    /// </summary>
    private static bool SameBoard(PriceScreenDto a, PriceScreenDto b) =>
        a with { ServerTime = default, Rows = b.Rows } == b with { ServerTime = default }
        && a.Rows.SequenceEqual(b.Rows);

    [LoggerMessage(LogLevel.Debug, "SSE connection opened: {Board}")]
    private static partial void LogOpened(ILogger logger, string board);

    [LoggerMessage(LogLevel.Debug, "SSE connection closed: {Board} (lasted {DurationSeconds:0.0} s)")]
    private static partial void LogClosed(ILogger logger, string board, double durationSeconds);

    [LoggerMessage(LogLevel.Warning, "Price board {Board} tick failed; the next tick tries again")]
    private static partial void LogTickFailed(ILogger logger, Exception exception, string board);

    [LoggerMessage(LogLevel.Debug, "Price board {Board} tick failed again")]
    private static partial void LogTickFailedAgain(ILogger logger, Exception exception, string board);
}
