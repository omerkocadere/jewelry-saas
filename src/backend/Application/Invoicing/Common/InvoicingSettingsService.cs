using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>A shop's invoicing settings: read, described for the owner's screen, and changed.</summary>
/// <remarks>
/// <b>The shop is always named</b>, never read from the session. A platform admin manages other shops' settings and has
/// none of their own — the tenant filter lets such a session see every row — so a query that left the shop to the filter
/// would answer with whichever shop's row came first. Every read and write here asks for the one shop's row outright.
/// </remarks>
public sealed class InvoicingSettingsService(
    IApplicationDbContext context,
    ISecretProtector protector,
    IOptions<InvoicingOptions> options
)
{
    /// <summary>This server issues real invoices.</summary>
    public bool LiveAllowed => options.Value.AllowLive;

    /// <summary>The shop's settings, or null when it has never saved any.</summary>
    public Task<InvoicingSettings?> FindAsync(int tenantId, CancellationToken cancellationToken) =>
        context.InvoicingSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);

    /// <summary>
    /// The saved PayFlex password still opens on this server — or there is none to open. A password sealed under another
    /// key, or for another shop, never will, and has to be saved again.
    /// </summary>
    public bool PasswordOpens(int tenantId, InvoicingSettings? settings) =>
        settings?.PayFlexProtectedPassword is not { } password
        || protector.TryUnprotect(password, InvoicingSettings.SecretPurpose(tenantId), out _);

    /// <summary>What a settings row can be invoiced under on this server: the owner's screen reads it, and so does the platform's.</summary>
    public bool CanIssue(int tenantId, InvoicingSettings settings, InvoiceSourceKind source) =>
        settings.CanIssueNow(source, LiveAllowed, PasswordOpens(tenantId, settings));

    /// <summary>The shop's settings as its owner's screen shows them — the defaults for a shop that never saved any.</summary>
    public InvoicingSettingsDto Describe(int tenantId, InvoicingSettings? settings) =>
        InvoicingSettingsDto.From(settings, LiveAllowed, PasswordOpens(tenantId, settings));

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
    ) =>
        ChangeAsync(
            tenantId,
            s =>
            {
                change(s);
                return Result.Success();
            },
            cancellationToken
        );

    private async Task<Result<InvoicingSettings>> ApplyAsync(
        int tenantId,
        Func<InvoicingSettings, Result> change,
        CancellationToken cancellationToken
    )
    {
        var settings = await context.InvoicingSettings.FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);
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
