using System.Diagnostics;
using System.Globalization;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.GetScreen;
using KuyumSmart.Application.PriceScreens.Touch;

namespace KuyumSmart.Api.Common;

/// <summary>A paired TV's live board: asked every tick, sent only when it changed.</summary>
/// <remarks>
/// <para><b>A tick, not a bus.</b> The prices come from a table an outside job writes every few
/// seconds, not from an event this process raises — so each open stream asks on its own clock, and the
/// answer is cached per shop for one tick, so ten TVs in a shop cost one price-up. Nothing is published
/// between processes: a second server would answer from the same database.</para>
///
/// <para><b>A fresh scope per tick.</b> The stream lives for hours; a DbContext must not. Each tick opens
/// its own scope. The request's <see cref="HttpContext"/> flows with the async call chain, so the scope
/// still sees the screen's principal, and the tenant filter narrows every query to its shop.</para>
///
/// <para><b>Silence means something.</b> A board is sent when it changes, and a <c>ping</c> when nothing
/// has been sent for thirty seconds — so a TV that hears nothing for a minute knows it is cut off, and
/// says "ask for a price" rather than showing a figure the market has left behind.</para>
///
/// <para><b>One bad tick is not a dead screen.</b> A tick that throws is logged and skipped; the next
/// one tries again. Only the screen's own answer — removed, or its shop paused — ends the stream, with a
/// <c>screen-closed</c> event that sends the TV back to its pairing code.</para>
/// </remarks>
internal static partial class PriceScreenStream
{
    internal static readonly TimeSpan Tick = TimeSpan.FromSeconds(3);
    internal static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(5);

    public static async IAsyncEnumerable<SseItem<string>> Run(
        PriceScreenDto first,
        int screenId,
        IServiceScopeFactory scopes,
        TimeProvider time,
        JsonSerializerOptions json,
        ILogger logger,
        CancellationToken stopping,
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        // The client leaving ends the stream; so does the server going down, or a deploy would wait on
        // every open TV until IIS's shutdown limit.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, stopping);
        ct = linked.Token;

        var started = Stopwatch.GetTimestamp();
        LogOpened(logger, screenId);

        try
        {
            yield return Board(first, json);

            var sentFingerprint = Fingerprint(first, json);
            var lastSentAt = time.GetUtcNow();
            var lastTouchAt = lastSentAt;

            while (await WaitAsync(Tick, time, ct))
            {
                var tick = await AskAsync(scopes, screenId, touch: time.GetUtcNow() - lastTouchAt >= TouchEvery, logger, ct);

                if (tick is null)
                {
                    if (ct.IsCancellationRequested)
                        break;
                }
                else if (tick.Value.Touched)
                {
                    lastTouchAt = time.GetUtcNow();
                }

                if (tick?.Result is { IsFailure: true } refused)
                {
                    yield return new SseItem<string>(refused.Error.Code, eventType: SseEventTypes.ScreenClosed);
                    break;
                }

                if (tick?.Result is { IsSuccess: true } answered)
                {
                    var fingerprint = Fingerprint(answered.Value, json);

                    if (fingerprint != sentFingerprint)
                    {
                        yield return Board(answered.Value, json);
                        sentFingerprint = fingerprint;
                        lastSentAt = time.GetUtcNow();
                        continue;
                    }
                }

                if (time.GetUtcNow() - lastSentAt >= KeepAlive)
                {
                    // The server's clock rides the ping, so a TV whose own clock drifts keeps a true time.
                    yield return new SseItem<string>(
                        time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
                        eventType: SseEventTypes.Ping
                    );
                    lastSentAt = time.GetUtcNow();
                }
            }
        }
        finally
        {
            LogClosed(logger, screenId, Stopwatch.GetElapsedTime(started).TotalSeconds);
        }
    }

    private readonly record struct TickResult(Result<PriceScreenDto> Result, bool Touched);

    /// <returns><c>null</c> when the tick produced no answer — cancelled, or failed and logged.</returns>
    private static async Task<TickResult?> AskAsync(
        IServiceScopeFactory scopes,
        int screenId,
        bool touch,
        ILogger logger,
        CancellationToken ct
    )
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();

            var result = await sender.Send(new GetPriceScreenQuery(screenId), ct);

            if (touch && result.IsSuccess)
                await sender.Send(new TouchPriceScreenCommand(screenId), ct);

            return new TickResult(result, touch && result.IsSuccess);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            LogTickFailed(logger, ex, screenId);
            return null;
        }
    }

    /// <returns><c>false</c> once the stream is cancelled — the loop's signal to end quietly.</returns>
    private static async Task<bool> WaitAsync(TimeSpan delay, TimeProvider time, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, time, ct);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static SseItem<string> Board(PriceScreenDto board, JsonSerializerOptions json) =>
        new(JsonSerializer.Serialize(board, json), eventType: SseEventTypes.Board);

    /// <summary>The board without its clock — a tick whose only change is the time is no change.</summary>
    private static string Fingerprint(PriceScreenDto board, JsonSerializerOptions json) =>
        JsonSerializer.Serialize(board with { ServerTime = default }, json);

    [LoggerMessage(LogLevel.Debug, "SSE connection opened: price-screen {ScreenId}")]
    private static partial void LogOpened(ILogger logger, int screenId);

    [LoggerMessage(LogLevel.Debug, "SSE connection closed: price-screen {ScreenId} (lasted {DurationSeconds:0.0} s)")]
    private static partial void LogClosed(ILogger logger, int screenId, double durationSeconds);

    [LoggerMessage(LogLevel.Warning, "Price screen {ScreenId} tick failed; the next tick tries again")]
    private static partial void LogTickFailed(ILogger logger, Exception exception, int screenId);
}
