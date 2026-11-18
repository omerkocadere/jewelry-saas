namespace KuyumSmart.Domain.Invoicing;

/// <summary>Where a tenant's invoices go — and so whether any of them is a real one.</summary>
public enum InvoicingMode
{
    /// <summary>Nothing leaves KuyumSmart: the invoice is figured, numbered DEMO-… and drawn as a watermarked PDF.</summary>
    Simulation = 1,

    /// <summary>PayFlex's test environment: a real call, a real-looking invoice, nothing reaching GİB.</summary>
    PayFlexTest = 2,

    /// <summary>Real invoices. Locked by the server unless it allows live invoicing.</summary>
    PayFlexLive = 3,
}

/// <summary>
/// Why the automatic run stopped for a tenant — each the owner's to fix. Whatever the owner saves next lifts it, and
/// the run tries again; still broken, it stops again and says so again.
/// </summary>
public enum AutoIssueHalt
{
    /// <summary>PayFlex refused the account itself — its password, its institution, a prefix.</summary>
    PayFlexAccount = 1,

    /// <summary>ikas no longer accepts the saved connection, or there is none.</summary>
    IkasConnection = 2,

    /// <summary>The rule, the seller or the carrier is unfinished.</summary>
    Settings = 3,
}

/// <summary>The PayFlex environment an account belongs to — a test account and a tenant's real one are different accounts.</summary>
public enum PayFlexEnvironment
{
    Test = 1,
    Live = 2,
}

/// <summary>The seller block every invoice prints — the tenant as the tax office knows it.</summary>
/// <remarks>Mapped as columns on the settings row and copied, as JSON, onto every invoice issued under it.</remarks>
public sealed record SellerIdentity
{
    /// <summary>Trade name (<i>unvan</i>).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>VKN (10 digits), or a sole trader's TCKN (11).</summary>
    public string TaxNumber { get; init; } = string.Empty;

    public string TaxOffice { get; init; } = string.Empty;

    public string AddressLine { get; init; } = string.Empty;

    public string District { get; init; } = string.Empty;

    public string City { get; init; } = string.Empty;

    public string? Phone { get; init; }

    public string? Email { get; init; }

    /// <summary>
    /// The online store's address — an e-Arşiv internet sale must name the site it was made on. Empty for a tenant that
    /// only sells over the counter.
    /// </summary>
    public string WebAddress { get; init; } = string.Empty;

    /// <summary>Everything no invoice can be issued without — wherever the sale was made.</summary>
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(Title)
        && !string.IsNullOrWhiteSpace(TaxNumber)
        && !string.IsNullOrWhiteSpace(TaxOffice)
        && !string.IsNullOrWhiteSpace(AddressLine)
        && !string.IsNullOrWhiteSpace(District)
        && !string.IsNullOrWhiteSpace(City);

    /// <summary>The site an internet sale's invoice has to name is set.</summary>
    public bool HasWebAddress => !string.IsNullOrWhiteSpace(WebAddress);
}

/// <summary>The cargo company that carries the tenant's online orders.</summary>
/// <remarks>
/// An e-Arşiv internet sale names who carried the goods (GİB; PayFlex refuses one without: "İnternet Satış faturalarında
/// 'Taşıyıcı bilgileri' zorunludur"). A tenant ships with one company as a rule, so it is set once.
/// </remarks>
public sealed record ShippingCarrier
{
    /// <summary>The carrier's trade name — or, for a person, their full name.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The carrier's VKN (10 digits), or a person's TCKN (11).</summary>
    public string TaxNumber { get; init; } = string.Empty;

    public bool IsComplete => !string.IsNullOrWhiteSpace(Title) && !string.IsNullOrWhiteSpace(TaxNumber);
}

