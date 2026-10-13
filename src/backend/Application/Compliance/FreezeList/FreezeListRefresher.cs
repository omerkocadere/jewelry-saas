using System.Text.Json;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Keeps the platform's copy of the freeze list current: asks MASAK, stores a changed list whole, records failures.</summary>
/// <remarks>
/// <para><b>One ask at a time, platform-wide.</b> A process-wide gate: the counter's sales, the cards being saved and the
/// daily job all come through here, and a second caller finds the first one's answer instead of asking again —
/// MASAK drops connections asked back to back. One process serves the platform (IIS, in-process). Only an ask waits on
/// the gate: a caller that finds the copy fresh — nearly every sale — is answered from one read and queues behind nobody.</para>
/// <para><b>Asked at most once per <c>freshFor</c>, answered or not.</b> The window counts from the last <i>ask</i>, so
/// during an outage a sale waits for MASAK's timeout at most once per window, not on every fiş.</para>
/// <para><b>Never half a list.</b> An answer that is empty, malformed or much shorter than the last one is a failure, and
/// the list held stays. A changed list replaces every row in one transaction, with its version.</para>
/// </remarks>
public sealed partial class FreezeListRefresher(
    IApplicationDbContext context,
    IFreezeListSource source,
    TimeProvider timeProvider,
    IOptions<FreezeListOptions> options,
    ILogger<FreezeListRefresher> logger
)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<FreezeListFreshness> EnsureFreshAsync(TimeSpan freshFor, CancellationToken cancellationToken)
    {
        if (await FreshAsync(freshFor, cancellationToken) is { } fresh)
            return fresh;

        await Gate.WaitAsync(cancellationToken);
        try
        {
            // Read again behind the gate: whoever held it may have just asked, and their answer is this caller's too.
            if (await FreshAsync(freshFor, cancellationToken) is { } answered)
                return answered;

            var status = await StatusAsync(cancellationToken);
            var current = await CurrentVersionAsync(cancellationToken);
            var now = timeProvider.GetUtcNow();

            IReadOnlyList<FreezeListRecord> records;
            IReadOnlyList<FreezeListEntry> entries;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(options.Value.Timeout);
                records = await source.FetchAsync(timeout.Token);
                entries = FreezeListRecords.ToEntries(records);

                if (current is not null && entries.Count < current.EntryCount * options.Value.MinimumKeptShare)
                    throw new FreezeListFormatException(
                        $"MASAK returned {entries.Count} rows where the list held {current.EntryCount}."
                    );
            }
            catch (Exception exception)
                when (!cancellationToken.IsCancellationRequested
                    && exception
                        is HttpRequestException
                            or OperationCanceledException
                            or JsonException
                            or FreezeListFormatException
                )
            {
                return await RecordFailureAsync(status, current, now, exception, cancellationToken);
            }

            var hash = FreezeListContent.Hash(entries);
            if (current?.ContentHash == hash)
            {
                status.Confirm(now);
                await context.SaveChangesAsync(cancellationToken);
                return new(current.Id, false, false, now);
            }

            var stored = await context.ExecuteInTransactionAsync(
                ct => ReplaceAsync(records, hash, now, ct),
                cancellationToken
            );
            LogListChanged(logger, stored.Value, entries.Count);
            return new(stored.Value, true, false, now);
        }
        finally
        {
            Gate.Release();
        }
    }

    // Inside the transaction, and everything it touches read again: ExecuteInTransactionAsync clears the change
    // tracker before each attempt, so the status row read above would be detached here. The entries are built again
    // from the records for the same reason: a retried attempt adds the rows again, and fresh instances keep a failed
    // attempt's ids off them.
    private async Task<Result<int>> ReplaceAsync(
        IReadOnlyList<FreezeListRecord> records,
        string hash,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await context.FreezeListEntries.ExecuteDeleteAsync(cancellationToken);
        var fresh = FreezeListRecords.ToEntries(records);
        context.FreezeListEntries.AddRange(fresh);
        var version = FreezeListVersion.Of(fresh, hash, now);
        context.FreezeListVersions.Add(version);

        var status = await StatusAsync(cancellationToken);
        status.Confirm(now);

        await context.SaveChangesAsync(cancellationToken);
        return version.Id;
    }

    private async Task<FreezeListFreshness> RecordFailureAsync(
        FreezeListStatus status,
        FreezeListVersion? current,
        DateTimeOffset now,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        status.Fail(now, exception.GetType().Name + ": " + exception.Message.Truncate(900));
        await context.SaveChangesAsync(cancellationToken);

        if (status.ConsecutiveFailures >= options.Value.FailuresBeforeAlert)
            LogRefreshFailing(logger, exception, status.ConsecutiveFailures, status.LastConfirmedAt);
        else
            LogRefreshFailed(logger, exception, status.ConsecutiveFailures);

        return new(current?.Id, false, true, status.LastConfirmedAt);
    }

    /// <summary>The copy as it stands when somebody asked MASAK within <paramref name="freshFor"/>; null when an ask is
    /// due. One read, untracked: behind the gate it must see what the caller before wrote, not a row this context holds.</summary>
    private async Task<FreezeListFreshness?> FreshAsync(TimeSpan freshFor, CancellationToken cancellationToken)
    {
        if (freshFor <= TimeSpan.Zero)
            return null;

        var state = await context
            .FreezeListStatuses.AsNoTracking()
            .Where(s => s.Id == FreezeListStatus.SingletonId)
            .Select(s => new
            {
                s.LastAttemptAt,
                s.ConsecutiveFailures,
                s.LastConfirmedAt,
                VersionId = context.FreezeListVersions.Max(v => (int?)v.Id),
            })
            .SingleAsync(cancellationToken);

        return state.LastAttemptAt is { } asked && timeProvider.GetUtcNow() - asked < freshFor
            ? new(state.VersionId, false, state.ConsecutiveFailures > 0, state.LastConfirmedAt)
            : null;
    }

    private Task<FreezeListStatus> StatusAsync(CancellationToken cancellationToken) =>
        context.FreezeListStatuses.SingleAsync(s => s.Id == FreezeListStatus.SingletonId, cancellationToken);

    private Task<FreezeListVersion?> CurrentVersionAsync(CancellationToken cancellationToken) =>
        context.FreezeListVersions.AsNoTracking().OrderByDescending(v => v.Id).FirstOrDefaultAsync(cancellationToken);

    [LoggerMessage(LogLevel.Information, "Freeze list changed: version {VersionId}, {EntryCount} entries")]
    private static partial void LogListChanged(ILogger logger, int versionId, int entryCount);

    [LoggerMessage(LogLevel.Warning, "Freeze list refresh failed ({Failures} in a row)")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception, int failures);

    [LoggerMessage(
        LogLevel.Error,
        "Freeze list refresh failing: {Failures} in a row, list last confirmed {LastConfirmedAt}"
    )]
    private static partial void LogRefreshFailing(
        ILogger logger,
        Exception exception,
        int failures,
        DateTimeOffset? lastConfirmedAt
    );
}
