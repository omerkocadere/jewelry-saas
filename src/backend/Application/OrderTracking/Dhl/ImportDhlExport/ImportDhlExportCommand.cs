using System.Globalization;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.ImportDhlExport;

/// <summary>
/// DHL's shipment export, uploaded: every parcel in it kept by its tracking number, tied to its order(s) by the first rule
/// that fits, or left waiting for a person — and the upload summed up.
/// </summary>
/// <remarks>
/// <para>The rules, first hit wins (the spec's "Tying a parcel to its order"): a parcel already tied updates every order
/// holding it; else the orders holding its tracking number take it; else an ikas parcel's web order, by the ikas order
/// number in its reference — waiting beside that order when it holds another parcel or another number; else the one
/// WhatsApp order that fits by name, province and door amount — one still open, or marked shipped or delivered by hand with no
/// number, DHL being the only authority (<see cref="DhlMatching.AutoMatch"/>); else it waits.</para>
/// <para>A parcel a person untied (<see cref="DhlWaitReason.UntiedByHand"/>) is passed by every rule that ties it by itself —
/// its tracking number on an order too, which ikas writes back onto the web order it was untied from: a wrong tie undone
/// stays undone until a person ties it.</para>
/// <para>A row shipped on or before the cutoff (<see cref="DhlExportOptions.LastRefusedShipDay"/>) touches nothing, not
/// even its parcel; it is only counted — an unreadable row too, when its ship day could be read. Rows are read in the
/// sheet's order, so a number the file carries twice is one parcel, the later row updating it — and the summary counts
/// parcels: that one once, as tied when this upload tied it.</para>
/// <para>One DHL write of the tenant at a time (<see cref="IDhlWriteLock"/>): an upload waits for a tie, an untie or
/// another upload to commit before it reads anything. Should two still meet — the lock is a courtesy of this code, not of
/// the table — the second's new parcels meet the first's at the unique tracking number, and it runs once more, reading
/// them as known.</para>
/// </remarks>
public sealed record ImportDhlExportCommand(Stream Content, string FileName) : ICommand<DhlUploadDto>, ITenantScoped;

