namespace KuyumSmart.Domain.Invoicing;

/// <summary>Where a shop's invoices go — and so whether any of them is a real one.</summary>
public enum InvoicingMode
{
    /// <summary>Nothing leaves KuyumSmart: the invoice is figured, numbered DEMO-… and drawn as a watermarked PDF.</summary>
    Simulation = 1,

    /// <summary>PayFlex's test environment: a real call, a real-looking invoice, nothing reaching GİB.</summary>
    PayFlexTest = 2,

    /// <summary>Real invoices. Locked by the server unless it allows live invoicing.</summary>
    PayFlexLive = 3,
}

/// <summary>The PayFlex environment an account belongs to — a test account and a shop's real one are different accounts.</summary>
/// <summary>
/// Why the automatic run stopped for a shop — each the owner's to fix. Whatever the owner saves next lifts it, and the
/// run tries again; still broken, it stops again and says so again.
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

public enum PayFlexEnvironment
{
    Test = 1,
    Live = 2,
}

/// <summary>The seller block every invoice prints — the shop as the tax office knows it.</summary>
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

    /// <summary>The online store's address — an e-Arşiv internet sale must name the site it was made on.</summary>
    public string WebAddress { get; init; } = string.Empty;

    /// <summary>Everything an invoice cannot be issued without.</summary>
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(Title)
        && !string.IsNullOrWhiteSpace(TaxNumber)
        && !string.IsNullOrWhiteSpace(TaxOffice)
        && !string.IsNullOrWhiteSpace(AddressLine)
        && !string.IsNullOrWhiteSpace(District)
        && !string.IsNullOrWhiteSpace(City)
        && !string.IsNullOrWhiteSpace(WebAddress);
}

/// <summary>The cargo company that carries the shop's online orders.</summary>
/// <remarks>
/// An e-Arşiv internet sale names who carried the goods (GİB; PayFlex refuses one without: "İnternet Satış faturalarında
/// 'Taşıyıcı bilgileri' zorunludur"). A shop ships with one company as a rule, so it is set once.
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
/// <param name="EArchivePrefix">The three letters e-Arşiv invoice numbers start with.</param>
/// <param name="EInvoicePrefix">The three letters e-Fatura invoice numbers start with.</param>
/// <param name="SenderAlias">The shop's e-Fatura sender unit (<i>gönderici birim</i>).</param>
public sealed record PayFlexAccount(
    PayFlexEnvironment Environment,
    long InstitutionId,
    string Username,
    string EArchivePrefix,
    string EInvoicePrefix,
    string SenderAlias
);

