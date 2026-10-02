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
/// <para><b>Live invoicing is checked here as well</b> as where the shop picks its mode: the test database is restored
/// from production, and a shop's live mode — or a live invoice — arrives with it.</para>
/// </remarks>
public sealed class OrderInvoiceIssuer(
    IApplicationDbContext context,
    IPayFlexClient payFlex,
    IIkasClient ikas,
    IkasCredentialsReader ikasCredentials,
    ISecretProtector protector,
    IOptions<InvoicingOptions> options,
    TimeProvider timeProvider,
    ILogger<OrderInvoiceIssuer> logger
)
{
    /// <summary>How long a sent invoice PayFlex cannot find yet is given before it is taken as never arrived.</summary>
    private static readonly TimeSpan ArrivalGrace = TimeSpan.FromMinutes(2);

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
    /// Invoices <paramref name="order"/> in the shop's mode. A refusal comes back as an error and is kept on the row;
    /// no answer from PayFlex comes back as unavailable, the row left pending for the next look.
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

        var draft = OrderInvoiceDraft.Prepare(settings, order);
        if (draft.IsFailure)
            return Result.Failure<OrderInvoice>(draft.Error);

        var route = await RouteAsync(tenantId, settings, draft.Value.Buyer, cancellationToken);
        if (route.IsFailure)
            return Result.Failure<OrderInvoice>(route.Error);
        var (kind, credentials, mailbox) = route.Value;

        // A refused attempt is attempted again on its own row, with a new track number. Refused means PayFlex said so —
        // or, asked later, had never heard of it — so nothing of it can be standing at PayFlex. An unissuable one was
        // never sent at all.
        var invoice = existing ?? OrderInvoice.Claim(
            tenantId,
            MarketplaceChannel.Ikas,
            order.Id,
            order.OrderNumber,
            settings.Mode,
            kind,
            draft.Value.Buyer.IsCompany,
            origin,
            draft.Value.Plan,
            settings.Seller,
            settings.Carrier
        );
        if (existing is null)
            context.OrderInvoices.Add(invoice);
        else
            existing.Retry(kind, draft.Value.Buyer.IsCompany, origin, draft.Value.Plan, settings.Seller, settings.Carrier);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another tap, tab or the automatic run claimed the order between our read and our write — the unique index
            // refused our insert, or the row version our retry. Theirs stands; tell the caller what it is now.
            context.ChangeTracker.Clear();
            var winner = await FindAsync(tenantId, order.Id, settings.Mode, cancellationToken);
            return Result.Failure<OrderInvoice>(winner is null ? InvoicingErrors.InProgress : Settled(winner));
        }

        var now = timeProvider.GetUtcNow();
        if (credentials is null)
        {
            invoice.IssueAsDemo(now, timeProvider.GetShopToday().Year);
            await context.SaveChangesAsync(cancellationToken);
            return invoice;
        }

        // From here the call runs to the end whatever the caller does: a send abandoned halfway is an invoice whose
        // outcome nobody recorded.
        var sent = await payFlex.SendAsync(
            credentials,
            PayFlexInvoiceComposer.Compose(invoice, draft.Value, settings.PayFlexAccount!, order, mailbox, now),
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
        await RecordInChannelAsync(tenantId, invoice, credentials, CancellationToken.None);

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

        var row = OrderInvoice.Unissuable(tenantId, MarketplaceChannel.Ikas, order.Id, order.OrderNumber, mode, origin, reason);
        context.OrderInvoices.Add(row);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return row;
        }
        catch (DbUpdateException)
        {
            // Claimed meanwhile, by the owner's button: theirs stands.
            context.ChangeTracker.Clear();
            return null;
        }
    }

    /// <summary>
    /// Asks PayFlex what became of a pending or sent invoice and records it — and, once a live invoice is delivered,
    /// records it on the order in ikas if that has not happened yet.
    /// </summary>
    public async Task<Result<OrderInvoice>> RefreshAsync(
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
            {
                invoice.IssueAsDemo(timeProvider.GetUtcNow(), timeProvider.GetShopToday().Year);
                await context.SaveChangesAsync(cancellationToken);
            }

            return invoice;
        }

        if (EnsureAllowed(invoice.Mode) is { IsFailure: true } locked)
            return Result.Failure<OrderInvoice>(locked.Error);

        var credentials = OpenPayFlex(tenantId, settings, invoice.Mode);
        if (credentials.IsFailure)
            return Result.Failure<OrderInvoice>(credentials.Error);

        if (invoice.Status is OrderInvoiceStatus.Pending or OrderInvoiceStatus.Sent)
        {
            var answer = await payFlex.InquireAsync(credentials.Value, invoice.TrackNumber, cancellationToken);
            if (answer.IsFailure)
                return Result.Failure<OrderInvoice>(answer.Error);

            var now = timeProvider.GetUtcNow();

            // Just sent, PayFlex may not have filed it yet: "never heard of it" means never arrived only once it has had
            // time to.
            var justSent = now - (invoice.LastModified ?? invoice.Created) < ArrivalGrace;
            if (!(answer.Value.Outcome == PayFlexOutcome.NotFound && justSent))
            {
                Apply(invoice, answer.Value, now);
                await context.SaveChangesAsync(CancellationToken.None);
            }
        }

        await RecordInChannelAsync(tenantId, invoice, credentials.Value, CancellationToken.None);
        return invoice;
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
    /// short of that is left for the next look: the automatic run asks again.
    /// </summary>
    private async Task RecordInChannelAsync(
        int tenantId,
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
            return;

        var ikasAccount = await ikasCredentials.ReadAsync(tenantId, cancellationToken);
        if (ikasAccount.IsFailure)
            return;

        // Written once, ever: a write ikas took whose answer never reached us would otherwise be written again on the
        // next look — a second invoice on the customer's order. ikas is asked first; one already there is recorded here.
        var current = await ikas.GetOrderAsync(ikasAccount.Value, invoice.ExternalOrderId, cancellationToken);
        if (current.IsFailure)
            return;
        if (current.Value.Invoices.Any(i => string.Equals(i.InvoiceNumber, invoice.InvoiceNumber, StringComparison.Ordinal)))
        {
            invoice.MarkRecordedInChannel(timeProvider.GetUtcNow());
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        var pdf = await payFlex.DownloadPdfAsync(credentials, invoice.TrackNumber, cancellationToken);
        if (pdf.IsFailure)
            return;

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
            return;
        }

        invoice.MarkRecordedInChannel(timeProvider.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>What PayFlex said, applied to the invoice. Nothing to apply when it said nothing.</summary>
    private static void Apply(OrderInvoice invoice, PayFlexAnswer answer, DateTimeOffset now)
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
                invoice.MarkFailed(answer.Code ?? "REFUSED", answer.Reason ?? "PayFlex refused the invoice.");
                break;
            case PayFlexOutcome.NotFound:
                invoice.MarkFailed(answer.Code ?? "NOTFOUND", "PayFlex has no record of this attempt; it never arrived.");
                break;
        }
    }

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
