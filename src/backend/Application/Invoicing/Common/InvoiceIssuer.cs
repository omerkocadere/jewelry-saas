using System.Diagnostics.CodeAnalysis;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>
/// Issues a sale's invoice and settles what became of it — whatever the sale is: an online order or a fiş, by a button or
/// by the automatic run.
/// </summary>
/// <remarks>
/// <para><b>It knows an invoice, not a sale.</b> What is being invoiced arrives as an <see cref="InvoiceSource"/> and
/// an <see cref="InvoiceDraft"/>, figured by whoever knows the sale. The one thing it does on a sale's own account —
/// telling the order's sales channel its invoice exists — goes through <see cref="IChannelInvoiceRecorder"/>.</para>
/// <para><b>The shop is always named</b>, never read from a session: the automatic run has none. Every query asks for
/// that shop's rows outright rather than leaning on the tenant filter, which a run without a session does not narrow.</para>
/// <para><b>The claim before the call.</b> The invoice row is saved before PayFlex hears of it; its unique index is what
/// stops a second invoice for the sale (<see cref="Invoice"/>). PayFlex's answer is saved after — and with no
/// answer, the row stays pending until PayFlex is asked, never sent again.</para>
/// <para><b>A real invoice binds every mode</b> (<see cref="InvoiceQueries"/>): a shop that leaves live is still shown
/// what it issued there, and issues nothing beside it — not a demo either.</para>
/// <para><b>One conversation about an invoice at a time</b> (<see cref="IInvoiceLock"/>): the send and every question
/// after it hold the invoice, so a button and the automatic run never answer for it at once.</para>
/// <para><b>Live invoicing is checked here as well</b> as where the shop picks its mode: the test database is restored
/// from production, and a shop's live mode — or a live invoice — arrives with it.</para>
/// <para><b>The settings are not its own.</b> The shop's row is read by whoever calls, and what this server allows and
/// the account's password are asked of <see cref="InvoicingSettingsService"/>, where every other reader asks them.</para>
/// </remarks>
public sealed class InvoiceIssuer(
    IApplicationDbContext context,
    InvoicingSettingsService invoicingSettings,
    IPayFlexClient payFlex,
    IDemoInvoiceRenderer renderer,
    IChannelInvoiceRecorder channel,
    IInvoiceLock invoiceLock,
    IOptions<InvoicingOptions> options,
    TimeProvider timeProvider,
    ILogger<InvoiceIssuer> logger
)
{
    /// <summary>How long PayFlex is given to file an attempt it has taken in before an inquiry finds it.</summary>
    private static readonly TimeSpan FilingTime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// An invoice asked after: as it now stands — and, when it was to be recorded on its order in the sales channel and
    /// was not, why. The owner's button leaves that to the next look; the automatic run stops over one no other invoice
    /// of the shop would get past either.
    /// </summary>
    public sealed record Refreshed(Invoice Invoice, Error? ChannelError);

    /// <summary>
    /// How long an attempt PayFlex cannot find yet is given to arrive before it is taken as never arrived. Counted from
    /// the claim, made before the call: the longest the send may still be on its way (<c>PayFlexTimeout</c>), then the
    /// time PayFlex takes to file it. Anything shorter would take a slow send still in flight for one that never arrived,
    /// and open the sale to a second legal invoice.
    /// </summary>
    public TimeSpan ArrivalGrace => options.Value.PayFlexTimeout + FilingTime;

    /// <summary>
    /// The order's invoice for a shop in <paramref name="mode"/> (<see cref="InvoiceQueries"/>), tracked — for whoever
    /// goes on to change it — or null.
    /// </summary>
    public Task<Invoice?> FindForOrderAsync(
        int tenantId,
        MarketplaceChannel channel,
        string orderId,
        InvoicingMode mode,
        CancellationToken cancellationToken
    ) => context.Invoices.OfShop(tenantId, mode).OfOrder(channel, orderId).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Refuses a sale that has its invoice, or one on its way — what <see cref="IssueAsync"/> would answer, for whoever
    /// asks before anything is figured.
    /// </summary>
    public async Task<Result> EnsureNotInvoicedAsync(
        InvoiceSource source,
        InvoicingMode mode,
        CancellationToken cancellationToken
    )
    {
        var found = await FindAsync(source, mode, cancellationToken);
        return IsSettled(found) ? Result.Failure(Settled(found)) : Result.Success();
    }

    /// <summary>
    /// Invoices <paramref name="source"/> in the shop's mode. A refusal comes back as an error and is kept on the row. No
    /// answer from PayFlex comes back as unavailable, and an answer that takes no stand as the invoice still pending: the
    /// row is left pending either way, for the next look.
    /// </summary>
    /// <param name="figure">
    /// The invoice the sale would get, or why it gets none. Asked only once the sale is known to have no invoice yet: one
    /// that has its invoice is told so, whatever has become of the sale since — a customer's card edited, an order
    /// refunded — rather than refused for it.
    /// </param>
    public async Task<Result<Invoice>> IssueAsync(
        InvoicingSettings settings,
        InvoiceSource source,
        Func<Result<InvoiceDraft>> figure,
        InvoiceOrigin origin,
        CancellationToken cancellationToken
    )
    {
        if (invoicingSettings.EnsureAllowed(settings.Mode) is { IsFailure: true } locked)
            return Result.Failure<Invoice>(locked.Error);

        // A row that may be issued again — refused, unissuable, or held by the owner — is this mode's own: another mode's
        // is found only while it stands.
        var existing = await FindAsync(source, settings.Mode, cancellationToken);
        if (IsSettled(existing))
            return Result.Failure<Invoice>(Settled(existing));

        var routed = await FigureAndRouteAsync(settings, source, figure, cancellationToken);
        if (routed.IsFailure)
            return Result.Failure<Invoice>(routed.Error);
        var (draft, _, credentials, mailbox) = routed.Value;

        // A refused attempt is attempted again on its own row, with a new track number. Refused means PayFlex said so —
        // or, asked later, had never heard of it — so nothing of it can be standing at PayFlex. An unissuable one was
        // never sent at all.
        var claimedAt = timeProvider.GetUtcNow();
        var attempt = AttemptOf(settings, source, routed.Value, origin, claimedAt);
        var invoice = existing ?? Invoice.Claim(source, settings.Mode, attempt);
        if (existing is null)
            context.Invoices.Add(invoice);
        else
            existing.Retry(attempt);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another tap, tab or the automatic run claimed the sale between our read and our write — the unique index
            // refused our insert, or the row version our retry. Theirs stands; tell the caller what it is now. No row
            // standing means no one won: the write failed for a reason of its own, which is not swallowed as a race.
            context.ChangeTracker.Clear();
            var winner = await FindAsync(source, settings.Mode, cancellationToken);
            if (winner is null)
                throw;

            return Result.Failure<Invoice>(Settled(winner));
        }

        if (credentials is null)
        {
            invoice.IssueAsDemo(claimedAt, timeProvider.GetShopToday().Year);
            await context.SaveChangesAsync(cancellationToken);
            return invoice;
        }

        // From here the call runs to the end whatever the caller does: a send abandoned halfway is an invoice whose
        // outcome nobody recorded. Held while it runs, so a question about it waits for its answer.
        await using var hold = await invoiceLock.TryHoldAsync(invoice.Id, CancellationToken.None);
        if (hold is null)
        {
            // Nobody else knows the row yet; a pending claim left unsent is taken as never arrived once asked about.
            logger.LogWarning(
                "Invoice {InvoiceId} was held by another look the moment it was claimed; not sent",
                invoice.Id
            );
            return Result.Failure<Invoice>(InvoicingErrors.InProgress);
        }

        var now = timeProvider.GetUtcNow();
        var composed = PayFlexInvoiceComposer.Compose(invoice, draft, settings.PayFlexAccount!, mailbox, now);
        var sent = await payFlex.SendAsync(credentials, composed, CancellationToken.None);
        if (sent.IsFailure)
        {
            logger.LogWarning(
                "PayFlex gave no answer to invoice {InvoiceId} ({Error}); it stays pending until asked",
                invoice.Id,
                sent.Error.Code
            );
            return Result.Failure<Invoice>(sent.Error);
        }

        Apply(invoice, sent.Value, now);
        if (sent.Value.Outcome == PayFlexOutcome.Refused)
            LogRefusedSend(invoice, composed, settings.PayFlexAccount!);
        await context.SaveChangesAsync(CancellationToken.None);
        if (invoice.Status == InvoiceStatus.Failed)
            return Result.Failure<Invoice>(RefusalOf(invoice, settings.PayFlexAccount!));

        await RecordInChannelAsync(settings, invoice, credentials, CancellationToken.None);
        return invoice;
    }

    /// <summary>
    /// The invoice <see cref="IssueAsync"/> would issue <paramref name="source"/> now, as a PDF — figured, routed and
    /// composed the same way, so what the owner sees is what goes out. Nothing is claimed or saved, and no number is
    /// taken: PayFlex renders it with its number blank and marked "SURETİR"
    /// (<see cref="IPayFlexClient.PreviewPdfAsync"/>); the demo draws it watermarked as every demo invoice, with no number.
    /// </summary>
    /// <remarks>
    /// Whether the sale already has an invoice is not asked, as the figures' preview does not ask it: nothing here can
    /// issue, and the screen offers it only while one may be issued.
    /// </remarks>
    public async Task<Result<byte[]>> PreviewAsync(
        InvoicingSettings settings,
        InvoiceSource source,
        Func<Result<InvoiceDraft>> figure,
        CancellationToken cancellationToken
    )
    {
        if (invoicingSettings.EnsureAllowed(settings.Mode) is { IsFailure: true } locked)
            return Result.Failure<byte[]>(locked.Error);

        var routed = await FigureAndRouteAsync(settings, source, figure, cancellationToken);
        if (routed.IsFailure)
            return Result.Failure<byte[]>(routed.Error);

        // The row the issue would save, for the composer to read — never added to the context, so never saved.
        var now = timeProvider.GetUtcNow();
        var invoice = Invoice.Claim(
            source,
            settings.Mode,
            AttemptOf(settings, source, routed.Value, InvoiceOrigin.Manual, now)
        );
        var draft = routed.Value.Draft;

        if (routed.Value.Credentials is not { } credentials)
        {
            return renderer.Render(
                new DemoInvoice(
                    UnnumberedPreview,
                    now,
                    invoice.Kind,
                    invoice.SourceKind,
                    invoice.NumberOnInvoice,
                    draft.SoldAt,
                    invoice.Seller,
                    invoice.Carrier,
                    draft.Buyer,
                    invoice.Plan
                )
            );
        }

        var composed = PayFlexInvoiceComposer.Compose(
            invoice,
            draft,
            settings.PayFlexAccount!,
            routed.Value.Mailbox,
            now
        );
        return await payFlex.PreviewPdfAsync(credentials, composed, cancellationToken);
    }

    /// <summary>What a demo preview prints for its number: it has none, as PayFlex's preview has none.</summary>
    private const string UnnumberedPreview = "—";

    /// <summary>
    /// A sale figured and routed as its invoice goes out: the draft with the buyer as PayFlex hears of them, the kind of
    /// invoice, and the PayFlex account (none for the demo) and buyer mailbox it goes with.
    /// </summary>
    private sealed record Routed(
        InvoiceDraft Draft,
        InvoiceKind Kind,
        PayFlexCredentials? Credentials,
        string? Mailbox
    );

    /// <summary>The steps the issue and its preview share, so the two never part: the figures, the buyer, the route.</summary>
    private async Task<Result<Routed>> FigureAndRouteAsync(
        InvoicingSettings settings,
        InvoiceSource source,
        Func<Result<InvoiceDraft>> figure,
        CancellationToken cancellationToken
    )
    {
        var figured = figure();
        if (figured.IsFailure)
            return Result.Failure<Routed>(figured.Error);

        // The buyer as PayFlex will hear of them, from the first question on — whether they take e-Fatura — to the
        // invoice: in its test environment, nobody a TCKN names.
        var draft = InvoicingSettings.EnvironmentOf(settings.Mode) is { } environment
            ? figured.Value with
            {
                Buyer = PayFlexInvoiceComposer.BuyerFor(figured.Value.Buyer, environment),
            }
            : figured.Value;

        var route = await RouteAsync(settings, source, draft.Buyer, cancellationToken);
        if (route.IsFailure)
            return Result.Failure<Routed>(route.Error);

        var (kind, credentials, mailbox) = route.Value;
        return new Routed(draft, kind, credentials, mailbox);
    }

    private static InvoiceAttempt AttemptOf(
        InvoicingSettings settings,
        InvoiceSource source,
        Routed routed,
        InvoiceOrigin origin,
        DateTimeOffset at
    ) =>
        new(
            routed.Kind,
            routed.Draft.Buyer.IsCompany,
            origin,
            routed.Draft.Plan,
            settings.Seller,
            // Nothing is shipped from the counter: only an order's invoice names who carried it.
            source.Kind == InvoiceSourceKind.ChannelOrder
                ? settings.Carrier
                : new ShippingCarrier(),
            routed.Credentials?.InstitutionId,
            at
        );

    /// <summary>
    /// Records that <paramref name="source"/> cannot be invoiced as it stands — <paramref name="reason"/> is why — unless
    /// it already has a row. For the automatic run: the sale is not tried again every turn, and the owner sees it.
    /// </summary>
    /// <param name="closure">
    /// What the channel already cancelled or refunded of an order, recorded with the refusal as the closure check would
    /// (<see cref="Invoice.RecordClosure"/>): the check read the order before this row existed, and may never read it
    /// again. Null for a fiş, and for an order nothing of which was closed.
    /// </param>
    /// <returns>The row recorded, or null when the sale already had one.</returns>
    public async Task<Invoice?> RecordUnissuableAsync(
        InvoiceSource source,
        InvoicingMode mode,
        InvoiceOrigin origin,
        Error reason,
        OrderClosure? closure,
        CancellationToken cancellationToken
    )
    {
        if (await FindAsync(source, mode, cancellationToken) is not null)
            return null;

        var now = timeProvider.GetUtcNow();
        var row = Invoice.Unissuable(source, mode, origin, reason, now);
        if (closure is { } closed)
            row.RecordClosure(closed, now);
        context.Invoices.Add(row);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return row;
        }
        catch (DbUpdateException)
        {
            // Claimed meanwhile, by a button: theirs stands. With no row there, nobody claimed it — the write failed for
            // a reason of its own, and is not swallowed as a race.
            context.ChangeTracker.Clear();
            if (await FindAsync(source, mode, cancellationToken) is null)
                throw;

            return null;
        }
    }

    /// <summary>
    /// Asks PayFlex what became of a pending or sent invoice and records it — and, once an order's live invoice is
    /// delivered, records it on the order in its sales channel if that has not happened yet. Refused as in progress while
    /// another look holds it.
    /// </summary>
    /// <returns>The invoice as it now stands, and why its channel was not told of it when it was to be and was not.</returns>
    public async Task<Result<Refreshed>> RefreshAsync(
        int tenantId,
        InvoicingSettings settings,
        int invoiceId,
        CancellationToken cancellationToken
    )
    {
        await using var hold = await invoiceLock.TryHoldAsync(invoiceId, cancellationToken);
        if (hold is null)
            return Result.Failure<Refreshed>(InvoicingErrors.InProgress);

        // Read once held: another look may have moved it while this one waited, so a copy this context already holds —
        // the order's finder tracks one, and so does an issue earlier in the same unit of work — is let go rather than
        // trusted. Not reloaded in place — EF's reload leaves the JSON products unread, and the invoice then never saves.
        if (context.ChangeTracker.Entries<Invoice>().FirstOrDefault(e => e.Entity.Id == invoiceId) is { } seen)
            seen.State = EntityState.Detached;
        var invoice = await context
            .Invoices.IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.TenantId == tenantId, cancellationToken);
        if (invoice is null)
            return Result.Failure<Refreshed>(InvoicingErrors.NotInvoiced);

        var looked = await LookAsync(tenantId, settings, invoice, cancellationToken);
        invoice.MarkChecked(timeProvider.GetUtcNow());
        await context.SaveChangesAsync(CancellationToken.None);
        if (looked.IsFailure)
            return Result.Failure<Refreshed>(looked.Error);

        if (looked.Value is not { } credentials)
            return new Refreshed(invoice, null);

        var recorded = await RecordInChannelAsync(settings, invoice, credentials, CancellationToken.None);
        return new Refreshed(invoice, recorded.IsFailure ? recorded.Error : null);
    }

    /// <summary>The invoice of <paramref name="source"/> for a shop in <paramref name="mode"/>, tracked — or null.</summary>
    private Task<Invoice?> FindAsync(InvoiceSource source, InvoicingMode mode, CancellationToken cancellationToken) =>
        context.Invoices.OfShop(source.TenantId, mode).OfSource(source).FirstOrDefaultAsync(cancellationToken);

    /// <summary>What PayFlex says of the invoice now, applied to it — with the account it was asked on, none for the demo.</summary>
    private async Task<Result<PayFlexCredentials?>> LookAsync(
        int tenantId,
        InvoicingSettings settings,
        Invoice invoice,
        CancellationToken cancellationToken
    )
    {
        if (invoice.Mode == InvoicingMode.Simulation)
        {
            // The demo issues in the same breath as it claims; a claim left pending is a request that died in between.
            // Nothing left KuyumSmart, so finishing it is safe.
            if (invoice.Status == InvoiceStatus.Pending)
                invoice.IssueAsDemo(timeProvider.GetUtcNow(), timeProvider.GetShopToday().Year);

            return Result.Success<PayFlexCredentials?>(null);
        }

        if (invoicingSettings.EnsureAllowed(invoice.Mode) is { IsFailure: true } locked)
            return Result.Failure<PayFlexCredentials?>(locked.Error);

        var credentials = invoicingSettings.OpenPayFlex(tenantId, settings, invoice);
        if (credentials.IsFailure)
            return Result.Failure<PayFlexCredentials?>(credentials.Error);

        if (invoice.Status is InvoiceStatus.Pending or InvoiceStatus.Sent)
        {
            var answer = await payFlex.InquireAsync(credentials.Value, invoice.TrackNumber, cancellationToken);
            if (answer.IsFailure)
                return Result.Failure<PayFlexCredentials?>(answer.Error);

            Apply(invoice, answer.Value, timeProvider.GetUtcNow());
            if (answer.Value.Outcome == PayFlexOutcome.Refused)
                LogRefusedLater(invoice, settings.PayFlexAccount!);
        }

        return credentials.Value;
    }

    /// <summary>
    /// The sale's kind of invoice, and the PayFlex account and buyer mailbox it goes with. The demo asks nobody: a
    /// company is taken as registered for e-Fatura. Refused when the account has no e-Arşiv prefix for where the sale
    /// was made — before PayFlex is asked anything, and before anything is claimed.
    /// </summary>
    private async Task<Result<(InvoiceKind Kind, PayFlexCredentials? Credentials, string? Mailbox)>> RouteAsync(
        InvoicingSettings settings,
        InvoiceSource source,
        InvoiceBuyer buyer,
        CancellationToken cancellationToken
    )
    {
        var mayTakeEInvoice = PayFlexInvoiceComposer.MayTakeEInvoice(buyer, settings.Mode);
        if (settings.Mode == InvoicingMode.Simulation)
            return (mayTakeEInvoice ? InvoiceKind.EInvoice : InvoiceKind.EArchive, null, null);

        // Whoever is not registered for e-Fatura — nearly every buyer — is billed an e-Arşiv, so an account with no
        // e-Arşiv prefix here issues nothing: the rule the shop's "can issue" flag reads too. An e-Fatura prefix it
        // always has.
        if (settings.PayFlexAccount!.RequirePrefix(InvoiceKind.EArchive, source.Kind) is { IsFailure: true } unnumbered)
            return Result.Failure<(InvoiceKind, PayFlexCredentials?, string?)>(unnumbered.Error);

        var credentials = invoicingSettings.OpenPayFlex(source.TenantId, settings, settings.Mode);
        if (credentials.IsFailure)
            return Result.Failure<(InvoiceKind, PayFlexCredentials?, string?)>(credentials.Error);

        // Whoever is registered for e-Fatura has to get one, a person under their TCKN as much as a company under its
        // VKN; any other buyer gets e-Arşiv.
        string? mailbox = null;
        if (mayTakeEInvoice)
        {
            var found = await payFlex.FindEInvoiceMailboxAsync(
                credentials.Value,
                buyer.IdentityNumber,
                cancellationToken
            );
            if (found.IsFailure)
                return Result.Failure<(InvoiceKind, PayFlexCredentials?, string?)>(found.Error);

            mailbox = found.Value;
        }

        return (mailbox is null ? InvoiceKind.EArchive : InvoiceKind.EInvoice, credentials.Value, mailbox);
    }

    /// <summary>
    /// Tells the order's sales channel of its invoice. A fiş has none to tell: only an order's invoice is recorded
    /// anywhere but here.
    /// </summary>
    private Task<Result> RecordInChannelAsync(
        InvoicingSettings settings,
        Invoice invoice,
        PayFlexCredentials credentials,
        CancellationToken cancellationToken
    ) =>
        invoice.SourceKind == InvoiceSourceKind.ChannelOrder
            ? channel.RecordAsync(settings, invoice, credentials, cancellationToken)
            : Task.FromResult(Result.Success());

    /// <summary>What PayFlex said, applied to the invoice. Nothing to apply when it said nothing.</summary>
    private void Apply(Invoice invoice, PayFlexAnswer answer, DateTimeOffset now)
    {
        switch (answer.Outcome)
        {
            case PayFlexOutcome.Accepted:
                invoice.MarkSent(answer.InvoiceNumber, answer.ReferenceNumber, answer.ViewUrl);
                break;
            case PayFlexOutcome.Delivered:
                invoice.MarkSent(answer.InvoiceNumber, answer.ReferenceNumber, answer.ViewUrl);
                invoice.MarkIssued(now, invoiceNumber: null, viewUrl: null);
                break;
            case PayFlexOutcome.Refused:
                invoice.MarkFailed(answer.Code, answer.Reason);
                break;

            // "Never heard of it" means never arrived only of an attempt PayFlex never took in, and only once it has had
            // time to file it. Of one it accepted the inquiry is not believed: the invoice stands there, numbered, and
            // taking it for lost would issue the sale a second one.
            case PayFlexOutcome.NotFound
                when invoice.Status == InvoiceStatus.Pending && now - invoice.AttemptedAt >= ArrivalGrace:
                invoice.MarkNeverArrived();
                break;
            case PayFlexOutcome.NotFound when invoice.Status == InvoiceStatus.Sent:
                logger.LogWarning(
                    "PayFlex accepted invoice {InvoiceId} but cannot find it now ({Code}); it stays sent",
                    invoice.Id,
                    answer.Code
                );
                break;
        }
    }

    /// <summary>
    /// A refused send, said where whoever runs the app looks — the request's own "completed" line names only the refusal —
    /// with the prefix and sender unit it went out under beside what PayFlex said. An error when the account is at fault,
    /// since no invoice of the shop's gets through until someone fixes it; a warning when the sale is. Nothing of the
    /// buyer, and PayFlex's words as kept, identity numbers masked.
    /// </summary>
    private void LogRefusedSend(Invoice invoice, PayFlexInvoice sent, PayFlexAccount account) =>
        logger.Log(
            RefusalLevel(invoice),
            "PayFlex {Environment} refused invoice {InvoiceId} for {SourceKind} {SourceNumber}: {Code} {Reason} — {Kind} "
                + "sent from prefix {Prefix}, sender unit {SenderAlias}, institution {InstitutionId}",
            account.Environment,
            invoice.Id,
            invoice.SourceKind,
            invoice.SourceNumber,
            invoice.ErrorCode,
            invoice.ErrorMessage,
            sent.Kind,
            sent.Prefix,
            sent.SenderAlias,
            account.InstitutionId
        );

    /// <summary>
    /// A refusal found by a later inquiry — on the invoice's way to the buyer or to GİB. What it was sent under is not kept,
    /// so the account's present prefix and sender unit are named, as such.
    /// </summary>
    private void LogRefusedLater(Invoice invoice, PayFlexAccount account) =>
        logger.Log(
            RefusalLevel(invoice),
            "PayFlex {Environment} refused invoice {InvoiceId} for {SourceKind} {SourceNumber} after the send: {Code} "
                + "{Reason} — {Kind}; the account now has prefix {Prefix}, sender unit {SenderAlias}, institution {InstitutionId}",
            account.Environment,
            invoice.Id,
            invoice.SourceKind,
            invoice.SourceNumber,
            invoice.ErrorCode,
            invoice.ErrorMessage,
            invoice.Kind,
            account.PrefixFor(invoice.Kind, invoice.SourceKind),
            account.SenderAliasFor(invoice.Kind),
            account.InstitutionId
        );

    private static LogLevel RefusalLevel(Invoice invoice) =>
        invoice.ErrorCode is { } code && PayFlexCodes.AccountFault.Contains(code) ? LogLevel.Error : LogLevel.Warning;

    /// <summary>
    /// Whether the sale has an invoice row that stands: issued, on its way, or marked as invoiced elsewhere. A refused
    /// row, an unissuable one and one the owner has held all may be issued — the owner's button is theirs to press.
    /// </summary>
    private static bool IsSettled([NotNullWhen(true)] Invoice? invoice) =>
        invoice is not null && !invoice.Status.MayBeIssued();

    /// <summary>Why a sale with an invoice row, not refused, gets no other.</summary>
    private static Error Settled(Invoice invoice) =>
        invoice.Status is InvoiceStatus.Issued or InvoiceStatus.InvoicedElsewhere
            ? InvoicingErrors.AlreadyInvoiced
            : InvoicingErrors.InProgress;

    /// <summary>
    /// What PayFlex's refusal means. A code that blames the account — the password, a prefix, a sender unit — is the account's fault, and
    /// says so: no invoice of the shop's would fare better until it is fixed.
    /// </summary>
    private static Error RefusalOf(Invoice invoice, PayFlexAccount account) =>
        invoice.ErrorCode switch
        {
            { } code when PayFlexCodes.WrongCredentials.Contains(code) => InvoicingErrors.PayFlexCredentialsRejected,
            { } code when PayFlexCodes.SenderUnit.Contains(code) => InvoicingErrors.PayFlexSenderUnitRejected(
                account.SenderAliasFor(invoice.Kind)
            ),
            PayFlexCodes.UnknownPrefix => InvoicingErrors.PayFlexUnknownPrefix(
                account.PrefixFor(invoice.Kind, invoice.SourceKind) ?? "-"
            ),
            _ => InvoicingErrors.PayFlexRejected(invoice.ErrorMessage ?? invoice.ErrorCode ?? "-"),
        };
}
