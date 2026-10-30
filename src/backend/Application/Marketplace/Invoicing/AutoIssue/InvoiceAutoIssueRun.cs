using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Closures;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Marketplace.Invoicing.AutoIssue;

/// <summary>
/// One tenant's turn of the automatic run: its unsettled invoices asked after, its orders ikas cancelled or refunded
/// noticed (<see cref="OrderClosureCheck"/>), then its newly paid orders invoiced, one at a time. The job runs it under
/// the tenant's own lock, so no tenant is ever in two turns at once.
/// </summary>
/// <remarks>
/// <para><b>Which orders.</b> Paid in ikas and changed since the tenant's checkpoint
/// (<see cref="InvoicingSettings.AutoIssueCheckedUntil"/>, less <see cref="Overlap"/>) — a payment taken late changes its
/// order, so one paid at the door is found the turn after; placed from when automatic invoicing was switched on, or
/// the day the owner chose then (<see cref="InvoicingSettings.AutoIssueSince"/>) — never one before, which may have been
/// invoiced in another program; not cancelled whole, not invoiced in ikas, and never tried
/// by us in this mode — one closed in part is read too, to be recorded as such
/// (<see cref="OrderInvoiceDraft.IsReadByTheRun"/>). A refused order is not tried again: the owner retries it once its
/// data is fixed — unless the refusal
/// blamed the account (<see cref="PayFlexCodes.AccountFault"/>), which halts the tenant, and the order goes again once the
/// owner has fixed it.</para>
/// <para><b>The checkpoint moves only when a turn got through everything it found.</b> A turn stopped halfway — PayFlex
/// or ikas not answering, the server going down — leaves it where it was; the next reads the same orders and skips those
/// already claimed. Nothing is lost and nothing is invoiced twice.</para>
/// <para><b>Each order under the settings as they are now.</b> A turn can run for minutes; the owner switching the run
/// off or moving the tenant to another mode meanwhile ends it before the next order. An account changed meanwhile is simply
/// the one the next order is sent with.</para>
/// <para><b>What happens when something goes wrong.</b> No answer, from PayFlex or ikas, stops the turn's issuing quietly
/// — the next one tries again, one call later rather than one per order. A refusal that is the order's own marks that order
/// and goes on. An account, a connection or settings that cannot work stop the tenant's run
/// (<see cref="InvoicingSettings.AutoIssueHalt"/>) until the owner saves something — whether it was an order being
/// invoiced or a delivered invoice being recorded in ikas that found it — and an owner whose run is on is told once.
/// Retrying a revoked ikas app every turn would only feed the error rate at which ikas locks the app out, so nothing is
/// recorded in ikas for a tenant halted over its connection until it is connected again. An order that cannot be
/// invoiced here — another currency, nothing to invoice, part of it cancelled or refunded in ikas — is recorded as
/// such, and the owner is told; so is an invoice PayFlex accepted and then refused on its way, at GİB or by the buyer.
/// An order ikas cancelled or refunded whole needs no invoice anywhere, and is passed over.</para>
/// <para><b>Unsettled invoices are asked after longest-unasked first</b> (<see cref="Invoice.CheckedAt"/>), every
/// turn for a day and hourly after: one that never settles — an order deleted in ikas, an account since removed — can
/// neither crowd the rest out of a turn nor be asked about every five minutes for ever.</para>
/// <para><b>Whose tenant.</b> A turn runs in the tenant's own scope, opened by the job: the tenant filter narrows every
/// read to the tenant, and the save stamps every new row with it. The tenant is still named where a call needs it: its
/// settings, read through the door the platform admin shares (<see cref="InvoicingSettingsService"/>), where the name
/// has to match the filter's tenant; its subscription's status, cached under its id; a secret sealed for it; the
/// invoice claimed for one of its orders; the log. Its owner's notice names none: it goes to the scope's tenant. Only the list of tenants (<see cref="TenantsAsync"/>)
/// reads across tenants, in the platform's scope. A tenant whose plan has no online orders, or whose subscription does
/// not let it act, has nothing new invoiced — the middleware that checks a request never sees this run — but what it
/// already sent PayFlex is still asked after and recorded: those invoices exist, whatever became of its plan. A deleted
/// tenant has no turn at all; its settings went with it.</para>
/// <para><b>Closures are every tenant's, not only the automatic run's.</b> An invoice made by hand stands at GİB as much as
/// one made here, so the closure check runs whether automatic invoicing is on or off — needing only the online orders in
/// the plan — and nothing it meets ends the turn but an ikas connection that does not work, which stops the tenant as
/// the settling's and the issuing's own calls do. Nor does the settling before it stop it: PayFlex not answering ends
/// only the issuing.</para>
/// </remarks>
public sealed class InvoiceAutoIssueRun(
    IApplicationDbContext context,
    InvoiceIssuer issuer,
    InvoicingSettingsService invoicingSettings,
    OrderInvoiceIssuer orders,
    IkasCredentialsReader credentialsReader,
    IIkasClient ikas,
    ISubscriptionStatusService subscriptions,
    InvoicingNotifier notifier,
    OrderClosureCheck closures,
    TimeProvider timeProvider,
    ILogger<InvoiceAutoIssueRun> logger
)
{
    /// <summary>How far before its checkpoint a turn reads again — room for ikas's clock and ours to disagree.</summary>
    public static readonly TimeSpan Overlap = TimeSpan.FromMinutes(5);

    /// <summary>How many unsettled invoices one tenant's turn asks after.</summary>
    private const int SettleBatchSize = 50;

    /// <summary>Asked again every turn: a little under the run's own interval, so a turn that starts early still asks.</summary>
    private static readonly TimeSpan AskEveryTurn = InvoicingSettings.AutoIssueEvery - TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long an invoice is asked after every turn. PayFlex settles nearly all within minutes; one still open a day on
    /// waits on something slow — a buyer's reply, an order gone from ikas — and is asked hourly.
    /// </summary>
    private static readonly TimeSpan AskEveryTurnFor = TimeSpan.FromDays(1);

    private static readonly TimeSpan AskHourly = TimeSpan.FromHours(1);

    /// <summary>What a turn does with an order it could not invoice.</summary>
    private enum Next
    {
        /// <summary>Nothing to do for it — on to the next order.</summary>
        Skip,

        /// <summary>It cannot be invoiced here: recorded, the owner told, on to the next.</summary>
        RecordUnissuable,

        /// <summary>PayFlex refused it for good: already marked, the owner told, on to the next.</summary>
        TellRefused,

        /// <summary>No answer, or something the owner has to fix: the turn ends (<see cref="StopForAsync"/>).</summary>
        Stop,
    }

    /// <summary>
    /// The tenants the run has work for: automatic invoicing on and not halted, an unsettled invoice due a question, or an
    /// order invoice ikas may yet cancel or refund. A halted tenant waits for its owner; its turn would only settle and
    /// check closures, which the other two lists already bring it for. Read across tenants: the dispatcher asks in the
    /// platform's scope.
    /// </summary>
    public async Task<IReadOnlyList<int>> TenantsAsync(CancellationToken cancellationToken)
    {
        var tenants = context.InvoicingSettings.AcrossTenants();
        var invoices = context.Invoices.AcrossTenants();
        var automatic = await tenants
            .Where(s => s.AutoIssueEnabled && s.AutoIssueHalt == null)
            .Select(s => s.TenantId)
            .ToListAsync(cancellationToken);

        // Only a tenant with settings has a turn to take (RunAsync). A deleted tenant's settings go with it while its invoices
        // stay; sent for on their account, it would be dispatched every five minutes for ever, to do nothing.
        var withSettings = tenants.Select(s => s.TenantId);
        var unsettled = await Due(Unsettled(invoices), timeProvider.GetUtcNow(), issuer.ArrivalGrace)
            .Select(i => i.TenantId)
            .Where(tenantId => withSettings.Contains(tenantId))
            .Distinct()
            .ToListAsync(cancellationToken);

        return
        [
            .. automatic
                .Union(unsettled)
                .Union(await WatchingClosuresAsync(tenants, invoices, cancellationToken))
                .Order(),
        ];
    }

    /// <summary>
    /// The tenants the closure check has something to watch for (<see cref="OrderClosureCheck.Watched"/>) — automatic
    /// invoicing on or off — an ikas connection to ask, and the online orders in their plan, without which the turn
    /// skips the check (<see cref="RunAsync"/>) and would only take a slot every five minutes. A tenant halted over
    /// that connection is left out: asked again, a revoked app only feeds the error rate at which ikas locks it out,
    /// and connecting again lifts the halt.
    /// </summary>
    /// <remarks>
    /// Mode by mode, because a row is watched as it stands in its own tenant's mode — the one rule
    /// (<see cref="InvoiceQueries.StandingIn"/>) taking that mode as a value, not a column. Each a semi-join from the
    /// tenants: it stops at a tenant's first such row rather than reading every order invoice there is, every five
    /// minutes.
    /// </remarks>
    private async Task<List<int>> WatchingClosuresAsync(
        IQueryable<InvoicingSettings> tenants,
        IQueryable<Invoice> invoices,
        CancellationToken cancellationToken
    )
    {
        var connected = context
            .MarketplaceConnections.AcrossTenants()
            .Where(c => c.Channel == MarketplaceChannel.Ikas)
            .Select(c => c.TenantId);

        // A tenant's modules are its plan's (Subscription.GetEffectiveModules — VIP lifts the access level, never the
        // plan), so they are read here as the column they are, in the same query, rather than asked tenant by tenant. A tenant
        // with no subscription has no modules.
        var withOnlineOrders = context
            .Subscriptions.AcrossTenants()
            .Where(s => (s.Plan!.EnabledModules & TenantModules.Marketplace) == TenantModules.Marketplace)
            .Select(s => s.TenantId);

        var watching = new List<int>();
        foreach (var mode in Enum.GetValues<InvoicingMode>())
        {
            var watched = OrderClosureCheck.Watched(invoices, mode);
            watching.AddRange(
                await tenants
                    .Where(s =>
                        s.Mode == mode
                        && s.AutoIssueHalt != AutoIssueHalt.IkasConnection
                        && connected.Contains(s.TenantId)
                        && withOnlineOrders.Contains(s.TenantId)
                        && watched.Any(i => i.TenantId == s.TenantId)
                    )
                    .Select(s => s.TenantId)
                    .ToListAsync(cancellationToken)
            );
        }

        return watching;
    }

    /// <summary>
    /// The tenant's turn, in <paramref name="tenantId"/>'s own scope. A tenant's own trouble ends its turn, never the
    /// job.
    /// </summary>
    public async Task RunAsync(int tenantId, CancellationToken cancellationToken)
    {
        var settings = await invoicingSettings.FindAsync(tenantId, cancellationToken);
        if (settings is null)
            return;

        var settled = await SettleAsync(tenantId, settings, cancellationToken);

        // The settling stopped — PayFlex not answering, or the tenant halted over something of its own: read again, so
        // a halt over the ikas connection it just found keeps the closure check from asking a revoked app once more.
        if (!settled && await invoicingSettings.FindAsync(tenantId, cancellationToken) is { } current)
            settings = current;

        // After the settling, so an invoice just found delivered is warned of in this turn; whatever the settling met,
        // because it asks ikas alone while the settling asks PayFlex; before the issuing, which only a tenant that switched
        // it on has, while every tenant with an invoice standing has to hear of its order closing.
        // A plan without the online orders has nothing of ikas's to watch, nor to invoice.
        var subscription = await subscriptions.GetStatusAsync(tenantId, cancellationToken);
        if (!subscription.EffectiveModules().Contains(TenantModules.Marketplace))
            return;

        // A connection the check found not working stops the tenant, as one the issuing finds does: a manual tenant has
        // no other call to find it, and would be asked every turn for ever.
        var unanswered = await closures.RunAsync(tenantId, settings, cancellationToken);
        if (unanswered is not null && HaltFor(unanswered) is { } halt)
        {
            await HaltAsync(tenantId, halt, cancellationToken);
            return;
        }

        // PayFlex not answering the questions will not answer the sends either.
        if (!settled)
            return;
        if (settings is not { AutoIssueEnabled: true, AutoIssueSince: { } since, AutoIssueHalt: null })
            return;
        if (!MayAct(tenantId, settings, subscription))
            return;

        await IssueAsync(tenantId, settings, since, cancellationToken);
    }

    /// <summary>Invoices the tenant's newly paid orders, oldest first, and moves the checkpoint if it got through them all.</summary>
    private async Task IssueAsync(
        int tenantId,
        InvoicingSettings settings,
        DateTimeOffset since,
        CancellationToken cancellationToken
    )
    {
        var credentials = await credentialsReader.ReadAsync(tenantId, cancellationToken);
        if (credentials.IsFailure)
        {
            await StopForAsync(tenantId, credentials.Error, cancellationToken);
            return;
        }

        // Read before anything is invoiced: whatever changes after this moment is the next turn's.
        var startedAt = timeProvider.GetUtcNow();
        var changed = await ikas.ListPaidOrdersChangedSinceAsync(
            credentials.Value,
            (settings.AutoIssueCheckedUntil ?? since) - Overlap,
            cancellationToken
        );
        if (changed.IsFailure)
        {
            await StopForAsync(tenantId, changed.Error, cancellationToken);
            return;
        }

        foreach (var orderId in await CandidatesAsync(settings.Mode, since, changed.Value, cancellationToken))
        {
            // The settings as they are now: switched off, moved to another mode or switched off and on again since the
            // turn began, the turn ends here; a changed account is the one each order is sent with.
            var current = await invoicingSettings.FindAsync(tenantId, cancellationToken);
            if (
                current is not { AutoIssueEnabled: true, AutoIssueHalt: null }
                || current.Mode != settings.Mode
                || current.AutoIssueSwitchedOnAt != settings.AutoIssueSwitchedOnAt
            )
                return;

            var order = await ikas.GetInvoiceSourceAsync(credentials.Value, orderId, cancellationToken);
            if (order.IsFailure)
            {
                if (order.Error == MarketplaceErrors.OrderNotFound)
                    continue;

                await StopForAsync(tenantId, order.Error, cancellationToken);
                return;
            }

            var issued = await orders.IssueAsync(
                tenantId,
                current,
                order.Value,
                InvoiceOrigin.Automatic,
                laborSharePercent: null,
                cancellationToken
            );
            if (issued.IsSuccess)
            {
                // Sent, and PayFlex took no stand on it: what it is doing with the rest is no clearer. Asked next turn.
                if (issued.Value.Status == InvoiceStatus.Pending)
                    return;

                continue;
            }

            switch (NextAfter(issued.Error))
            {
                case Next.RecordUnissuable:
                    if (
                        await orders.RecordUnissuableAsync(
                            tenantId,
                            settings.Mode,
                            order.Value,
                            InvoiceOrigin.Automatic,
                            issued.Error,
                            cancellationToken
                        ) is
                        { } unissuable
                    )
                        await notifier.NotInvoicedAsync(unissuable, cancellationToken);
                    break;
                case Next.TellRefused:
                    if (await orders.FindAsync(orderId, settings.Mode, cancellationToken) is { } refused)
                        await notifier.NotInvoicedAsync(refused, cancellationToken);
                    break;
                case Next.Stop:
                    await StopForAsync(tenantId, issued.Error, cancellationToken);
                    return;
            }
        }

        await ChangeSettingsAsync(s => s.AdvanceAutoIssue(startedAt), cancellationToken);
    }

    /// <summary>
    /// The orders of <paramref name="changed"/> the run would invoice, oldest first: placed after
    /// <paramref name="since"/>, read by the run (<see cref="OrderInvoiceDraft.IsReadByTheRun"/> — paid, or closed in part
    /// and to be recorded as such), nothing in ikas, and never tried by us in this mode nor really invoiced in another
    /// (<see cref="InvoiceQueries"/>) — save one refused for the account's sake, not its own, which goes again now that the
    /// run does.
    /// </summary>
    private async Task<IReadOnlyList<string>> CandidatesAsync(
        InvoicingMode mode,
        DateTimeOffset since,
        IReadOnlyList<IkasOrderChange> changed,
        CancellationToken cancellationToken
    )
    {
        var open = changed
            .Where(o => o.OrderedAt >= since && o.InvoiceCount == 0 && OrderInvoiceDraft.IsReadByTheRun(o))
            .ToList();
        if (open.Count == 0)
            return [];

        var ids = open.Select(o => o.Id).ToList();
        var accountFault = PayFlexCodes.AccountFault.ToList();
        var tried = await context
            .Invoices.Where(i => i.Channel == MarketplaceChannel.Ikas && ids.Contains(i.ExternalOrderId!))
            .StandingIn(mode)
            .Where(i =>
                !(i.Status == InvoiceStatus.Failed && i.ErrorCode != null && accountFault.Contains(i.ErrorCode))
            )
            .Select(i => i.ExternalOrderId!)
            .ToListAsync(cancellationToken);

        return [.. open.Where(o => !tried.Contains(o.Id)).OrderBy(o => o.OrderedAt).Select(o => o.Id)];
    }

    /// <summary>
    /// Asks after the tenant's unsettled invoices due a question, longest-unasked first — and records delivered live
    /// ones in ikas. One refused on its way is the owner's to hear of, as one refused at the send is — unless the
    /// refusal blamed the account (<see cref="PayFlexCodes.AccountFault"/>): that halts the tenant, as at the send.
    /// </summary>
    /// <returns>
    /// False when the turn issues nothing more: PayFlex or ikas did not answer, or the tenant's account or ikas connection
    /// does not work — none of its invoices would fare better.
    /// </returns>
    private async Task<bool> SettleAsync(int tenantId, InvoicingSettings settings, CancellationToken cancellationToken)
    {
        var due = await Due(Unsettled(context.Invoices), timeProvider.GetUtcNow(), issuer.ArrivalGrace)
            .OrderBy(i => i.CheckedAt)
            .ThenBy(i => i.Id)
            .Take(SettleBatchSize)
            .Select(i => new { i.Id, i.Status })
            .ToListAsync(cancellationToken);

        foreach (var invoice in due)
        {
            var refreshed = await issuer.RefreshAsync(tenantId, settings, invoice.Id, cancellationToken);
            if (refreshed.IsFailure)
            {
                if (refreshed.Error == InvoicingErrors.PayFlexUnavailable)
                    return false;

                logger.LogInformation(
                    "Could not settle invoice {InvoiceId} of tenant {TenantId}: {Error}",
                    invoice.Id,
                    tenantId,
                    refreshed.Error.Code
                );
                continue;
            }

            var (current, channelError) = refreshed.Value;
            if (invoice.Status is InvoiceStatus.Pending or InvoiceStatus.Sent && current.Status == InvoiceStatus.Failed)
            {
                // Refused for the account on its way — the sender unit may not send it: the tenant stops as for one
                // refused at the send, and the order goes again once the account is fixed, so it is not told as lost.
                if (current.ErrorCode is { } code && PayFlexCodes.AccountFault.Contains(code))
                {
                    await HaltAsync(tenantId, AutoIssueHalt.PayFlexAccount, cancellationToken);
                    return false;
                }

                await notifier.NotInvoicedAsync(current, cancellationToken);
            }

            // Not recorded in ikas over something of the tenant's rather than the invoice's: the next invoice would
            // only be refused the same way, and a refused call counts toward the rate at which ikas locks the app out.
            if (channelError is not null && (HaltFor(channelError) is not null || NoAnswer.Contains(channelError.Code)))
            {
                await StopForAsync(tenantId, channelError, cancellationToken);
                return false;
            }

            // ikas refused the write itself — most likely the tenant's app, not allowed to change orders, and then it
            // refuses every invoice. Settling ends here rather than feed the lockout rate; the turn still issues, for the
            // buyer is owed the invoice whatever ikas shows, and the rest are asked next turn, longest-unasked first.
            if (channelError == MarketplaceErrors.RequestRejected)
                return true;
        }

        return true;
    }

    /// <summary>Ends the turn over <paramref name="error"/> — and stops the tenant's run if it is one the owner has to fix.</summary>
    private async Task StopForAsync(int tenantId, Error error, CancellationToken cancellationToken)
    {
        if (HaltFor(error) is { } halt)
        {
            await HaltAsync(tenantId, halt, cancellationToken);
            return;
        }

        logger.LogWarning("Automatic invoicing stopped for tenant {TenantId}: {Error}", tenantId, error.Code);
    }

    private async Task HaltAsync(int tenantId, AutoIssueHalt reason, CancellationToken cancellationToken)
    {
        // Told once — and only of a run they switched on. A tenant that invoices by hand is halted when recording its
        // invoices in ikas finds the connection gone, so ikas is not asked again in vain; "automatic invoicing stopped"
        // would tell its owner of a run they never started, and its settings screen shows the halt only on a run that is on.
        var tell = false;
        await ChangeSettingsAsync(
            s => tell = s.HaltAutoIssue(reason, timeProvider.GetUtcNow()) && s.AutoIssueEnabled,
            cancellationToken
        );
        logger.LogWarning("Automatic invoicing halted for tenant {TenantId}: {Reason}", tenantId, reason);

        if (tell)
            await notifier.AutoIssueHaltedAsync(reason, cancellationToken);
    }

    /// <summary>
    /// One change to the tenant's settings, on a fresh read: the owner may have changed them meanwhile, and only what
    /// the run touches is written.
    /// </summary>
    private async Task ChangeSettingsAsync(Action<InvoicingSettings> change, CancellationToken cancellationToken)
    {
        var settings = await context.InvoicingSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
            return;

        change(settings);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Failures no order of the tenant's gets past until the owner fixes something, and what they stop the run for.</summary>
    private static readonly IReadOnlyDictionary<string, AutoIssueHalt> Halts = new Dictionary<string, AutoIssueHalt>(
        StringComparer.Ordinal
    )
    {
        [InvoicingErrors.SettingsIncomplete.Code] = AutoIssueHalt.Settings,
        [InvoicingErrors.PayFlexAccountMissing.Code] = AutoIssueHalt.PayFlexAccount,
        [InvoicingErrors.PayFlexInvalidCredentials.Code] = AutoIssueHalt.PayFlexAccount,
        [InvoicingErrors.PayFlexCredentialsRejected.Code] = AutoIssueHalt.PayFlexAccount,
        [InvoicingErrors.PayFlexCredentialsUnreadable.Code] = AutoIssueHalt.PayFlexAccount,
        [InvoicingErrors.PayFlexUnknownPrefix(string.Empty).Code] = AutoIssueHalt.PayFlexAccount,
        [InvoicingErrors.PayFlexSenderUnitRejected(string.Empty).Code] = AutoIssueHalt.PayFlexAccount,
        [InvoicingErrors.PayFlexPrefixNotForInternetSales(string.Empty).Code] = AutoIssueHalt.PayFlexAccount,
        [InvoicingErrors.PayFlexPrefixNotEInvoice(string.Empty).Code] = AutoIssueHalt.PayFlexAccount,
        [InvoicingErrors.PayFlexOnlinePrefixMissing.Code] = AutoIssueHalt.PayFlexAccount,
        [MarketplaceErrors.NotConnected.Code] = AutoIssueHalt.IkasConnection,
        [MarketplaceErrors.CredentialsRejected.Code] = AutoIssueHalt.IkasConnection,
        [MarketplaceErrors.CredentialsUnreadable.Code] = AutoIssueHalt.IkasConnection,
    };

    /// <summary>PayFlex or ikas not answering — not this invoice's trouble, nor the owner's to fix: the turn ends, quietly.</summary>
    private static readonly IReadOnlySet<string> NoAnswer = new HashSet<string>(StringComparer.Ordinal)
    {
        InvoicingErrors.PayFlexUnavailable.Code,
        MarketplaceErrors.Unavailable.Code,
        MarketplaceErrors.RateLimited.Code,
    };

    /// <summary>Order-level failures and what the turn does after each; anything else ends it, to be looked at.</summary>
    private static readonly IReadOnlyDictionary<string, Next> AfterOrderFailure = new Dictionary<string, Next>(
        StringComparer.Ordinal
    )
    {
        [InvoicingErrors.OrderCancelled.Code] = Next.Skip,
        // The part that stands still needs an invoice, cut elsewhere: skipped, a paid order would go without one unseen.
        [InvoicingErrors.OrderPartlyClosed.Code] = Next.RecordUnissuable,
        [InvoicingErrors.InvoicedInIkas.Code] = Next.Skip,
        [InvoicingErrors.AlreadyInvoiced.Code] = Next.Skip,
        [InvoicingErrors.InProgress.Code] = Next.Skip,
        [InvoicingErrors.UnsupportedCurrency(string.Empty).Code] = Next.RecordUnissuable,
        [InvoicingErrors.NothingToInvoice.Code] = Next.RecordUnissuable,
        [InvoicingErrors.PayFlexRejected(string.Empty).Code] = Next.TellRefused,
    };

    private static AutoIssueHalt? HaltFor(Error error) => Halts.TryGetValue(error.Code, out var halt) ? halt : null;

    private static Next NextAfter(Error error) => AfterOrderFailure.GetValueOrDefault(error.Code, Next.Stop);

    /// <summary>The tenant's subscription lets it act, and this server allows its mode.</summary>
    private bool MayAct(int tenantId, InvoicingSettings settings, SubscriptionStatusDto subscription)
    {
        if (subscription.EffectiveAccessLevel() != AccessLevel.Full)
            return false;

        if (invoicingSettings.EnsureAllowed(settings.Mode) is { IsFailure: true })
        {
            logger.LogWarning(
                "Automatic invoicing skipped tenant {TenantId}: live invoicing is locked on this server",
                tenantId
            );
            return false;
        }

        return true;
    }

    /// <summary>
    /// Invoices whose outcome is not settled: pending or sent — an order's or a fiş's alike — and, the other half, an
    /// order's delivered live and not yet recorded in ikas. Two halves joined rather than one OR: each is read from its
    /// own filtered index (<c>InvoiceConfiguration</c>), and an index filter cannot hold an OR; the one query would read
    /// every invoice ever issued, every turn.
    /// </summary>
    /// <remarks>
    /// The second half is an order's alone. A fiş's invoice is recorded nowhere but here, so a delivered one is settled:
    /// left in, it would be asked after every hour for ever.
    /// </remarks>
    private static IQueryable<Invoice> Unsettled(IQueryable<Invoice> invoices) =>
        invoices
            .Where(i => i.Status == InvoiceStatus.Pending || i.Status == InvoiceStatus.Sent)
            .Concat(
                invoices.Where(i =>
                    i.Status == InvoiceStatus.Issued
                    && i.Mode == InvoicingMode.PayFlexLive
                    && i.ChannelRecordedAt == null
                    && i.ExternalOrderId != null
                )
            );

    /// <summary>
    /// Those of <paramref name="invoices"/> due a question at <paramref name="now"/>: a pending one once it has had
    /// <paramref name="arrivalGrace"/> to arrive at PayFlex; then every turn for a day after it was sent, hourly from there.
    /// </summary>
    private static IQueryable<Invoice> Due(IQueryable<Invoice> invoices, DateTimeOffset now, TimeSpan arrivalGrace)
    {
        var arrived = now - arrivalGrace;
        var recent = now - AskEveryTurnFor;
        var lastTurn = now - AskEveryTurn;
        var lastHour = now - AskHourly;

        return invoices.Where(i =>
            (i.Status != InvoiceStatus.Pending || i.AttemptedAt < arrived)
            && (i.CheckedAt == null || i.CheckedAt < lastHour || (i.AttemptedAt > recent && i.CheckedAt < lastTurn))
        );
    }
}
