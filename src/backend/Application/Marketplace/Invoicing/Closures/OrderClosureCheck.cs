using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Invoicing.Closures;

/// <summary>
/// One shop's look at what ikas cancelled or refunded since the last look: each such order of the shop's recorded on its
/// invoice (<see cref="Invoice.RecordClosure"/>), and the owner told once of every one whose invoice stands at PayFlex.
/// Run in the shop's turn of the automatic run (<see cref="InvoiceAutoIssueRun"/>), automatic invoicing on or off.
/// </summary>
/// <remarks>
/// <para><b>Only orders the shop holds an invoice row for</b> — one standing in its mode
/// (<see cref="InvoiceQueries.StandingIn"/>), the demo's and test's alongside the live. Every other order ikas reports is
/// passed over. A row is recorded whatever its status, because the order is ikas's to change at any time: a pending
/// invoice may yet be delivered, and an order marked invoiced elsewhere may be put back by an undo — which, its closure
/// missed, would ask for an invoice ikas refuses for good. Only one that stands at PayFlex — sent or issued — is warned of
/// (<see cref="Invoice.NeedsClosureWarning"/>), so a closure recorded while its invoice was pending is told in the turn
/// that finds it delivered, and one invoiced elsewhere is never told: nothing was issued from here to answer for.</para>
/// <para><b>A watermark of its own</b> (<see cref="InvoicingSettings.ClosuresCheckedUntil"/>), moved to the moment the
/// read began — whatever changes after it is the next look's — and only once everything read was recorded and told. The
/// first look starts at the shop's oldest such row: no invoice of the shop's is older, so no closure before it matters.
/// Each look reads <see cref="InvoiceAutoIssueRun.Overlap"/> further back, for ikas's clock and ours to disagree.</para>
/// <para><b>Nothing it meets stops anything.</b> Credentials missing or revoked, ikas not answering, a row the owner
/// changed between the read and the save: it says so in the log and leaves the watermark where it was, so the next turn
/// reads the same stretch again — hours of a server down are caught up in one look. It never tells the owner (there is
/// nothing for them to do about ikas being slow), and the issuing after it in the same turn goes on. A connection that
/// does not work it hands back to the run (<see cref="RunAsync"/>), which stops the shop over it as it does for its own
/// calls: asked again every turn, a revoked app only feeds the error rate at which ikas locks it out. A shop so stopped,
/// or one whose ikas did not answer earlier in the turn, is not asked at all; connecting again lifts the stop. Warnings
/// already due go out all the same — a closure recorded earlier whose invoice has since been delivered needs nothing
/// from ikas — so ikas down never holds back what the owner has to hear.</para>
/// <para><b>Told once for each closure.</b> The mark that the owner was told is saved in the same save as the
/// notification, so a turn that dies between the two neither loses the warning nor repeats it. A different closure seen
/// later — a partial refund become whole — clears the mark (<see cref="Invoice.RecordClosure"/>), and the owner is told
/// again.</para>
/// </remarks>
public sealed class OrderClosureCheck(
    IApplicationDbContext context,
    IIkasClient ikas,
    IkasCredentialsReader credentials,
    InvoicingNotifier notifier,
    TimeProvider timeProvider,
    ILogger<OrderClosureCheck> logger
)
{
    /// <summary>
    /// The order invoices a closure is watched for in <paramref name="mode"/>: an ikas order's, standing in that mode. The
    /// one definition, for the dispatcher's list of shops and for the look itself.
    /// </summary>
    internal static IQueryable<Invoice> Watched(IQueryable<Invoice> invoices, InvoicingMode mode) =>
        invoices.Where(i => i.Channel == MarketplaceChannel.Ikas && i.ExternalOrderId != null).StandingIn(mode);

    /// <summary>The shop's look. <paramref name="settings"/> are as the turn read them, untracked.</summary>
    /// <param name="askIkas">False when ikas did not answer earlier in the turn: asked again at once, it would not now.</param>
    /// <returns>What ikas or the shop's credentials answered when the look could not be taken, for the run to weigh.</returns>
    public async Task<Error?> RunAsync(
        int tenantId,
        InvoicingSettings settings,
        bool askIkas,
        CancellationToken cancellationToken
    )
    {
        var look = askIkas && settings.AutoIssueHalt != AutoIssueHalt.IkasConnection
            ? await LookAsync(tenantId, settings, cancellationToken)
            : Result.Success<DateTimeOffset?>(null);

        // Whatever became of the look: a warning already due — a closure recorded while its invoice was pending, the
        // invoice delivered since — needs nothing from ikas, and waits for ikas to answer no longer.
        await WarnAsync(tenantId, settings.Mode, cancellationToken);

        if (look.IsFailure)
            return look.Error;
        if (look.Value is { } startedAt)
            await AdvanceAsync(tenantId, startedAt, cancellationToken);

        return null;
    }

    /// <summary>Reads from ikas what closed since the last look and records it on the shop's watched rows.</summary>
    /// <returns>
    /// When the read began — what the watermark moves to — or null when there was nothing to look for or what was read
    /// could not all be recorded; the error when ikas or the shop's credentials did not let it read.
    /// </returns>
    private async Task<Result<DateTimeOffset?>> LookAsync(
        int tenantId,
        InvoicingSettings settings,
        CancellationToken cancellationToken
    )
    {
        var watched = Watched(
            context.Invoices.IgnoreQueryFilters([QueryFilters.Tenant]).Where(i => i.TenantId == tenantId),
            settings.Mode
        );
        if (await StartAsync(settings, watched, cancellationToken) is not { } from)
            return Result.Success<DateTimeOffset?>(null);

        var account = await credentials.ReadAsync(tenantId, cancellationToken);
        if (account.IsFailure)
        {
            logger.LogWarning("Closure check skipped for shop {TenantId}: {Error}", tenantId, account.Error.Code);
            return Result.Failure<DateTimeOffset?>(account.Error);
        }

        // Taken before the read: whatever ikas changes after this moment is the next look's.
        var startedAt = timeProvider.GetUtcNow();
        var changed = await ikas.ListOrdersChangedSinceAsync(
            account.Value,
            from - InvoiceAutoIssueRun.Overlap,
            cancellationToken
        );
        if (changed.IsFailure)
        {
            logger.LogWarning("Closure check stopped for shop {TenantId}: {Error}", tenantId, changed.Error.Code);
            return Result.Failure<DateTimeOffset?>(changed.Error);
        }

        var recorded = await RecordAsync(tenantId, watched, changed.Value, startedAt, cancellationToken);
        return Result.Success<DateTimeOffset?>(recorded ? startedAt : null);
    }

    /// <summary>
    /// Where this look reads from: the last look's watermark, or — the first time — the shop's oldest watched row. Null
    /// when the shop has no watched row: there is nothing a closure could be news to.
    /// </summary>
    private static async Task<DateTimeOffset?> StartAsync(
        InvoicingSettings settings,
        IQueryable<Invoice> watched,
        CancellationToken cancellationToken
    )
    {
        if (settings.ClosuresCheckedUntil is { } checkedUntil)
            return await watched.AnyAsync(cancellationToken) ? checkedUntil : null;

        return await watched.MinAsync(i => (DateTimeOffset?)i.Created, cancellationToken);
    }

    /// <summary>Records each closure ikas shows on the watched rows of its order.</summary>
    /// <returns>False when a row changed meanwhile and nothing was recorded: the next look reads the same stretch.</returns>
    private async Task<bool> RecordAsync(
        int tenantId,
        IQueryable<Invoice> watched,
        IReadOnlyList<IkasOrderClosureSnapshot> changed,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        // Each order comes once, as last read; one changed after the read began is read again next turn.
        var closures = changed
            .Select(order => (order.Id, Closure: OrderClosureRules.Of(order)))
            .Where(order => order.Closure is not null)
            .ToDictionary(order => order.Id, order => order.Closure!.Value, StringComparer.Ordinal);
        if (closures.Count == 0)
            return true;

        // One array parameter however many: a first look reads every order since the shop's oldest invoice, and the
        // default — a parameter for each id — stops at SQL Server's 2,100.
        var ids = closures.Keys.ToList();
        var rows = await watched
            .Where(i => EF.Parameter(ids).Contains(i.ExternalOrderId!))
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
            row.RecordClosure(closures[row.ExternalOrderId!], now);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            LetGo(tenantId);
            return false;
        }
    }

    /// <summary>
    /// Tells the owner of every closure of the shop's not told yet whose invoice stands — this look's, and one recorded
    /// earlier while its invoice was still pending that has since been delivered.
    /// </summary>
    private async Task WarnAsync(int tenantId, InvoicingMode mode, CancellationToken cancellationToken)
    {
        // One row for each order, chosen among all the shop's before narrowing: an order invoiced in test and later for
        // real tells of its real invoice alone, even once that one was told. Then those still in the closure tab and not
        // told yet — which Invoice.NeedsClosureWarning says of each.
        var untold = await context
            .Invoices.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(i => i.TenantId == tenantId)
            .OnePerSaleIn(mode)
            .InClosureTab()
            .Where(i => i.ClosureNotifiedAt == null)
            .OrderBy(i => i.Id)
            .ToListAsync(cancellationToken);

        foreach (var invoice in untold)
        {
            // Marked first: the notifier's save carries the mark with the notification, one transaction for the two.
            // A shop with no owner account writes no notification and saves nothing; the mark goes with the turn's next
            // save, or is set again by the next turn — told to no one either way.
            invoice.MarkClosureNotified(timeProvider.GetUtcNow());
            try
            {
                await notifier.OrderClosedAsync(tenantId, invoice, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // The owner changed the row meanwhile — handled the closure, or the invoice was refused on its way:
                // neither the mark nor the notification was saved, and the next turn asks again of the row as it is.
                LetGo(tenantId);
                return;
            }
        }
    }

    /// <summary>
    /// Lets go of what a save refused because a row changed meanwhile: left tracked, the turn's next save — the issuing's
    /// — would try it again and be refused the same way.
    /// </summary>
    private void LetGo(int tenantId)
    {
        context.ChangeTracker.Clear();
        logger.LogInformation("Closure check of shop {TenantId} met a row changed meanwhile; read again next turn", tenantId);
    }

    /// <summary>
    /// Moves the watermark on a fresh read of the settings — the owner may have changed them meanwhile — and lets the row
    /// go again: tracked, it is what the turn's later reads of the settings would hand back, as it was now.
    /// </summary>
    private async Task AdvanceAsync(int tenantId, DateTimeOffset checkedUntil, CancellationToken cancellationToken)
    {
        var settings = await context.InvoicingSettings.OfShop(tenantId).FirstOrDefaultAsync(cancellationToken);
        settings?.AdvanceClosureCheck(checkedUntil);
        await context.SaveChangesAsync(cancellationToken);

        if (settings is not null)
            context.Entry(settings).State = EntityState.Detached;
    }
}
