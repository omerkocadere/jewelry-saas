using System.Text.RegularExpressions;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Domain.Invoicing;

/// <summary>Which of the two electronic invoices the buyer gets.</summary>
public enum InvoiceKind
{
    /// <summary>e-Arşiv: a buyer outside the e-Fatura system — most people, and a company not registered in it.</summary>
    EArchive = 1,

    /// <summary>
    /// e-Fatura: a buyer registered in the e-Fatura system — a company under its VKN, or a person (a sole trader, say)
    /// under their TCKN — delivered to their GİB mailbox.
    /// </summary>
    EInvoice = 2,
}

/// <summary>Who asked for the invoice.</summary>
public enum InvoiceOrigin
{
    Manual = 1,
    Automatic = 2,
}

public enum InvoiceStatus
{
    /// <summary>
    /// Claimed, and sent or about to be — its outcome not known. A call that timed out stays here: the invoice may well
    /// exist at PayFlex, so it is asked about before anything is sent again.
    /// </summary>
    Pending = 1,

    /// <summary>PayFlex accepted it and is delivering it.</summary>
    Sent = 2,

    /// <summary>The invoice exists: delivered (PayFlex), or drawn (the demo).</summary>
    Issued = 3,

    /// <summary>Refused for good. Another attempt may be made.</summary>
    Failed = 4,

    /// <summary>
    /// Cannot be invoiced here as it stands — an order in another currency, or with nothing to invoice. Recorded so the
    /// automatic run does not try it every turn, and so the owner sees it; another attempt may be made.
    /// </summary>
    Unissuable = 5,

    /// <summary>The owner invoiced it elsewhere and said so: off the list of orders left without an invoice.</summary>
    InvoicedElsewhere = 6,

    /// <summary>
    /// The owner held an unresolved order invoice for now: off the list of orders left without an invoice and out of the
    /// automatic run, yet still invoiceable by hand — unlike <see cref="InvoicedElsewhere"/>, which says it needs none.
    /// Refused again, it is unresolved again.
    /// </summary>
    Deferred = 7,
}

/// <summary>What an invoice's status says of the sale it is for.</summary>
public static class InvoiceStatuses
{
    /// <summary>
    /// Refused or unissuable: the sale still has no invoice, another attempt may be made, and the owner has something
    /// to do.
    /// </summary>
    /// <remarks>
    /// Asked of the status, not only of an invoice, because a screen that lists sales reads the status alone and never
    /// the row. Said once: answered in two places, a status added tomorrow would be offered a second invoice by the one
    /// that was not told.
    /// </remarks>
    public static bool IsUnresolved(this InvoiceStatus status) =>
        status is InvoiceStatus.Failed or InvoiceStatus.Unissuable;

    /// <summary>
    /// Another attempt at invoicing the sale may be made: it has no invoice, and the owner has not said it needs none.
    /// Unresolved ones, and the one the owner held for now.
    /// </summary>
    /// <remarks>
    /// Not <see cref="IsUnresolved"/>: a held invoice is off the owner's to-do list, but nothing stops it being issued by
    /// hand — and the paths that issue must agree on that, which is why it is said once, here.
    /// </remarks>
    public static bool MayBeIssued(this InvoiceStatus status) =>
        status is InvoiceStatus.Failed or InvoiceStatus.Unissuable or InvoiceStatus.Deferred;
}

/// <summary>One attempt at invoicing a sale: what goes out, and through which PayFlex account.</summary>
/// <param name="BuyerIsCompany">Billed to a tax number.</param>
/// <param name="Carrier">Who carries an online order's goods; empty for a sale handed over at the counter.</param>
/// <param name="PayFlexInstitutionId">The PayFlex institution it is sent through — null for the demo, which sends nothing.</param>
/// <param name="At">When it is claimed.</param>
public sealed record InvoiceAttempt(
    InvoiceKind Kind,
    bool BuyerIsCompany,
    InvoiceOrigin Origin,
    InvoicePlan Plan,
    SellerIdentity Seller,
    ShippingCarrier Carrier,
    long? PayFlexInstitutionId,
    DateTimeOffset At
);