internal sealed class ImportDhlExportCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IOptions<DhlExportOptions> options,
    IDhlWriteLock writeLock
) : ICommandHandler<ImportDhlExportCommand, DhlUploadDto>
{
    public async Task<Result<DhlUploadDto>> Handle(ImportDhlExportCommand request, CancellationToken cancellationToken)
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure<DhlUploadDto>(OrderTrackingErrors.DhlOff);

        // Read whole before anything is written: the stream is read once, and a replayed transaction reads the sheet.
        var read = DhlExportFile.Read(request.Content);
        if (read.IsFailure)
            return Result.Failure<DhlUploadDto>(read.Error);

        // The cutoff splits the file before anything is loaded: a row shipped on or before it is counted and touches
        // nothing, an unreadable one too when its ship day could be read.
        var cutoff = options.Value.LastRefusedShipDay;
        var file = new Sheet(
            request.FileName,
            [.. read.Value.Parcels.Where(p => p.ShippedOn > cutoff)],
            [.. read.Value.Unread.Where(u => !(u.ShippedOn <= cutoff))],
            read.Value.Parcels.Count(p => p.ShippedOn <= cutoff) + read.Value.Unread.Count(u => u.ShippedOn <= cutoff),
            cutoff,
            read.Value.Range
        );
        var now = timeProvider.GetUtcNow();

        Import? attempt = null;
        Result<DhlUpload> saved;
        try
        {
            saved = await ImportOnceAsync();
        }
        catch (DbUpdateException)
        {
            // WHICH DbUpdateException was it? Ask the database rather than the exception (as the inspiration promote
            // does — sniffing SQL error numbers would drag the provider into this layer). This attempt rolled back, so
            // a parcel it was about to make that is there now was saved by another upload of the same report, at the
            // same moment: the race IX_DhlParcels_TenantId_TrackingNumber closes. The import is idempotent — read the
            // parcels again and run once more. Anything else is a real write failure.
            var made = attempt?.Made ?? [];
            var lostTheRace =
                made.Count > 0
                && await context.DhlParcels.AnyAsync(
                    p => EF.Parameter(made).Contains(p.TrackingNumber),
                    CancellationToken.None
                );
            if (!lostTheRace)
                throw;

            saved = await ImportOnceAsync();
        }
        if (saved.IsFailure)
            return Result.Failure<DhlUploadDto>(saved.Error);

        return await DhlUploadDtos.ToDtoAsync(
            context,
            saved.Value,
            [.. file.Unread.Select(u => new DhlUnreadRowDto(u.RowNumber, u.TrackingNumber, u.Reason))],
            cancellationToken
        );

        // A fresh run for each attempt: the transaction helper clears the tracker before it, and replays it on a
        // transient fault.
        Task<Result<DhlUpload>> ImportOnceAsync() =>
            context.ExecuteInTransactionAsync(
                async ct =>
                {
                    // One DHL write of the tenant at a time, and the lock first: what the rules read below is then what
                    // the write before this one committed.
                    if (!await writeLock.TryTakeAsync(ct))
                        return Result.Failure<DhlUpload>(OrderTrackingErrors.DhlBusy);

                    attempt = new Import(context, options.Value.MatchWindowDays, now);
                    return await attempt.RunAsync(file, ct);
                },
                cancellationToken
            );
    }

    /// <summary>The report as the import takes it, split by the cutoff.</summary>
    /// <param name="Rows">The parcels' rows shipped after the cutoff, in the sheet's order.</param>
    /// <param name="Unread">The rows that could not be read and were not shipped on or before the cutoff.</param>
    /// <param name="Skipped">The rows shipped on or before the cutoff, read or not.</param>
    /// <param name="Range">The days the whole file covers, its rows before the cutoff included — the journal's.</param>
    private sealed record Sheet(
        string FileName,
        IReadOnlyList<DhlParcelData> Rows,
        IReadOnlyList<DhlUnreadRow> Unread,
        int Skipped,
        DateOnly Cutoff,
        DhlReportRange? Range
    );

    /// <summary>One run of the import inside its transaction: what it loaded, and what it has counted so far.</summary>
    private sealed class Import(IApplicationDbContext context, int windowDays, DateTimeOffset now)
    {
        /// <summary>The tracking numbers this run made a parcel of — what a lost race is told by.</summary>
        public List<string> Made { get; } = [];

        private Dictionary<string, DhlParcel> _parcels = [];

        /// <summary>Each parcel's orders, by parcel id — those holding it already, and those it ties to in this run.</summary>
        private readonly Dictionary<int, List<TrackedOrder>> _holders = [];

        private ILookup<string, TrackedOrder> _byTrackingNumber = Array.Empty<TrackedOrder>().ToLookup(o => "");

        /// <summary>The web orders by ikas order number; a number two orders share names neither.</summary>
        private Dictionary<string, TrackedOrder> _byIkasNumber = [];

        /// <summary>The WhatsApp orders a parcel may tie to by itself (open, or shipped by hand without a number); one leaves the list once it is tied.</summary>
        private readonly List<MatchCandidate> _candidates = [];

        private Dictionary<int, TrackedOrder> _candidateOrders = [];

        /// <summary>What became of each parcel by its last placement in this file: a number the file carries twice is one.</summary>
        private readonly Dictionary<int, Outcome> _outcomes = [];

        private enum Outcome
        {
            Tied,
            Updated,
            Waiting,
            Dismissed,
        }

        public async Task<Result<DhlUpload>> RunAsync(Sheet sheet, CancellationToken ct)
        {
            var rows = sheet.Rows;
            if (rows.Count > 0)
            {
                await LoadAsync(rows, ct);

                // A new parcel is saved first, for the id its orders hold it by — in the same transaction, so no one
                // sees it before it is tied or waiting.
                foreach (var row in rows)
                {
                    var key = KeyOf(row);
                    if (_parcels.ContainsKey(key))
                        continue;

                    var created = DhlParcel.From(row, now);
                    if (created.IsFailure)
                        return Result.Failure<DhlUpload>(created.Error);
                    context.DhlParcels.Add(created.Value);
                    _parcels[key] = created.Value;
                    Made.Add(key);
                }
                await context.SaveChangesAsync(ct);

                foreach (var row in rows)
                {
                    var parcel = _parcels[KeyOf(row)];
                    // The row a new parcel was made from changes nothing; a later row of the same number updates it.
                    var updated = parcel.Update(row, now);
                    if (updated.IsFailure)
                        return Result.Failure<DhlUpload>(updated.Error);
                    Place(parcel, row);
                }
            }

            var upload = DhlUpload.Record(
                sheet.FileName,
                CountOf(Outcome.Tied),
                CountOf(Outcome.Updated),
                CountOf(Outcome.Waiting),
                sheet.Skipped,
                [.. sheet.Unread.Select(u => u.TrackingNumber)],
                sheet.Cutoff,
                sheet.Range,
                CountOf(Outcome.Dismissed)
            );
            context.DhlUploads.Add(upload);
            await context.SaveChangesAsync(ct);
            return upload;
        }

        /// <summary>
        /// Everything the rules read, in one query each — never a query per row: the parcels of the file's numbers and
        /// the orders holding them, the orders holding those numbers, the web orders of its ikas numbers, and the
        /// candidate WhatsApp orders placed from the window before its first ship day to its last.
        /// </summary>
        private async Task LoadAsync(IReadOnlyList<DhlParcelData> rows, CancellationToken ct)
        {
            // One array parameter each, however many rows: the default, a parameter per value, stops at SQL Server's 2,100.
            var numbers = rows.Select(KeyOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            _parcels = await context
                .DhlParcels.Where(p => EF.Parameter(numbers).Contains(p.TrackingNumber))
                .ToDictionaryAsync(p => p.TrackingNumber, StringComparer.OrdinalIgnoreCase, ct);

            var parcelIds = _parcels.Values.Select(p => p.Id).ToList();
            if (parcelIds.Count > 0)
            {
                var holding = await context
                    .TrackedOrders.Where(o =>
                        o.DhlParcelId != null && EF.Parameter(parcelIds).Contains(o.DhlParcelId.Value)
                    )
                    .ToListAsync(ct);
                foreach (var order in holding)
                    HoldersOf(order.DhlParcelId!.Value).Add(order);
            }

            var withNumber = await context
                .TrackedOrders.Where(o => o.TrackingNumber != null && EF.Parameter(numbers).Contains(o.TrackingNumber))
                .ToListAsync(ct);
            _byTrackingNumber = withNumber.ToLookup(o => o.TrackingNumber!, StringComparer.OrdinalIgnoreCase);

            var ikasNumbers = rows.Select(r => DhlMatching.IkasOrderNumberOf(r.Reference))
                .OfType<int>()
                .Distinct()
                .Select(n => n.ToString(CultureInfo.InvariantCulture))
                .ToList();
            if (ikasNumbers.Count > 0)
            {
                var web = await context
                    .TrackedOrders.Where(o =>
                        o.Channel == OrderChannel.Web && EF.Parameter(ikasNumbers).Contains(o.ExternalOrderNumber!)
                    )
                    .ToListAsync(ct);
                _byIkasNumber = web.GroupBy(o => o.ExternalOrderNumber!, StringComparer.Ordinal)
                    .Where(g => g.Count() == 1)
                    .ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
            }

            // The window reaches back from the earliest ship day and up to the latest: each parcel's own window lies within.
            var from = rows.Min(r => r.ShippedOn).AddDays(-windowDays).AtTenantMidnight();
            var until = rows.Max(r => r.ShippedOn).AddDays(1).AtTenantMidnight();
            // Open, or shipped / delivered by hand with no number: DHL's parcel replaces what a person typed
            // (DhlMatching.MayTieAutomatically decides each candidate again).
            var candidates = await context
                .TrackedOrders.Where(o =>
                    o.Channel == OrderChannel.WhatsApp
                    && (
                        o.Status == TrackedOrderStatus.Open
                        || o.Status == TrackedOrderStatus.Shipped
                        || o.Status == TrackedOrderStatus.Delivered
                    )
                    && o.DhlParcelId == null
                    && o.TrackingNumber == null
                    && o.OrderedAt >= from
                    && o.OrderedAt < until
                )
                .ToListAsync(ct);
            _candidateOrders = candidates.ToDictionary(o => o.Id);
            _candidates.AddRange(candidates.Select(o => MatchCandidate.Of(o, o.OrderedAt.TenantDay())));
        }

        /// <summary>Ties the parcel to its order(s) by the first rule that fits, or leaves it waiting, and counts the row.</summary>
        private void Place(DhlParcel parcel, DhlParcelData row)
        {
            // 1. Already tied: every order holding it takes the row.
            if (HoldersOf(parcel.Id) is { Count: > 0 } holders)
            {
                var state = DhlParcelStates.Of(parcel);
                // Cannot fail: each holds this parcel, and the parcel has its number.
                foreach (var order in holders)
                    order.TakeDhlParcel(parcel.Id, state, now);
                parcel.Tied();
                Count(parcel, Outcome.Updated);
                return;
            }

            // A person took it off its order: no rule of the import ties it again, the tracking number on an order
            // included — ikas writes the number back onto the web order a person just untied it from. Only a person
            // ties it back. It waits as it was left.
            if (parcel.WaitReason == DhlWaitReason.UntiedByHand)
            {
                Count(parcel, Outcome.Waiting);
                return;
            }

            // A person set it aside ("Yok say"): every rule passes it by, as for an untie, and it stays set aside — its row
            // only brought it up to date. It is counted apart: it no longer waits for anyone.
            if (parcel.WaitReason == DhlWaitReason.Dismissed)
            {
                Count(parcel, Outcome.Dismissed);
                return;
            }

            // 2. The orders a person or ikas wrote its tracking number on.
            var numbered = _byTrackingNumber[parcel.TrackingNumber].Where(o => !o.HoldsDhlParcel).ToList();
            if (numbered.Count > 0)
            {
                Tie(parcel, numbered);
                return;
            }

            // 3. An ikas parcel: the web order its reference names, whatever its name, city or amount.
            if (
                DhlMatching.IkasOrderNumberOf(row.Reference) is { } ikasNumber
                && _byIkasNumber.TryGetValue(ikasNumber.ToString(CultureInfo.InvariantCulture), out var web)
            )
            {
                if (web.HoldsDhlParcel)
                    Wait(parcel, DhlWaitReason.OrderHasParcel, web.Id);
                else if (web.TrackingNumber is not null)
                    Wait(parcel, DhlWaitReason.OrderHasOtherNumber, web.Id);
                else
                    Tie(parcel, [web]);
                return;
            }

            // 4. The one WhatsApp order, open or shipped by hand without a number, that fits every rule.
            if (DhlMatching.AutoMatch(row, _candidates, windowDays) is { } orderId)
            {
                Tie(parcel, [_candidateOrders[orderId]]);
                return;
            }

            Wait(parcel, DhlWaitReason.NoOrder, null);
        }

        private void Tie(DhlParcel parcel, IReadOnlyList<TrackedOrder> orders)
        {
            var state = DhlParcelStates.Of(parcel);
            var holders = HoldersOf(parcel.Id);
            foreach (var order in orders)
            {
                // Each holds no parcel and the parcel has its number, so none is refused; one that were would not hold it.
                if (order.TakeDhlParcel(parcel.Id, state, now).IsFailure)
                    continue;
                holders.Add(order);
                _candidates.RemoveAll(c => c.OrderId == order.Id);
            }

            if (holders.Count == 0)
            {
                Wait(parcel, DhlWaitReason.NoOrder, null);
                return;
            }

            parcel.Tied();
            Count(parcel, Outcome.Tied);
        }

        private void Wait(DhlParcel parcel, DhlWaitReason reason, int? orderId)
        {
            parcel.Wait(reason, orderId);
            Count(parcel, Outcome.Waiting);
        }

        /// <summary>
        /// A parcel counts once, by its last placement — except that a parcel this upload tied stays tied when its later
        /// row only updates it: the upload tied it, the second row is the same box again.
        /// </summary>
        private void Count(DhlParcel parcel, Outcome outcome)
        {
            if (
                outcome == Outcome.Updated
                && _outcomes.TryGetValue(parcel.Id, out var before)
                && before == Outcome.Tied
            )
                return;
            _outcomes[parcel.Id] = outcome;
        }

        private int CountOf(Outcome outcome) => _outcomes.Values.Count(o => o == outcome);

        private List<TrackedOrder> HoldersOf(int parcelId)
        {
            if (!_holders.TryGetValue(parcelId, out var holders))
                _holders[parcelId] = holders = [];
            return holders;
        }

        /// <summary>The tracking number as the parcel keeps it.</summary>
        private static string KeyOf(DhlParcelData row) =>
            OrderText.Clean(row.TrackingNumber, DhlParcel.TrackingNumberMaxLength) ?? string.Empty;
    }
}
