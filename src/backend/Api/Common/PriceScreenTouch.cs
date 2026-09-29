using KuyumSmart.Application.PriceScreens.Touch;

namespace KuyumSmart.Api.Common;

/// <summary>The one place a TV's presence is stamped from — shared by the stream and both screen endpoints.</summary>
/// <remarks>
/// <b>Presence is best-effort and never costs a board.</b> A screen that can already be answered — the
/// price rows, or the board unchanged — must not lose that answer because <c>LastSeenAt</c> failed to
/// write: a lock on the screen row, a full transaction log, a downed replica. This stamps
/// <see cref="TouchPriceScreenCommand"/> and only logs on failure — loud on the first failure of a run,
/// quiet while it keeps failing, mirroring <c>PriceScreenStream</c>'s own tick logging. It does not catch
/// the caller's own cancellation: a request whose client left still cancels rather than racing to answer
/// late with a stale write, and a stream ending on shutdown still ends quietly — that distinction is each
/// caller's own to make, not this helper's.
/// </remarks>
internal static partial class PriceScreenTouch
{
    /// <returns><see langword="true"/> once the stamp writes; <see langword="false"/> once it is logged and given up on for this attempt.</returns>
    public static async Task<bool> BestEffortAsync(
        ISender sender,
        int screenId,
        bool alreadyFailing,
        ILogger logger,
        CancellationToken ct
    )
    {
        try
        {
            await sender.Send(new TouchPriceScreenCommand(screenId), ct);
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (alreadyFailing)
                LogTouchFailedAgain(logger, ex, screenId);
            else
                LogTouchFailed(logger, ex, screenId);

            return false;
        }
    }

    [LoggerMessage(LogLevel.Warning, "Price screen {ScreenId} presence touch failed; it is retried on the next stamp")]
    private static partial void LogTouchFailed(ILogger logger, Exception exception, int screenId);

    [LoggerMessage(LogLevel.Debug, "Price screen {ScreenId} presence touch failed again")]
    private static partial void LogTouchFailedAgain(ILogger logger, Exception exception, int screenId);
}