/// <summary>
/// An invoice for one of the shop's sales — an online order, or a fiş rung up at the counter — and the claim that stops
/// a second one. It carries no personal data: only what it is for, the money and what became of it.
/// </summary>
/// <remarks>
/// <para><b>One source, never two.</b> An invoice is for an order (<see cref="Channel"/> and
/// <see cref="ExternalOrderId"/>) or for a fiş (<see cref="SaleDocumentId"/>); the table refuses a row naming both or
/// neither (<c>InvoiceConfiguration</c>).</para>
/// <para><b>The claim comes first.</b> The row is saved before PayFlex is called, and one sale has one row per mode
/// (a unique index per source): two taps, two tabs, or a tap racing the automatic run cannot both send an invoice — the
/// second insert fails. Demo and test rows never stand in the way of a live one; a live one PayFlex may hold stands in
/// the way of every other, and is read as the sale's invoice from any mode (<c>InvoiceQueries</c>).</para>
/// <para><b>Nothing is sent twice blind.</b> A failed attempt is retried with a new <see cref="TrackNumber"/>, and only
/// once PayFlex said no for good; an attempt whose outcome is unknown stays <see cref="InvoiceStatus.Pending"/>
/// until PayFlex is asked — through the institution it was sent to (<see cref="PayFlexInstitutionId"/>), the only one
/// whose "never heard of it" means anything.</para>
/// <para><b>What was issued is kept with it</b> — the scheme, the figures, the share, the rate, what was sold, the seller
/// and the carrier as they were — so a demo invoice drawn again tomorrow shows today's, whatever the owner changes in the
/// meantime. The lines are not stored: they are the figures, set out by <see cref="InvoicePlan.Lines"/>.</para>
/// </remarks>
public partial class Invoice : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>How long a reason PayFlex gives is kept.</summary>
    public const int ErrorMessageMaxLength = 500;

    /// <summary>Room for PayFlex's codes and ours (<c>Invoicing.Invoice.UnsupportedCurrency</c>).</summary>
    public const int ErrorCodeMaxLength = 64;

    /// <summary>
    /// Ours, not PayFlex's: an attempt PayFlex, asked well after, had no record of (<see cref="MarkNeverArrived"/>). The
    /// screens say it in the user's language — there are no words of PayFlex's to show.
    /// </summary>
    public const string NeverArrivedCode = "Invoicing.PayFlex.NeverArrived";

    /// <summary>Room for the channel's id of an order — ikas's is a UUID.</summary>
    public const int ExternalOrderIdMaxLength = 64;

    /// <summary>Room for an invoice's number — a GİB number is 16 characters, the demo's DEMO-yyyy-nnnnnn fewer.</summary>
    public const int InvoiceNumberMaxLength = 32;

    /// <summary>Room for the number of the sale invoiced (<see cref="SourceNumber"/>) — an order's or a fiş's.</summary>
    public const int SourceNumberMaxLength = 64;

    public int TenantId { get; set; }

    /// <summary>The sales channel of the order invoiced; null for a fiş.</summary>
    public MarketplaceChannel? Channel { get; private set; }

    /// <summary>The channel's id of the order invoiced; null for a fiş.</summary>
    public string? ExternalOrderId { get; private set; }

    /// <summary>The fiş invoiced (<c>SaleDocument</c>); null for an order.</summary>
    public int? SaleDocumentId { get; private set; }

    /// <summary>The number the customer and the shop see: the order's, or the fiş's.</summary>
    public string SourceNumber { get; private set; } = string.Empty;

    /// <summary>
    /// What the sale is called on the invoice itself: an online order by its channel and number — <c>ikas-4545</c>, so a
    /// reader can tell the order's own number from any other — and a fiş by its number. The real invoice and the demo
    /// both print this; the screens keep <see cref="SourceNumber"/>.
    /// </summary>
    public string NumberOnInvoice => Channel is { } channel ? $"{channel.InvoiceToken()}-{SourceNumber}" : SourceNumber;

    /// <summary>Where the sale was made — read off which of the two sources the row names.</summary>
    public InvoiceSourceKind SourceKind =>
        SaleDocumentId is null ? InvoiceSourceKind.ChannelOrder : InvoiceSourceKind.SaleDocument;

    public InvoicingMode Mode { get; private set; }

    /// <summary>
    /// e-Arşiv or e-Fatura, as the invoice was drawn. Means nothing on a row never figured and sent from here
    /// (<see cref="InvoiceStatus.Unissuable"/>, which stores e-Arşiv only because the column takes a value, or
    /// <see cref="InvoiceStatus.InvoicedElsewhere"/>): no screen names it there, and no filter reads it.
    /// </summary>
    public InvoiceKind Kind { get; private set; }

    /// <summary>
    /// Billed to a tax number. Not personal data: the buyer's identity itself is read live — from the channel for an
    /// order, from the customer's card for a fiş.
    /// </summary>
    public bool BuyerIsCompany { get; private set; }

    public InvoiceOrigin Origin { get; private set; }

    public InvoiceStatus Status { get; private set; }

    /// <summary>1 for the first attempt; each retry after a refusal adds one.</summary>
    public int Attempt { get; private set; }

    /// <summary>
    /// This attempt's own number at PayFlex (<c>TrackNumber</c>), sent as the invoice's ETTN too — new for each attempt,
    /// so a retry is never mistaken for the attempt it replaces.
    /// </summary>
    public Guid TrackNumber { get; private set; }

    /// <summary>The invoice's number: PayFlex's (a GİB number), or DEMO-… for the demo. Null until known.</summary>
    public string? InvoiceNumber { get; private set; }

    /// <summary>PayFlex's own id for the invoice.</summary>
    public long? ReferenceNumber { get; private set; }

    /// <summary>Where PayFlex shows the invoice.</summary>
    public string? ViewUrl { get; private set; }

    /// <summary>How the invoice is taxed. Means nothing on a row that was never figured (<see cref="InvoiceStatus.Unissuable"/>).</summary>
    public TaxScheme Scheme { get; private set; } = TaxScheme.GoldSpecialBase;

    /// <summary>What the customer paid, VAT included.</summary>
    public decimal Total { get; private set; }

    /// <summary>The share of the total that is workmanship; null on a standard invoice, which has no such split.</summary>
    public decimal? LaborSharePercent { get; private set; }

    /// <summary>The rate the taxed part carries.</summary>
    public decimal VatPercent { get; private set; } = TaxSchemes.DefaultVatPercent;

    /// <summary>The workmanship without its VAT; zero on a standard invoice.</summary>
    public decimal SpecialBase { get; private set; }

    public decimal VatAmount { get; private set; }

    public SellerIdentity Seller { get; private set; } = new();

    /// <summary>Who carried an online order's goods. Empty for a fiş: nothing was shipped.</summary>
    public ShippingCarrier Carrier { get; private set; } = new();

    /// <summary>What was sold: named in a special-base invoice's note, the lines of a standard one, the one name an exempt invoice's lines carry.</summary>
    public List<InvoicedItem> Items { get; private set; } = [];

    /// <summary>The figures as they were issued, the invoice's lines with them.</summary>
    public InvoicePlan Plan =>
        Scheme == TaxScheme.Standard
            ? StandardPlan.From(VatPercent, Items)
            : new SpecialBasePlan(Scheme, Total, LaborSharePercent ?? 0m, VatPercent, SpecialBase, VatAmount, Items);

    public string? ErrorCode { get; private set; }

    /// <summary>
    /// PayFlex's reason for a refusal, in its own words — any run of 10 or 11 digits (a VKN, a TCKN) masked. Only ever
    /// PayFlex's: null when it gave none, and the screens say what the code means instead.
    /// </summary>
    public string? ErrorMessage { get; private set; }

    public DateTimeOffset? IssuedAt { get; private set; }

    /// <summary>
    /// The PayFlex institution this attempt was sent through — the only one that can say what became of it. Null for the
    /// demo, and for an order never sent.
    /// </summary>
    public long? PayFlexInstitutionId { get; private set; }

    /// <summary>
    /// When this attempt was claimed — the earliest PayFlex can have heard of it. Its own column rather than
    /// <c>LastModified</c>, which every look at the invoice moves (<see cref="CheckedAt"/>).
    /// </summary>
    public DateTimeOffset AttemptedAt { get; private set; }

    /// <summary>
    /// When PayFlex — or, for a delivered live invoice, ikas — was last asked what became of this attempt, by the
    /// automatic run or the owner's button. The run asks the longest-unasked first, so no invoice that never settles can
    /// keep the rest from being asked.
    /// </summary>
    public DateTimeOffset? CheckedAt { get; private set; }

    /// <summary>When the invoice was recorded on the order in the channel (ikas). Live invoices only.</summary>
    public DateTimeOffset? ChannelRecordedAt { get; private set; }

    /// <summary>
    /// What the row was — refused, unissuable or held — before the owner said the order was invoiced elsewhere, so a press
    /// made by mistake puts it back as it was (<see cref="UndoInvoicedElsewhere"/>). Set exactly while the row is
    /// <see cref="InvoiceStatus.InvoicedElsewhere"/>; the table checks it.
    /// </summary>
    public InvoiceStatus? StatusBeforeElsewhere { get; private set; }

    /// <summary>
    /// What the channel last said became of the order — cancelled or refunded, all or in part. Recorded whatever the
    /// invoice's status, because the order is the channel's to change at any time; only an invoice that exists
    /// (<see cref="InvoiceStatus.Sent"/> or <see cref="InvoiceStatus.Issued"/>) is warned of or listed for it. Null for a
    /// fiş, and for an order the channel has not closed.
    /// </summary>
    public OrderClosure? ChannelClosure { get; private set; }

    /// <summary>When the channel closed the order (as of the closure now recorded) — the moment it was noticed here.</summary>
    public DateTimeOffset? ChannelClosedAt { get; private set; }

    /// <summary>When the owner was told of the closure now recorded. Null until they are, and again when it changes.</summary>
    public DateTimeOffset? ClosureNotifiedAt { get; private set; }

    /// <summary>When the owner marked the closure now recorded as dealt with. Null until then, and again when it changes.</summary>
    public DateTimeOffset? ClosureHandledAt { get; private set; }

    public byte[] RowVersion { get; set; } = [];

    private Invoice() { }

    /// <summary>
    /// A first attempt at invoicing a sale, claimed before anything is sent. The shop is named by the source: the
    /// automatic run has no signed-in shop to take it from.
    /// </summary>
    public static Invoice Claim(InvoiceSource source, InvoicingMode mode, InvoiceAttempt attempt)
    {
        var invoice = For(source, mode);
        invoice.Begin(attempt);
        return invoice;
    }

    /// <summary>
    /// A sale that cannot be invoiced as it stands, recorded with why (<paramref name="reason"/>'s code) — so the run
    /// leaves it alone and the owner sees it. Carries no figures: there is no invoice to figure.
    /// </summary>
    public static Invoice Unissuable(
        InvoiceSource source,
        InvoicingMode mode,
        InvoiceOrigin origin,
        Error reason,
        DateTimeOffset now
    )
    {
        var invoice = For(source, mode);
        invoice.Kind = InvoiceKind.EArchive;
        invoice.Origin = origin;
        invoice.Status = InvoiceStatus.Unissuable;
        invoice.Attempt = 1;
        invoice.TrackNumber = Guid.CreateVersion7();
        invoice.AttemptedAt = now;
        invoice.ErrorCode = Code(reason.Code);
        return invoice;
    }

    /// <summary>A row for <paramref name="source"/> in <paramref name="mode"/> — the two things about it that never change.</summary>
    private static Invoice For(InvoiceSource source, InvoicingMode mode) =>
        new()
        {
            TenantId = source.TenantId,
            Channel = source.Channel,
            ExternalOrderId = source.ExternalOrderId,
            SaleDocumentId = source.SaleDocumentId,
            SourceNumber = source.Number,
            Mode = mode,
        };

    /// <summary>
    /// Another attempt after PayFlex refused this one for good, or the order could not be invoiced, or the owner held it
    /// — re-figured, with a new track number.
    /// </summary>
    public void Retry(InvoiceAttempt attempt)
    {
        if (!Status.MayBeIssued())
            throw new InvalidOperationException(
                $"Only a refused, unissuable or held invoice is attempted again; this one is {Status}."
            );

        Begin(attempt);
    }

    /// <summary>PayFlex accepted the invoice and is delivering it.</summary>
    public void MarkSent(string? invoiceNumber, long? referenceNumber, string? viewUrl)
    {
        EnsureStatus(InvoiceStatus.Pending, InvoiceStatus.Sent);
        Status = InvoiceStatus.Sent;
        InvoiceNumber = invoiceNumber ?? InvoiceNumber;
        ReferenceNumber = referenceNumber ?? ReferenceNumber;
        ViewUrl = viewUrl ?? ViewUrl;
    }

    /// <summary>PayFlex reports the invoice delivered.</summary>
    public void MarkIssued(DateTimeOffset at, string? invoiceNumber, string? viewUrl)
    {
        EnsureStatus(InvoiceStatus.Pending, InvoiceStatus.Sent);
        Status = InvoiceStatus.Issued;
        IssuedAt = at;
        InvoiceNumber = invoiceNumber ?? InvoiceNumber;
        ViewUrl = viewUrl ?? ViewUrl;
    }

    /// <summary>
    /// The demo's invoice: numbered from this row's id, so it needs no counter and never looks like a GİB number.
    /// </summary>
    /// <param name="shopYear">The year at the shop — the number carries it.</param>
    public void IssueAsDemo(DateTimeOffset at, int shopYear)
    {
        if (Mode != InvoicingMode.Simulation)
            throw new InvalidOperationException("Only the demo issues an invoice by itself.");
        if (Id <= 0)
            throw new InvalidOperationException("A demo invoice is numbered from its saved row.");

        EnsureStatus(InvoiceStatus.Pending);
        Status = InvoiceStatus.Issued;
        IssuedAt = at;
        InvoiceNumber = $"DEMO-{shopYear}-{Id:D6}";
    }

    /// <summary>
    /// PayFlex refused the invoice for good — at the send, or later, on its way to the buyer or to GİB. The
    /// <paramref name="code"/> and <paramref name="reason"/> are PayFlex's own, each null when it gave none.
    /// </summary>
    public void MarkFailed(string? code, string? reason)
    {
        EnsureStatus(InvoiceStatus.Pending, InvoiceStatus.Sent);
        Status = InvoiceStatus.Failed;
        ErrorCode = code is null ? null : Code(code);
        ErrorMessage = reason is null ? null : Masked(reason);
    }

    /// <summary>
    /// PayFlex, asked well after the send, has no record of this attempt: it never arrived, and another may be made.
    /// Only ever said of a pending attempt — one PayFlex accepted exists there, numbered, whatever an inquiry answers, and
    /// taking it for lost would issue the order a second legal invoice.
    /// </summary>
    public void MarkNeverArrived()
    {
        EnsureStatus(InvoiceStatus.Pending);
        Status = InvoiceStatus.Failed;
        ErrorCode = NeverArrivedCode;
        ErrorMessage = null;
    }

    /// <summary>PayFlex, or ikas, was asked what became of the invoice — whatever it answered.</summary>
    public void MarkChecked(DateTimeOffset at) => CheckedAt = at;

    /// <summary>
    /// The owner invoiced the order elsewhere — off the list of orders left without an invoice, and never invoiced from
    /// here while it stays so.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The invoice is a fiş's — it is issued or not at the counter, with no list of orders to leave — or the sale is not
    /// one another attempt could be made at (<see cref="InvoiceStatuses.MayBeIssued"/>).
    /// </exception>
    public void MarkInvoicedElsewhere()
    {
        EnsureOrder("marked as invoiced elsewhere");
        if (!Status.MayBeIssued())
            throw new InvalidOperationException($"The invoice is {Status}; only a sale still without one is invoiced elsewhere.");

        StatusBeforeElsewhere = Status;
        Status = InvoiceStatus.InvoicedElsewhere;
    }

    /// <summary>
    /// The owner holds an order left without an invoice for now: off the list and out of the automatic run, but still
    /// invoiceable by hand. What PayFlex said, or why it could not be invoiced, stays on the row.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The invoice is a fiş's — its screens know no hold, and would show it settled while it may still be issued — or it
    /// is not left unresolved (<see cref="InvoiceStatuses.IsUnresolved"/>).
    /// </exception>
    public void Defer()
    {
        EnsureOrder("held");
        if (!Status.IsUnresolved())
            throw new InvalidOperationException($"The invoice is {Status}; only an unresolved one is held.");

        Status = InvoiceStatus.Deferred;
    }

    /// <summary>
    /// The mark was a mistake: the order is back where it was — refused, unissuable or held — with what PayFlex said or
    /// why it could not be invoiced. Nothing left the shop when it was marked, so nothing is taken back anywhere else.
    /// </summary>
    public void UndoInvoicedElsewhere()
    {
        EnsureStatus(InvoiceStatus.InvoicedElsewhere);
        Status =
            StatusBeforeElsewhere
            ?? throw new InvalidOperationException("An invoice marked as invoiced elsewhere keeps what it was before.");
        StatusBeforeElsewhere = null;
    }

    /// <summary>Refused or unissuable: the order still has no invoice, and the owner has something to do.</summary>
    public bool IsUnresolved => Status.IsUnresolved();

    /// <summary>
    /// The order has no invoice and the channel cancelled or refunded all of it: none is needed, so nothing that answers
    /// for a missing one — the hold, "invoiced elsewhere" — applies. An order closed in part still needs its invoice.
    /// </summary>
    public bool NeedsNoInvoice => Status.MayBeIssued() && ChannelClosure is { } closure && closure.IsFull();

    /// <summary>
    /// The channel says the order was cancelled or refunded, all or in part. News — no closure was recorded, or a
    /// different one — and the owner is to be told afresh: the closure's moment is <paramref name="at"/>, and the warning
    /// and the hand-off start over. The same closure already recorded changes nothing, so asking the channel again every
    /// turn is harmless.
    /// </summary>
    public void RecordClosure(OrderClosure closure, DateTimeOffset at)
    {
        if (ChannelClosure == closure)
            return;

        ChannelClosure = closure;
        ChannelClosedAt = at;
        ClosureNotifiedAt = null;
        ClosureHandledAt = null;
    }

    /// <summary>The owner was told of the closure now recorded.</summary>
    public void MarkClosureNotified(DateTimeOffset at) => ClosureNotifiedAt = at;

    /// <summary>The owner dealt with the closure now recorded — a credit note issued, or nothing to do.</summary>
    /// <exception cref="InvalidOperationException">There is no closure of an issued invoice to deal with.</exception>
    public void MarkClosureHandled(DateTimeOffset at)
    {
        if (!InClosureTab)
            throw new InvalidOperationException("Only the closure of an invoice that was sent is dealt with.");

        ClosureHandledAt = at;
    }

    /// <summary>
    /// The channel closed the order of an invoice that exists, and the owner has neither been told nor dealt with it yet —
    /// one already marked handled is not news. The closure check's query (<c>InClosureTab</c> and not told) is this.
    /// </summary>
    public bool NeedsClosureWarning => InClosureTab && ClosureNotifiedAt is null;

    /// <summary>The channel closed the order of an invoice that exists, and the owner has not dealt with it yet.</summary>
    public bool InClosureTab => HasClosedInvoice && ClosureHandledAt is null;

    /// <summary>
    /// A closure with an invoice to answer for: one still being delivered or delivered. A refused, held or unissuable
    /// order has no invoice, so nothing stands at GİB for the closure to contradict.
    /// </summary>
    private bool HasClosedInvoice => ChannelClosure is not null && Status is InvoiceStatus.Sent or InvoiceStatus.Issued;

    /// <summary>The invoice was recorded on the order in the channel.</summary>
    /// <exception cref="InvalidOperationException">The invoice is for a fiş: there is no channel to record it in.</exception>
    public void MarkRecordedInChannel(DateTimeOffset at)
    {
        EnsureOrder("recorded in a sales channel");
        EnsureStatus(InvoiceStatus.Issued);
        ChannelRecordedAt = at;
    }

    private static string Code(string code) => code.Length <= ErrorCodeMaxLength ? code : code[..ErrorCodeMaxLength];

    /// <summary>Any run of 10 or 11 digits — a VKN, a TCKN — masked, and the whole cut to <see cref="ErrorMessageMaxLength"/>.</summary>
    public static string Masked(string reason)
    {
        var masked = IdentityNumber().Replace(reason, "***").Trim();
        return masked.Length <= ErrorMessageMaxLength ? masked : masked[..ErrorMessageMaxLength];
    }

    private void Begin(InvoiceAttempt attempt)
    {
        var plan = attempt.Plan;
        Kind = attempt.Kind;
        BuyerIsCompany = attempt.BuyerIsCompany;
        Origin = attempt.Origin;
        Status = InvoiceStatus.Pending;
        Attempt++;
        TrackNumber = Guid.CreateVersion7();
        PayFlexInstitutionId = attempt.PayFlexInstitutionId;
        AttemptedAt = attempt.At;
        CheckedAt = null;
        InvoiceNumber = null;
        ReferenceNumber = null;
        ViewUrl = null;
        ErrorCode = null;
        ErrorMessage = null;
        Scheme = plan.Scheme;
        Total = plan.Total;
        VatPercent = plan.VatPercent;
        VatAmount = plan.Vat;
        Items = [.. plan.Items];
        (LaborSharePercent, SpecialBase) = plan is SpecialBasePlan special
            ? (special.LaborSharePercent, special.SpecialBase)
            : ((decimal?)null, 0m);
        Seller = attempt.Seller;
        Carrier = attempt.Carrier;
    }

    private void EnsureOrder(string step)
    {
        if (SourceKind != InvoiceSourceKind.ChannelOrder)
            throw new InvalidOperationException($"Only an order's invoice is {step}.");
    }

    private void EnsureStatus(params ReadOnlySpan<InvoiceStatus> allowed)
    {
        if (!allowed.Contains(Status))
            throw new InvalidOperationException($"The invoice is {Status}; this step does not follow from it.");
    }

    [GeneratedRegex(@"(?<!\d)\d{10,11}(?!\d)")]
    private static partial Regex IdentityNumber();
}