/// <summary>A shop's invoicing for its online orders: the rule, the seller, where the invoices go, and whether the system issues them by itself.</summary>
/// <remarks>
/// <para><b>One row per shop</b>, created the first time the owner saves. Its own table rather than columns on
/// <c>TenantSettings</c>: it holds a third party's credentials, like <c>MarketplaceConnection</c>, and is hard-deleted
/// with the shop for the same reason.</para>
/// <para><b>Changing the mode always switches automatic invoicing off.</b> An invoice's mode is part of what makes it
/// unique, so a shop moving from the demo to live invoicing with the automatic run still on would have every order
/// since it was switched on invoiced again — orders the shop had invoiced elsewhere. Switching it back on starts from
/// that moment.</para>
/// </remarks>
public class InvoicingSettings : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public InvoicingMode Mode { get; private set; } = InvoicingMode.Simulation;

    /// <summary>The share of an order's total that is workmanship, VAT included. Null until the owner sets it.</summary>
    public decimal? LaborSharePercent { get; private set; }

    public SellerIdentity Seller { get; private set; } = new();

    public ShippingCarrier Carrier { get; private set; } = new();

    /// <summary>The environment the saved PayFlex account belongs to. Null when none is saved.</summary>
    public PayFlexEnvironment? PayFlexEnvironment { get; private set; }

    /// <summary>PayFlex's institution code (<i>kurum kodu</i>).</summary>
    public long? PayFlexInstitutionId { get; private set; }

    public string? PayFlexUsername { get; private set; }

    /// <summary>The PayFlex password, encrypted (<c>ISecretProtector</c>). Opened only to call PayFlex; never read back to a screen.</summary>
    public string? PayFlexProtectedPassword { get; private set; }

    public string? EArchivePrefix { get; private set; }

    public string? EInvoicePrefix { get; private set; }

    public string? SenderAlias { get; private set; }

    /// <summary>When PayFlex last accepted the saved account — set only by a successful save.</summary>
    public DateTimeOffset? PayFlexVerifiedAt { get; private set; }

    public bool AutoIssueEnabled { get; private set; }

    /// <summary>
    /// When automatic invoicing was last switched on. Only orders placed after it are invoiced by the system — the ones
    /// before may have been invoiced in another program.
    /// </summary>
    public DateTimeOffset? AutoIssueSince { get; private set; }

    /// <summary>
    /// The automatic run has looked at every order paid in ikas up to here: the next one reads from this point, less an
    /// overlap. Moved only by a run that got through all it found — one stopped halfway reads the same orders again, and
    /// the invoices already claimed are skipped. Null while automatic invoicing is off.
    /// </summary>
    public DateTimeOffset? AutoIssueCheckedUntil { get; private set; }

    /// <summary>Why the automatic run stopped for the shop, while it has. Null while it runs.</summary>
    public AutoIssueHalt? AutoIssueHalt { get; private set; }

    public DateTimeOffset? AutoIssueHaltedAt { get; private set; }

    /// <summary>The PayFlex account saved, if any.</summary>
    public PayFlexAccount? PayFlexAccount =>
        PayFlexEnvironment is { } environment
            ? new PayFlexAccount(
                environment,
                PayFlexInstitutionId!.Value,
                PayFlexUsername!,
                EArchivePrefix!,
                EInvoicePrefix!,
                SenderAlias!
            )
            : null;

    /// <summary>Invoices could be issued under these settings now, in their mode.</summary>
    public Result CanIssue()
    {
        if (LaborSharePercent is null || !Seller.IsComplete || !Carrier.IsComplete)
            return Result.Failure(InvoicingErrors.SettingsIncomplete);

        return EnvironmentOf(Mode) is { } environment && PayFlexEnvironment != environment
            ? Result.Failure(InvoicingErrors.PayFlexAccountMissing)
            : Result.Success();
    }

    public void UpdateRule(decimal laborSharePercent, SellerIdentity seller, ShippingCarrier carrier)
    {
        LiftAutoIssueHalt();
        LaborSharePercent = laborSharePercent;
        Seller = seller;
        Carrier = carrier;
    }

    /// <summary>Moves the shop's invoices to <paramref name="mode"/>. A PayFlex mode needs an account for its environment.</summary>
    /// <remarks>Whether the server allows live invoicing at all is the caller's to ask — the server's switch is not the shop's.</remarks>
    public Result ChangeMode(InvoicingMode mode)
    {
        if (EnvironmentOf(mode) is { } environment && PayFlexEnvironment != environment)
            return Result.Failure(InvoicingErrors.PayFlexAccountMissing);

        SwitchMode(mode);
        return Result.Success();
    }

    /// <summary>Switches automatic invoicing on — from <paramref name="now"/> — or off.</summary>
    public Result SetAutoIssue(bool enabled, DateTimeOffset now)
    {
        if (enabled == AutoIssueEnabled)
            return Result.Success();

        if (enabled && CanIssue() is { IsFailure: true } notReady)
            return notReady;

        AutoIssueEnabled = enabled;
        AutoIssueSince = enabled ? now : null;
        AutoIssueCheckedUntil = enabled ? now : null;
        LiftAutoIssueHalt();
        return Result.Success();
    }

    /// <summary>The run got through every order paid up to <paramref name="checkedUntil"/>. Never moves back.</summary>
    public void AdvanceAutoIssue(DateTimeOffset checkedUntil)
    {
        if (AutoIssueEnabled && (AutoIssueCheckedUntil is null || checkedUntil > AutoIssueCheckedUntil))
            AutoIssueCheckedUntil = checkedUntil;
    }

    /// <summary>The run stops for the shop until the owner fixes <paramref name="reason"/>.</summary>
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

    /// <summary>A PayFlex account PayFlex has just accepted. One for another environment than the mode's sends the shop back to the demo.</summary>
    public void SetPayFlexAccount(PayFlexAccount account, string protectedPassword, DateTimeOffset verifiedAt)
    {
        LiftAutoIssueHalt();
        PayFlexEnvironment = account.Environment;
        PayFlexInstitutionId = account.InstitutionId;
        PayFlexUsername = account.Username;
        PayFlexProtectedPassword = protectedPassword;
        EArchivePrefix = account.EArchivePrefix;
        EInvoicePrefix = account.EInvoicePrefix;
        SenderAlias = account.SenderAlias;
        PayFlexVerifiedAt = verifiedAt;

        if (EnvironmentOf(Mode) is { } environment && environment != account.Environment)
            SwitchMode(InvoicingMode.Simulation);
    }

    /// <summary>Forgets the PayFlex account. A shop invoicing through it goes back to the demo.</summary>
    public void ClearPayFlexAccount()
    {
        PayFlexEnvironment = null;
        PayFlexInstitutionId = null;
        PayFlexUsername = null;
        PayFlexProtectedPassword = null;
        EArchivePrefix = null;
        EInvoicePrefix = null;
        SenderAlias = null;
        PayFlexVerifiedAt = null;

        if (EnvironmentOf(Mode) is not null)
            SwitchMode(InvoicingMode.Simulation);
    }

    /// <summary>The PayFlex environment a mode sends invoices to — none for the demo.</summary>
    public static PayFlexEnvironment? EnvironmentOf(InvoicingMode mode) =>
        mode switch
        {
            InvoicingMode.PayFlexTest => Invoicing.PayFlexEnvironment.Test,
            InvoicingMode.PayFlexLive => Invoicing.PayFlexEnvironment.Live,
            _ => null,
        };

    /// <summary>
    /// Where the encrypted password belongs — its associated data. The same ciphertext copied into another shop's row
    /// will not open there.
    /// </summary>
    public static string SecretPurpose(int tenantId) => $"invoicing-payflex:{tenantId}";

    private void SwitchMode(InvoicingMode mode)
    {
        if (mode != Mode)
        {
            AutoIssueEnabled = false;
            AutoIssueSince = null;
            AutoIssueCheckedUntil = null;
            LiftAutoIssueHalt();
        }

        Mode = mode;
    }
}