/// <summary>A PayFlex account as PayFlex confirmed it, without its password.</summary>
/// <remarks>
/// PayFlex keeps e-Arşiv prefixes apart for internet sales and for normal ones, and refuses an invoice numbered from
/// the wrong kind — so a tenant that sells both ways has one of each, and one that sells one way has only that one.
/// </remarks>
/// <param name="OnlineEArchivePrefix">The three letters the e-Arşiv invoices of online orders start with — an internet-sale prefix. Null for a tenant with no online orders.</param>
/// <param name="CounterEArchivePrefix">The three letters the e-Arşiv invoices of counter sales start with — a normal-sale prefix. Null for a tenant that invoices no fiş.</param>
/// <param name="EInvoicePrefix">The three letters e-Fatura invoice numbers start with, wherever the sale was made.</param>
/// <param name="EInvoiceSenderAlias">The sender unit (<i>gönderici birim</i>) the tenant's e-Fatura invoices go out under.</param>
/// <param name="EArchiveSenderAlias">The sender unit the tenant's e-Arşiv invoices go out under: its own, not the e-Fatura one.</param>
public sealed record PayFlexAccount(
    PayFlexEnvironment Environment,
    long InstitutionId,
    string Username,
    string? OnlineEArchivePrefix,
    string? CounterEArchivePrefix,
    string EInvoicePrefix,
    string EInvoiceSenderAlias,
    string EArchiveSenderAlias
)
{
    /// <summary>
    /// The prefix an invoice of <paramref name="kind"/> is numbered from, for a sale made at <paramref name="source"/> —
    /// or null when the tenant has none for it, and the invoice cannot go out through this account.
    /// </summary>
    public string? PrefixFor(InvoiceKind kind, InvoiceSourceKind source) =>
        (kind, source) switch
        {
            (InvoiceKind.EInvoice, _) => EInvoicePrefix,
            (_, InvoiceSourceKind.ChannelOrder) => OnlineEArchivePrefix,
            _ => CounterEArchivePrefix,
        };

    /// <summary>The sender unit an invoice of <paramref name="kind"/> goes out under — each kind has its own.</summary>
    public string SenderAliasFor(InvoiceKind kind) =>
        kind == InvoiceKind.EInvoice ? EInvoiceSenderAlias : EArchiveSenderAlias;

    /// <summary>
    /// The prefix an invoice of <paramref name="kind"/> is numbered from, for a sale made at <paramref name="source"/> —
    /// or the refusal that says which one the account is missing.
    /// </summary>
    /// <remarks>
    /// <see cref="PrefixFor"/> for whoever must refuse the invoice when there is none: the preview, before the button is
    /// pressed, and the issue, before anything is claimed. Which refusal goes with which missing prefix is said here,
    /// beside the rule that picks the prefix, so the two cannot name different ones. Only an e-Arşiv prefix can be
    /// missing — an account always has its e-Fatura one — so the refusal is by where the sale was made.
    /// </remarks>
    public Result<string> RequirePrefix(InvoiceKind kind, InvoiceSourceKind source)
    {
        if (PrefixFor(kind, source) is { } prefix)
            return prefix;

        return Result.Failure<string>(
            source == InvoiceSourceKind.SaleDocument
                ? InvoicingErrors.PayFlexCounterPrefixMissing
                : InvoicingErrors.PayFlexOnlinePrefixMissing
        );
    }
}

