using System.Text.Json;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Compliance;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Keeps the platform's copy of the freeze list current: asks MASAK, stores a changed list whole, records failures.</summary>
/// <remarks>
/// <para><b>One ask at a time, platform-wide.</b> A process-wide gate: the counter's sales, the cards being saved and the
/// half-hourly job all come through here, and a second caller finds the first one's answer instead of asking again —
/// MASAK drops connections asked back to back. One process serves the platform (IIS, in-process).</para>
/// <para><b>Asked at most once per <c>freshFor</c>, answered or not.</b> The window counts from the last <i>ask</i>, so
/// during an outage a sale waits for MASAK's timeout at most once a minute, not on every fiş.</para>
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
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var status = await StatusAsync(cancellationToken);
            var current = await CurrentVersionAsync(cancellationToken);
            var now = timeProvider.GetUtcNow();

            if (freshFor > TimeSpan.Zero && status.LastAttemptAt is { } asked && now - asked < freshFor)
                return new(current?.Id, false, status.ConsecutiveFailures > 0, status.LastConfirmedAt);

            IReadOnlyList<FreezeListEntry> entries;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(options.Value.Timeout);
                entries = FreezeListRecords.ToEntries(await source.FetchAsync(timeout.Token));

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
                status.LastAttemptAt = now;
                status.LastConfirmedAt = now;
                status.ConsecutiveFailures = 0;
                status.LastError = null;
                await context.SaveChangesAsync(cancellationToken);
                return new(current.Id, false, false, now);
            }

            var stored = await context.ExecuteInTransactionAsync(
                ct => ReplaceAsync(entries, hash, now, ct),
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
    // tracker before each attempt, so the status row read above would be detached here.
    private async Task<Result<int>> ReplaceAsync(
        IReadOnlyList<FreezeListEntry> entries,
        string hash,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await context.FreezeListEntries.ExecuteDeleteAsync(cancellationToken);
        var fresh = entries.Select(Copy).ToList();
        context.FreezeListEntries.AddRange(fresh);
        var version = FreezeListVersion.Of(fresh, hash, now);
        context.FreezeListVersions.Add(version);

        var status = await StatusAsync(cancellationToken);
        status.LastAttemptAt = now;
        status.LastConfirmedAt = now;
        status.ConsecutiveFailures = 0;
        status.LastError = null;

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
        status.LastAttemptAt = now;
        status.ConsecutiveFailures++;
        status.LastError =
            exception.GetType().Name + ": " + exception.Message[..Math.Min(exception.Message.Length, 900)];
        await context.SaveChangesAsync(cancellationToken);

        if (status.ConsecutiveFailures >= options.Value.FailuresBeforeAlert)
            LogRefreshFailing(logger, exception, status.ConsecutiveFailures, status.LastConfirmedAt);
        else
            LogRefreshFailed(logger, exception, status.ConsecutiveFailures);

        return new(current?.Id, false, true, status.LastConfirmedAt);
    }

    private Task<FreezeListStatus> StatusAsync(CancellationToken cancellationToken) =>
        context.FreezeListStatuses.SingleAsync(s => s.Id == FreezeListStatus.SingletonId, cancellationToken);

    private Task<FreezeListVersion?> CurrentVersionAsync(CancellationToken cancellationToken) =>
        context.FreezeListVersions.AsNoTracking().OrderByDescending(v => v.Id).FirstOrDefaultAsync(cancellationToken);

    // A retried transaction adds the rows again; fresh instances keep a failed attempt's ids off them.
    private static FreezeListEntry Copy(FreezeListEntry e) =>
        new()
        {
            SourceNumber = e.SourceNumber,
            Section = e.Section,
            FullName = e.FullName,
            OtherNames = e.OtherNames,
            IdentityText = e.IdentityText,
            Nationality = e.Nationality,
            OtherNationality = e.OtherNationality,
            BirthDate = e.BirthDate,
            BirthPlace = e.BirthPlace,
            MotherName = e.MotherName,
            FatherName = e.FatherName,
            Organization = e.Organization,
            Decision = e.Decision,
        };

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
