using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>
/// A shop's invoicing settings, and everything asked of them: read, checked against what this server allows, their
/// PayFlex password opened, described for the owner's screen, and changed.
/// </summary>
/// <remarks>
/// <para><b>The one place each of those is done.</b> Whoever issues an invoice, fetches its PDF, records it in a sales
/// channel or switches the automatic run on asks here, so "is live invoicing allowed" and "does the saved password
/// open" cannot be answered two ways.</para>
/// <para><b>The shop is always named</b>, never read from the session. A platform admin manages other shops' settings
/// and has none of their own, and the automatic run has no session at all: the tenant filter narrows neither, so a
/// query that left the shop to it would answer with whichever shop's row came first. Every read and write here sets
/// that filter aside and asks for the one shop's row outright (<see cref="Of"/>).</para>
/// </remarks>
public sealed class InvoicingSettingsService(
    IApplicationDbContext context,
    ISecretProtector protector,
    IOptions<InvoicingOptions> options,
    TimeProvider timeProvider
)
{
    /// <summary>This server issues real invoices.</summary>
    public bool LiveAllowed => options.Value.AllowLive;

    /// <summary>Refuses a live mode on a server that does not issue live invoices.</summary>
    /// <remarks>
    /// Asked wherever a mode is about to be acted on, not only where the shop picks it: the test database is restored
    /// from production, and a shop's live mode — or a live invoice — arrives with it.
    /// </remarks>
    public Result EnsureAllowed(InvoicingMode mode) =>
        mode == InvoicingMode.PayFlexLive && !LiveAllowed
            ? Result.Failure(InvoicingErrors.LiveLocked)
            : Result.Success();

    /// <summary>
    /// The modes the shop's invoices may be moved to as things stand: the demo always, a PayFlex mode where the shop has
    /// an account for its environment, and live only on a server that issues live invoices.
    /// </summary>
    /// <remarks>
    /// The two refusals a mode change can meet — this server's (<see cref="EnsureAllowed"/>) and the settings' own
    /// (<see cref="InvoicingSettings.CanChangeModeTo"/>) — asked ahead of it, of every mode. The platform's dialog draws
    /// its choices from this list instead of working the two rules out again from the account's environment and the
    /// server's switch. The mode the shop is in is on it only while it could be chosen afresh: a live shop restored
    /// onto a server that issues no live invoices is in a mode it could not be moved to.
    /// </remarks>
    public IReadOnlyList<InvoicingMode> SelectableModes(InvoicingSettings settings) =>
        [
            .. Enum.GetValues<InvoicingMode>()
                .Where(mode => EnsureAllowed(mode).IsSuccess && settings.CanChangeModeTo(mode).IsSuccess),
        ];

    /// <summary>The shop's settings, or null when it has never saved any.</summary>
    public Task<InvoicingSettings?> FindAsync(int tenantId, CancellationToken cancellationToken) =>
        Of(tenantId).AsNoTracking().FirstOrDefaultAsync(cancellationToken);

    /// <summary>The shop's settings — the defaults, the demo with nothing set, when it never saved any.</summary>
    public async Task<InvoicingSettings> FindOrDefaultAsync(int tenantId, CancellationToken cancellationToken) =>
        await FindAsync(tenantId, cancellationToken) ?? new InvoicingSettings();

    /// <summary>
    /// The saved PayFlex password still opens on this server — or there is none to open. A password sealed under another
    /// key, or for another shop, never will, and has to be saved again.
    /// </summary>
    public bool PasswordOpens(int tenantId, InvoicingSettings? settings) =>
        settings?.PayFlexProtectedPassword is not { } password
        || protector.TryUnprotect(password, InvoicingSettings.SecretPurpose(tenantId), out _);

    /// <summary>The shop's PayFlex account for <paramref name="mode"/>, its password opened.</summary>
    public Result<PayFlexCredentials> OpenPayFlex(int tenantId, InvoicingSettings settings, InvoicingMode mode)
    {
        if (settings.PayFlexAccount is not { } account || account.Environment != InvoicingSettings.EnvironmentOf(mode))
            return Result.Failure<PayFlexCredentials>(InvoicingErrors.PayFlexAccountMissing);

        return protector.TryUnprotect(
            settings.PayFlexProtectedPassword!,
            InvoicingSettings.SecretPurpose(tenantId),
            out var password
        )
            ? new PayFlexCredentials(account.Environment, account.InstitutionId, account.Username, password)
            : Result.Failure<PayFlexCredentials>(InvoicingErrors.PayFlexCredentialsUnreadable);
    }

    /// <summary>
    /// The PayFlex account <paramref name="invoice"/> went out through, its password opened — the only one whose answer
    /// about it means anything. Another institution saved since has never heard of it, and saying so is not "never arrived".
    /// </summary>
    public Result<PayFlexCredentials> OpenPayFlex(int tenantId, InvoicingSettings settings, Invoice invoice)
    {
        var credentials = OpenPayFlex(tenantId, settings, invoice.Mode);
        if (credentials.IsFailure)
            return credentials;

        return credentials.Value.InstitutionId == invoice.PayFlexInstitutionId
            ? credentials
            : Result.Failure<PayFlexCredentials>(InvoicingErrors.PayFlexAccountChanged);
    }

    /// <summary>The shop's settings as its owner's screen shows them — the defaults for a shop that never saved any.</summary>
    /// <remarks>
    /// As they stand at this moment: whether the automatic run is running is a question about now, and it is this
    /// server's clock that answers it, not the browser's.
    /// </remarks>
    public InvoicingSettingsDto Describe(int tenantId, InvoicingSettings? settings) =>
        InvoicingSettingsDto.From(settings, LiveAllowed, PasswordOpens(tenantId, settings), timeProvider.GetUtcNow());

    public async Task<InvoicingSettingsDto> DescribeAsync(int tenantId, CancellationToken cancellationToken) =>
        Describe(tenantId, await FindAsync(tenantId, cancellationToken));

    /// <summary>
    /// Applies <paramref name="change"/> to the shop's row — created on the first change — and saves it, unless the
    /// change refuses.
    /// </summary>
    /// <returns>The row as saved.</returns>
    /// <remarks>
    /// Two tabs saving the shop's first settings at once race to create its row; the unique index refuses the second
    /// insert. Ours is then applied once more to the row the other tab made. A second failure is not a race and propagates.
    /// </remarks>
    public async Task<Result<InvoicingSettings>> ChangeAsync(
        int tenantId,
        Func<InvoicingSettings, Result> change,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await ApplyAsync(tenantId, change, cancellationToken);
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            return await ApplyAsync(tenantId, change, cancellationToken);
        }
    }

    /// <summary>Applies a <paramref name="change"/> that cannot refuse.</summary>
    public Task<Result<InvoicingSettings>> ChangeAsync(
        int tenantId,
        Action<InvoicingSettings> change,
        CancellationToken cancellationToken
    ) => ChangeAsync(tenantId, Always(change), cancellationToken);

    /// <summary>
    /// A change that cannot refuse, as one that never does — so a caller with nothing to refuse hands over the change
    /// alone, and the platform's side of the settings (<c>TenantInvoicingService</c>) offers the same without writing
    /// the wrapping a second time.
    /// </summary>
    internal static Func<InvoicingSettings, Result> Always(Action<InvoicingSettings> change) =>
        settings =>
        {
            change(settings);
            return Result.Success();
        };

    /// <summary>The one shop's row (<see cref="InvoicingSettingsExtensions.OfShop"/>).</summary>
    private IQueryable<InvoicingSettings> Of(int tenantId) => context.InvoicingSettings.OfShop(tenantId);

    private async Task<Result<InvoicingSettings>> ApplyAsync(
        int tenantId,
        Func<InvoicingSettings, Result> change,
        CancellationToken cancellationToken
    )
    {
        var settings = await Of(tenantId).FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            // Named outright: the interceptor that stamps a new row with the session's shop has no shop to stamp for a
            // platform admin.
            settings = new InvoicingSettings { TenantId = tenantId };
            context.InvoicingSettings.Add(settings);
        }

        var changed = change(settings);
        if (changed.IsFailure)
            return Result.Failure<InvoicingSettings>(changed.Error);

        await context.SaveChangesAsync(cancellationToken);
        return settings;
    }
}