/// <summary>A tenant's invoicing: the rule, the seller, where the invoices go, and whether the system issues its online orders' by itself.</summary>
/// <remarks>
/// <para><b>One row per tenant</b>, created the first time the owner saves. Its own table rather than columns on
/// <c>TenantSettings</c>: it holds a third party's credentials, like <c>MarketplaceConnection</c>, and is hard-deleted
/// with the tenant for the same reason.</para>
/// <para><b>Changing the mode always switches automatic invoicing off.</b> An invoice's mode is part of what makes it
/// unique, so a tenant moving from the demo to live invoicing with the automatic run still on would have every order
/// since it was switched on invoiced again — orders the tenant had invoiced elsewhere. Switching it back on starts from
/// that moment.</para>
/// </remarks>
public class InvoicingSettings : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public InvoicingMode Mode { get; private set; } = InvoicingMode.Simulation;

    /// <summary>
    /// The share of a gold or silver sale's total that is workmanship, VAT included. Null until the owner sets it. The
    /// automatic run invoices an online order at exactly this; an order the owner issues by hand, and a fiş, start from
    /// it, and may be issued at another.
    /// </summary>
    public decimal? LaborSharePercent { get; private set; }

    /// <summary>
    /// What an online order's invoice calls what was sold — one name for every order, on both of its lines, in place of the
    /// products the buyer chose. Empty for a tenant with no online orders.
    /// </summary>
    public string OnlineItemName { get; private set; } = TaxSchemes.DefaultOnlineItemName;

    public SellerIdentity Seller { get; private set; } = new();

    public ShippingCarrier Carrier { get; private set; } = new();

    /// <summary>The PayFlex account saved, if any.</summary>
    public PayFlexAccount? PayFlexAccount { get; private set; }

    /// <summary>The PayFlex password, encrypted (<c>ISecretProtector</c>). Opened only to call PayFlex; never read back to a screen.</summary>
    public string? PayFlexProtectedPassword { get; private set; }

    /// <summary>When PayFlex last accepted the saved account — set only by a successful save.</summary>
    public DateTimeOffset? PayFlexVerifiedAt { get; private set; }

    public bool AutoIssueEnabled { get; private set; }

    /// <summary>
    /// Only orders placed from here are invoiced by the system — the ones before may have been invoiced in another
    /// program. The moment automatic invoicing was switched on, or the start of a day the owner chose before it
    /// (<see cref="SetAutoIssue"/>). Null while it is off.
    /// </summary>
    public DateTimeOffset? AutoIssueSince { get; private set; }

    /// <summary>When automatic invoicing was last switched on. Null while it is off.</summary>
    public DateTimeOffset? AutoIssueSwitchedOnAt { get; private set; }

    /// <summary>
    /// The automatic run has looked at every order paid in ikas up to here: the next one reads from this point, less an
    /// overlap. Moved only by a run that got through all it found — one stopped halfway reads the same orders again, and
    /// the invoices already claimed are skipped. Starts at <see cref="AutoIssueSince"/>, so an order placed from a day
    /// chosen before the switch and paid since is read on the first turn. Null while automatic invoicing is off.
    /// </summary>
    public DateTimeOffset? AutoIssueCheckedUntil { get; private set; }

    /// <summary>
    /// The last moment the run is known to have been on and looking: the checkpoint, or the switch when no turn has
    /// got through since — a checkpoint started on a chosen day says nothing about whether the run is running.
    /// </summary>
    public DateTimeOffset? AutoIssueLookedAt =>
        AutoIssueSwitchedOnAt > AutoIssueCheckedUntil ? AutoIssueSwitchedOnAt : AutoIssueCheckedUntil;

    /// <summary>
    /// The closure check has asked ikas about every order changed up to here: the next one reads from this point, less an
    /// overlap. Its own watermark, not <see cref="AutoIssueCheckedUntil"/>: that one is cleared whenever automatic
    /// invoicing is switched off or the mode changes, while a closure matters to an invoice however it was made. Moved
    /// only by a check that got through everything it found. Null until the first check.
    /// </summary>
    public DateTimeOffset? ClosuresCheckedUntil { get; private set; }

    /// <summary>Why the automatic run stopped for the tenant, while it has. Null while it runs.</summary>
    public AutoIssueHalt? AutoIssueHalt { get; private set; }

    public DateTimeOffset? AutoIssueHaltedAt { get; private set; }

    /// <summary>
    /// How often the automatic run takes a turn. The one figure the job's schedule, the run's own pacing and
    /// <see cref="AutoIssueStalled"/> are written from — a screen that kept a copy of it judged the run by a schedule the
    /// server had since changed, on a clock that was not the server's.
    /// </summary>
    public static readonly TimeSpan AutoIssueEvery = TimeSpan.FromMinutes(5);

    /// <summary>Three turns with nothing got through, and the run is not running.</summary>
    private static readonly TimeSpan AutoIssueStalledAfter = 3 * AutoIssueEvery;

    /// <summary>
    /// The automatic run is on, nothing has halted it, and it has still not got through a turn for three turns' time:
    /// it is not running, and not for anything the owner was told of.
    /// </summary>
    /// <remarks>
    /// A halt is not a stall — the owner was told what stopped the run and what to fix. This is what is left: the
    /// server's own switch off, a subscription that no longer lets the tenant act, PayFlex or ikas not answering turn
    /// after turn. None of them is written on the tenant's row, so the row's checkpoint standing still is how it shows.
    /// </remarks>
    public bool AutoIssueStalled(DateTimeOffset now) =>
        AutoIssueEnabled
        && AutoIssueHalt is null
        && AutoIssueLookedAt is { } lookedAt
        && now - lookedAt > AutoIssueStalledAfter;

    /// <summary>
    /// An invoice for a sale made at <paramref name="source"/> could be issued under these settings now, in their mode.
    /// </summary>
    /// <remarks>
    /// Every invoice needs the seller. An online order needs the rest as well: its share starts from the tenant's,
    /// which the automatic run applies to it as it stands, it is named by the tenant's own word for what it sold, and
    /// an internet sale names the site and who carried the goods. A fiş needs none of the three —
    /// nothing was shipped, there is no site, and its share is asked for when it is invoiced.
    /// </remarks>
    public Result CanIssue(InvoiceSourceKind source)
    {
        if (!Seller.IsComplete)
            return Result.Failure(InvoicingErrors.SettingsIncomplete);

        if (
            source == InvoiceSourceKind.ChannelOrder
            && (
                LaborSharePercent is null
                || string.IsNullOrWhiteSpace(OnlineItemName)
                || !Seller.HasWebAddress
                || !Carrier.IsComplete
            )
        )
            return Result.Failure(InvoicingErrors.SettingsIncomplete);

        return EnvironmentOf(Mode) is { } environment && PayFlexAccount?.Environment != environment
            ? Result.Failure(InvoicingErrors.PayFlexAccountMissing)
            : Result.Success();
    }

    /// <param name="laborSharePercent">Null for a tenant that has not set one — it sells nothing by the share, or types it per invoice.</param>
    /// <param name="onlineItemName">Empty for a tenant that sells nothing online.</param>
    /// <param name="carrier">Empty for a tenant that ships nothing.</param>
    public void UpdateRule(
        decimal? laborSharePercent,
        string onlineItemName,
        SellerIdentity seller,
        ShippingCarrier carrier
    )
    {
        LiftAutoIssueHalt();
        LaborSharePercent = laborSharePercent;
        OnlineItemName = onlineItemName;
        Seller = seller;
        Carrier = carrier;
    }

    /// <summary>
    /// The tenant's invoices could be moved to <paramref name="mode"/>: a PayFlex mode needs an account for its
    /// environment, and the demo needs nothing.
    /// </summary>
    /// <remarks>
    /// Asked by <see cref="ChangeMode"/>, and ahead of it by whoever lists the modes a tenant may be offered — the same
    /// answer, so nothing is offered that the change would refuse. Whether the server allows live invoicing at all is
    /// the caller's to ask — the server's switch is not the tenant's.
    /// </remarks>
    public Result CanChangeModeTo(InvoicingMode mode) =>
        EnvironmentOf(mode) is { } environment && PayFlexAccount?.Environment != environment
            ? Result.Failure(InvoicingErrors.PayFlexAccountMissing)
            : Result.Success();

    /// <summary>Moves the tenant's invoices to <paramref name="mode"/>, where <see cref="CanChangeModeTo"/> lets it.</summary>
    public Result ChangeMode(InvoicingMode mode)
    {
        if (CanChangeModeTo(mode) is { IsFailure: true } refused)
            return refused;

        SwitchMode(mode);
        return Result.Success();
    }

    /// <summary>
    /// Switches automatic invoicing on or off. On, it invoices the orders placed from <paramref name="from"/> — a moment
    /// the owner chose before <paramref name="now"/> — or, with none, from <paramref name="now"/>.
    /// </summary>
    /// <remarks>How far back may be chosen is the request's rule, not the tenant's; a moment after now is
    /// now.</remarks>
    public Result SetAutoIssue(bool enabled, DateTimeOffset now, DateTimeOffset? from = null)
    {
        if (enabled == AutoIssueEnabled)
            return Result.Success();

        // The run invoices online orders and nothing else.
        if (enabled && CanIssue(InvoiceSourceKind.ChannelOrder) is { IsFailure: true } notReady)
            return notReady;

        var since = from is { } chosen && chosen < now ? chosen : now;
        AutoIssueEnabled = enabled;
        AutoIssueSince = enabled ? since : null;
        AutoIssueSwitchedOnAt = enabled ? now : null;
        AutoIssueCheckedUntil = enabled ? since : null;
        LiftAutoIssueHalt();
        return Result.Success();
    }

    /// <summary>The run got through every order paid up to <paramref name="checkedUntil"/>. Never moves back.</summary>
    public void AdvanceAutoIssue(DateTimeOffset checkedUntil)
    {
        if (AutoIssueEnabled && (AutoIssueCheckedUntil is null || checkedUntil > AutoIssueCheckedUntil))
            AutoIssueCheckedUntil = checkedUntil;
    }

    /// <summary>The closure check got through every order changed up to <paramref name="checkedUntil"/>. Never moves back.</summary>
    public void AdvanceClosureCheck(DateTimeOffset checkedUntil)
    {
        if (ClosuresCheckedUntil is null || checkedUntil > ClosuresCheckedUntil)
            ClosuresCheckedUntil = checkedUntil;
    }

    /// <summary>The run stops for the tenant until the owner fixes <paramref name="reason"/>.</summary>
    /// <returns>True when this is news — not already stopped for it — so the owner is told once, not every turn.</returns>
    public bool HaltAutoIssue(AutoIssueHalt reason, DateTimeOffset now)
    {
        if (AutoIssueHalt == reason)
            return false;

        AutoIssueHalt = reason;
        AutoIssueHaltedAt = now;
        return true;
    }

    /// <summary>The owner saved something: the run tries again. Reconnecting ikas counts too.</summary>
    public void LiftAutoIssueHalt()
    {
        AutoIssueHalt = null;
        AutoIssueHaltedAt = null;
    }

    /// <summary>A PayFlex account PayFlex has just accepted. One for another environment than the mode's sends the tenant back to the demo.</summary>
    public void SetPayFlexAccount(PayFlexAccount account, string protectedPassword, DateTimeOffset verifiedAt)
    {
        LiftAutoIssueHalt();
        PayFlexAccount = account;
        PayFlexProtectedPassword = protectedPassword;
        PayFlexVerifiedAt = verifiedAt;

        if (EnvironmentOf(Mode) is { } environment && environment != account.Environment)
            SwitchMode(InvoicingMode.Simulation);
    }

    /// <summary>Forgets the PayFlex account. A tenant invoicing through it goes back to the demo.</summary>
    public void ClearPayFlexAccount()
    {
        PayFlexAccount = null;
        PayFlexProtectedPassword = null;
        PayFlexVerifiedAt = null;

        if (EnvironmentOf(Mode) is not null)
            SwitchMode(InvoicingMode.Simulation);
    }

    /// <summary>The PayFlex environment a mode sends invoices to — none for the demo.</summary>
    public static PayFlexEnvironment? EnvironmentOf(InvoicingMode mode) =>
        mode switch
        {
            InvoicingMode.PayFlexTest => PayFlexEnvironment.Test,
            InvoicingMode.PayFlexLive => PayFlexEnvironment.Live,
            _ => null,
        };

    /// <summary>
    /// Where the encrypted password belongs — its associated data. The same ciphertext copied into another tenant's row
    /// will not open there.
    /// </summary>
    public static string SecretPurpose(int tenantId) => $"invoicing-payflex:{tenantId}";

    private void SwitchMode(InvoicingMode mode)
    {
        if (mode != Mode)
        {
            AutoIssueEnabled = false;
            AutoIssueSince = null;
            AutoIssueSwitchedOnAt = null;
            AutoIssueCheckedUntil = null;
            LiftAutoIssueHalt();
        }

        Mode = mode;
    }
}
