using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>
/// Issues an order's invoice and settles what became of it — for the owner's button and the automatic run alike.
/// </summary>
/// <remarks>
/// <para><b>The shop is always named</b>, never read from a session: the automatic run has none. Every query asks for
/// that shop's rows outright rather than leaning on the tenant filter, which a run without a session does not narrow.</para>
/// <para><b>The claim before the call.</b> The invoice row is saved before PayFlex hears of it; its unique index is what
/// stops a second invoice for the order (<see cref="OrderInvoice"/>). PayFlex's answer is saved after — and with no
/// answer, the row stays pending until PayFlex is asked, never sent again.</para>
/// <para><b>One conversation about an invoice at a time</b> (<see cref="IInvoiceLock"/>): the send and every question
/// after it hold the invoice, so the owner's button and the automatic run never answer for it at once.</para>
/// <para><b>Live invoicing is checked here as well</b> as where the shop picks its mode: the test database is restored
/// from production, and a shop's live mode — or a live invoice — arrives with it.</para>
/// </remarks>
public sealed class OrderInvoiceIssuer(
    IApplicationDbContext context,
    IPayFlexClient payFlex,
    IIkasClient ikas,
    IkasCredentialsReader ikasCredentials,
    ISecretProtector protector,
    IInvoiceLock invoiceLock,
    IOptions<InvoicingOptions> options,
    TimeProvider timeProvider,
    ILogger<OrderInvoiceIssuer> logger
)
{
    /// <summary>How long PayFlex is given to file an attempt it has taken in before an inquiry finds it.</summary>
    private static readonly TimeSpan FilingTime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// An invoice asked after: as it now stands — and, when it was to be recorded on its ikas order and was not, why. The
    /// owner's button leaves that to the next look; the automatic run stops over one no other invoice of the shop would
    /// get past either.
    /// </summary>
    public sealed record Refreshed(OrderInvoice Invoice, Error? ChannelError);

    /// <summary>
    /// How long an attempt PayFlex cannot find yet is given to arrive before it is taken as never arrived. Counted from
    /// the claim, made before the call: the longest the send may still be on its way (<c>PayFlexTimeout</c>), then the
    /// time PayFlex takes to file it. Anything shorter would take a slow send still in flight for one that never arrived,
    /// and open the order to a second legal invoice.
    /// </summary>
    public TimeSpan ArrivalGrace => options.Value.PayFlexTimeout + FilingTime;

    /// <summary>The shop's settings, or null when it has never saved any.</summary>
    public Task<InvoicingSettings?> SettingsAsync(int tenantId, CancellationToken cancellationToken) =>
        context
            .InvoicingSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);

    /// <summary>The shop's settings — the defaults, the demo with nothing set, when it never saved any.</summary>
    public async Task<InvoicingSettings> SettingsOrDefaultAsync(int tenantId, CancellationToken cancellationToken) =>
        await SettingsAsync(tenantId, cancellationToken) ?? new InvoicingSettings();

    /// <summary>The order as its invoice reads it, from the shop's ikas store as it is now.</summary>
    public async Task<Result<IkasInvoiceSource>> ReadOrderAsync(int tenantId, string orderId, CancellationToken cancellationToken)
    {
        var credentials = await ikasCredentials.ReadAsync(tenantId, cancellationToken);
        return credentials.IsFailure
            ? Result.Failure<IkasInvoiceSource>(credentials.Error)
            : await ikas.GetInvoiceSourceAsync(credentials.Value, orderId, cancellationToken);
    }

    /// <summary>The order's invoice in <paramref name="mode"/>, tracked — or null.</summary>
    public Task<OrderInvoice?> FindAsync(int tenantId, string orderId, InvoicingMode mode, CancellationToken cancellationToken) =>
        context
            .OrderInvoices.IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(
                i =>
                    i.TenantId == tenantId
                    && i.Channel == MarketplaceChannel.Ikas
                    && i.ExternalOrderId == orderId
                    && i.Mode == mode,
                cancellationToken
            );

    /// <summary>Refuses a live mode on a server that does not issue live invoices.</summary>
    public Result EnsureAllowed(InvoicingMode mode) =>
        mode == InvoicingMode.PayFlexLive && !options.Value.AllowLive
            ? Result.Failure(InvoicingErrors.LiveLocked)
            : Result.Success();

    /// <summary>The shop's PayFlex account for <paramref name="mode"/>, its password opened.</summary>
    public Result<PayFlexCredentials> OpenPayFlex(int tenantId, InvoicingSettings settings, InvoicingMode mode)
    {
        if (settings.PayFlexAccount is not { } account || account.Environment != InvoicingSettings.EnvironmentOf(mode))
            return Result.Failure<PayFlexCredentials>(InvoicingErrors.PayFlexAccountMissing);

        return protector.TryUnprotect(settings.PayFlexProtectedPassword!, InvoicingSettings.SecretPurpose(tenantId), out var password)
            ? new PayFlexCredentials(account.Environment, account.InstitutionId, account.Username, password)
            : Result.Failure<PayFlexCredentials>(InvoicingErrors.PayFlexCredentialsUnreadable);
    }

    /// <summary>
    /// The PayFlex account <paramref name="invoice"/> went out through, its password opened — the only one whose answer
    /// about it means anything. Another institution saved since has never heard of it, and saying so is not "never arrived".
    /// </summary>
    public Result<PayFlexCredentials> OpenPayFlex(int tenantId, InvoicingSettings settings, OrderInvoice invoice)
    {
        var credentials = OpenPayFlex(tenantId, settings, invoice.Mode);
        if (credentials.IsFailure)
            return credentials;

        return credentials.Value.InstitutionId == invoice.PayFlexInstitutionId
            ? credentials
            : Result.Failure<PayFlexCredentials>(InvoicingErrors.PayFlexAccountChanged);
    }

    /// <summary>
    /// Invoices <paramref name="order"/> in the shop's mode. A refusal comes back as an error and is kept on the row. No
    /// answer from PayFlex comes back as unavailable, and an answer that takes no stand as the invoice still pending: the
    /// row is left pending either way, for the next look.
    /// </summary>
    public async Task<Result<OrderInvoice>> IssueAsync(
        int tenantId,
        InvoicingSettings settings,
        IkasInvoiceSource order,
        InvoiceOrigin origin,
        CancellationToken cancellationToken
    )
    {
        if (EnsureAllowed(settings.Mode) is { IsFailure: true } locked)
            return Result.Failure<OrderInvoice>(locked.Error);

        var existing = await FindAsync(tenantId, order.Id, settings.Mode, cancellationToken);
        if (existing is { IsUnresolved: false })
            return Result.Failure<OrderInvoice>(Settled(existing));

        var prepared = OrderInvoiceDraft.Prepare(settings, order);
        if (prepared.IsFailure)
            return Result.Failure<OrderInvoice>(prepared.Error);

        // The buyer as PayFlex will hear of them, from the first question on — whether they take e-Fatura — to the
        // invoice: in its test environment, nobody a TCKN names.
        var draft = InvoicingSettings.EnvironmentOf(settings.Mode) is { } environment
            ? prepared.Value with { Buyer = PayFlexInvoiceComposer.BuyerFor(prepared.Value.Buyer, environment) }
            : prepared.Value;

        var route = await RouteAsync(tenantId, settings, draft.Buyer, cancellationToken);
        if (route.IsFailure)
            return Result.Failure<OrderInvoice>(route.Error);
        var (kind, credentials, mailbox) = route.Value;

        // A refused attempt is attempted again on its own row, with a new track number. Refused means PayFlex said so —
        // or, asked later, had never heard of it — so nothing of it can be standing at PayFlex. An unissuable one was
        // never sent at all.
        var claimedAt = timeProvider.GetUtcNow();
        var attempt = new InvoiceAttempt(
            kind,
            draft.Buyer.IsCompany,
            origin,
            draft.Plan,
            settings.Seller,
            settings.Carrier,
            credentials?.InstitutionId,
            claimedAt
        );
        var invoice = existing ?? OrderInvoice.Claim(ChannelOrderOf(tenantId, order), settings.Mode, attempt);
        if (existing is null)
            context.OrderInvoices.Add(invoice);
        else
            existing.Retry(attempt);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another tap, tab or the automatic run claimed the order between our read and our write — the unique index
            // refused our insert, or the row version our retry. Theirs stands; tell the caller what it is now. No row
            // standing means no one won: the write failed for a reason of its own, which is not swallowed as a race.
            context.ChangeTracker.Clear();
            var winner = await FindAsync(tenantId, order.Id, settings.Mode, cancellationToken);
            if (winner is null)
                throw;

            return Result.Failure<OrderInvoice>(Settled(winner));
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
            logger.LogWarning("Invoice {InvoiceId} was held by another look the moment it was claimed; not sent", invoice.Id);
            return Result.Failure<OrderInvoice>(InvoicingErrors.InProgress);
        }

        var now = timeProvider.GetUtcNow();
        var sent = await payFlex.SendAsync(
            credentials,
            PayFlexInvoiceComposer.Compose(invoice, draft, settings.PayFlexAccount!, order, mailbox, now),
            CancellationToken.None
        );
        if (sent.IsFailure)
        {
            logger.LogWarning(
                "PayFlex gave no answer to invoice {InvoiceId} ({Error}); it stays pending until asked",
                invoice.Id,
                sent.Error.Code
            );
            return Result.Failure<OrderInvoice>(sent.Error);
        }

        Apply(invoice, sent.Value, now);
        await context.SaveChangesAsync(CancellationToken.None);
        await RecordInChannelAsync(tenantId, settings, invoice, credentials, CancellationToken.None);

        return invoice.Status == OrderInvoiceStatus.Failed
            ? Result.Failure<OrderInvoice>(RefusalOf(invoice, settings.PayFlexAccount!))
            : invoice;
    }

    /// <summary>
    /// Records that <paramref name="order"/> cannot be invoiced as it stands — <paramref name="reason"/> is why — unless it
    /// already has a row. For the automatic run: the order is not tried again every turn, and the owner sees it.
    /// </summary>
    /// <returns>The row recorded, or null when the order already had one.</returns>
    public async Task<OrderInvoice?> RecordUnissuableAsync(
        int tenantId,
        InvoicingMode mode,
        IkasInvoiceSource order,
        InvoiceOrigin origin,
        Error reason,
        CancellationToken cancellationToken
    )
    {
        if (await FindAsync(tenantId, order.Id, mode, cancellationToken) is not null)
            return null;

        var row = OrderInvoice.Unissuable(ChannelOrderOf(tenantId, order), mode, origin, reason, timeProvider.GetUtcNow());
        context.OrderInvoices.Add(row);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return row;
        }
        catch (DbUpdateException)
        {
            // Claimed meanwhile, by the owner's button: theirs stands. With no row there, nobody claimed it — the write
            // failed for a reason of its own, and is not swallowed as a race.
            context.ChangeTracker.Clear();
            if (await FindAsync(tenantId, order.Id, mode, cancellationToken) is null)
                throw;

            return null;
        }
    }

    /// <summary>
    /// Asks PayFlex what became of a pending or sent invoice and records it — and, once a live invoice is delivered,
    /// records it on the order in ikas if that has not happened yet. Refused as in progress while another look holds it.
    /// </summary>
    /// <returns>The invoice as it now stands, and why ikas was not told of it when it was to be and was not.</returns>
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

        // Read once held: another look may have moved it while this one waited, so a copy this context read before is
        // let go rather than trusted. Not reloaded in place — EF's reload leaves the JSON products unread, and the
        // invoice then never saves.
        if (context.ChangeTracker.Entries<OrderInvoice>().FirstOrDefault(e => e.Entity.Id == invoiceId) is { } seen)
            seen.State = EntityState.Detached;
        var invoice = await context
            .OrderInvoices.IgnoreQueryFilters([QueryFilters.Tenant])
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

        var recorded = await RecordInChannelAsync(tenantId, settings, invoice, credentials, CancellationToken.None);
        return new Refreshed(invoice, recorded.IsFailure ? recorded.Error : null);
    }

    /// <summary>What PayFlex says of the invoice now, applied to it — with the account it was asked on, none for the demo.</summary>
    private async Task<Result<PayFlexCredentials?>> LookAsync(
        int tenantId,
        InvoicingSettings settings,
        OrderInvoice invoice,
        CancellationToken cancellationToken
    )
    {
        if (invoice.Mode == InvoicingMode.Simulation)
        {
            // The demo issues in the same breath as it claims; a claim left pending is a request that died in between.
            // Nothing left KuyumSmart, so finishing it is safe.
            if (invoice.Status == OrderInvoiceStatus.Pending)
                invoice.IssueAsDemo(timeProvider.GetUtcNow(), timeProvider.GetShopToday().Year);

            return Result.Success<PayFlexCredentials?>(null);
        }

        if (EnsureAllowed(invoice.Mode) is { IsFailure: true } locked)
            return Result.Failure<PayFlexCredentials?>(locked.Error);

        var credentials = OpenPayFlex(tenantId, settings, invoice);
        if (credentials.IsFailure)
            return Result.Failure<PayFlexCredentials?>(credentials.Error);

        if (invoice.Status is OrderInvoiceStatus.Pending or OrderInvoiceStatus.Sent)
        {
            var answer = await payFlex.InquireAsync(credentials.Value, invoice.TrackNumber, cancellationToken);
            if (answer.IsFailure)
                return Result.Failure<PayFlexCredentials?>(answer.Error);

            Apply(invoice, answer.Value, timeProvider.GetUtcNow());
        }

        return credentials.Value;
    }

    /// <summary>
    /// The order's kind of invoice, and the PayFlex account and buyer mailbox it goes with. The demo asks nobody: a
    /// company is taken as registered for e-Fatura.
    /// </summary>
    private async Task<Result<(InvoiceKind Kind, PayFlexCredentials? Credentials, string? Mailbox)>> RouteAsync(
        int tenantId,
        InvoicingSettings settings,
        InvoiceBuyer buyer,
        CancellationToken cancellationToken
    )
    {
        if (settings.Mode == InvoicingMode.Simulation)
            return (buyer.IsCompany ? InvoiceKind.EInvoice : InvoiceKind.EArchive, null, null);

        var credentials = OpenPayFlex(tenantId, settings, settings.Mode);
        if (credentials.IsFailure)
            return Result.Failure<(InvoiceKind, PayFlexCredentials?, string?)>(credentials.Error);

        if (!buyer.IsCompany)
            return (InvoiceKind.EArchive, credentials.Value, null);

        // A company registered for e-Fatura has to get one; any other gets e-Arşiv.
        var mailbox = await payFlex.FindEInvoiceMailboxAsync(credentials.Value, buyer.IdentityNumber, cancellationToken);
        if (mailbox.IsFailure)
            return Result.Failure<(InvoiceKind, PayFlexCredentials?, string?)>(mailbox.Error);

        return (mailbox.Value is null ? InvoiceKind.EArchive : InvoiceKind.EInvoice, credentials.Value, mailbox.Value);
    }

    /// <summary>
    /// Records a delivered live invoice on its order in ikas — the PDF, its number, and where PayFlex shows it. Anything
    /// short of that is left for the next look, and comes back as why.
    /// </summary>
    private async Task<Result> RecordInChannelAsync(
        int tenantId,
        InvoicingSettings settings,
        OrderInvoice invoice,
        PayFlexCredentials credentials,
        CancellationToken cancellationToken
    )
    {
        if (
            !options.Value.AllowLive
            || invoice.Mode != InvoicingMode.PayFlexLive
            || invoice.Status != OrderInvoiceStatus.Issued
            || invoice.ChannelRecordedAt is not null
        )
            return Result.Success();

        // The shop's ikas connection has already refused us: asked again, it would only feed the error rate at which ikas
        // locks the app out. Connecting ikas again lifts the halt, and the next look records the invoice.
        if (settings.AutoIssueHalt == AutoIssueHalt.IkasConnection)
            return Result.Success();

        var ikasAccount = await ikasCredentials.ReadAsync(tenantId, cancellationToken);
        if (ikasAccount.IsFailure)
            return ikasAccount;

        // Written once, ever: a write ikas took whose answer never reached us would otherwise be written again on the
        // next look — a second invoice on the customer's order. ikas is asked first; one already there is recorded here.
        var current = await ikas.GetOrderAsync(ikasAccount.Value, invoice.ExternalOrderId, cancellationToken);
        if (current.IsFailure)
            return current;
        if (current.Value.Invoices.Any(i => string.Equals(i.InvoiceNumber, invoice.InvoiceNumber, StringComparison.Ordinal)))
        {
            invoice.MarkRecordedInChannel(timeProvider.GetUtcNow());
            await context.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        var pdf = await payFlex.DownloadPdfAsync(credentials, invoice.TrackNumber, cancellationToken);
        if (pdf.IsFailure)
            return pdf;

        var recorded = await ikas.AddOrderInvoiceAsync(
            ikasAccount.Value,
            new IkasOrderInvoiceRecord(
                invoice.ExternalOrderId,
                invoice.InvoiceNumber!,
                invoice.BuyerIsCompany,
                pdf.Value,
                invoice.ViewUrl,
                invoice.TrackNumber
            ),
            cancellationToken
        );
        if (recorded.IsFailure)
        {
            logger.LogWarning("ikas did not record invoice {InvoiceId} ({Error})", invoice.Id, recorded.Error.Code);
            return recorded;
        }

        invoice.MarkRecordedInChannel(timeProvider.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>What PayFlex said, applied to the invoice. Nothing to apply when it said nothing.</summary>
    private void Apply(OrderInvoice invoice, PayFlexAnswer answer, DateTimeOffset now)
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
                invoice.MarkFailed(answer.Code ?? "REFUSED", answer.Reason);
                break;

            // "Never heard of it" means never arrived only of an attempt PayFlex never took in, and only once it has had
            // time to file it. Of one it accepted the inquiry is not believed: the invoice stands there, numbered, and
            // taking it for lost would issue the order a second one.
            case PayFlexOutcome.NotFound when invoice.Status == OrderInvoiceStatus.Pending && now - invoice.AttemptedAt >= ArrivalGrace:
                invoice.MarkNeverArrived();
                break;
            case PayFlexOutcome.NotFound when invoice.Status == OrderInvoiceStatus.Sent:
                logger.LogWarning(
                    "PayFlex accepted invoice {InvoiceId} but cannot find it now ({Code}); it stays sent",
                    invoice.Id,
                    answer.Code
                );
                break;
        }
    }

    private static ChannelOrder ChannelOrderOf(int tenantId, IkasInvoiceSource order) =>
        new(tenantId, MarketplaceChannel.Ikas, order.Id, order.OrderNumber);

    /// <summary>Why an order with an invoice row, not refused, gets no other.</summary>
    private static Error Settled(OrderInvoice invoice) =>
        invoice.Status is OrderInvoiceStatus.Issued or OrderInvoiceStatus.InvoicedElsewhere
            ? InvoicingErrors.AlreadyInvoiced
            : InvoicingErrors.InProgress;

    /// <summary>
    /// What PayFlex's refusal means. A code that blames the account — the password, a prefix — is the account's fault, and
    /// says so: no invoice of the shop's would fare better until it is fixed.
    /// </summary>
    private static Error RefusalOf(OrderInvoice invoice, PayFlexAccount account) =>
        invoice.ErrorCode switch
        {
            { } code when PayFlexCodes.WrongCredentials.Contains(code) => InvoicingErrors.PayFlexCredentialsRejected,
            PayFlexCodes.UnknownPrefix => InvoicingErrors.PayFlexUnknownPrefix(
                invoice.Kind == InvoiceKind.EInvoice ? account.EInvoicePrefix : account.EArchivePrefix
            ),
            _ => InvoicingErrors.PayFlexRejected(invoice.ErrorMessage ?? invoice.ErrorCode ?? "-"),
        };
}
