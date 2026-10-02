using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>The signed-in shop's invoicing settings: read, described for the screen, and changed.</summary>
/// <remarks>Serves <see cref="ITenantScoped"/> requests: the row is the session's shop's, through the tenant filter.</remarks>
public sealed class InvoicingSettingsService(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    ISecretProtector protector,
    IOptions<InvoicingOptions> options
)
{
    public async Task<InvoicingSettingsDto> DescribeAsync(CancellationToken cancellationToken) =>
        Describe(await context.InvoicingSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken));

    /// <summary>The settings as the screen shows them — whether the saved password still opens included.</summary>
    public InvoicingSettingsDto Describe(InvoicingSettings? settings) =>
        InvoicingSettingsDto.From(
            settings,
            options.Value.AllowLive,
            passwordOpens: settings?.PayFlexProtectedPassword is not { } password
                || protector.TryUnprotect(password, InvoicingSettings.SecretPurpose(currentUser.TenantId!.Value), out _)
        );

    /// <summary>
    /// Applies <paramref name="change"/> to the shop's row — created on the first change — and saves it, unless the
    /// change refuses.
    /// </summary>
    /// <remarks>
    /// Two tabs saving the shop's first settings at once race to create its row; the unique index refuses the second
    /// insert. Ours is then applied once more to the row the other tab made. A second failure is not a race and propagates.
    /// </remarks>
    public async Task<Result<InvoicingSettingsDto>> ChangeAsync(
        Func<InvoicingSettings, Result> change,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await ApplyAsync(change, cancellationToken);
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            return await ApplyAsync(change, cancellationToken);
        }
    }

    /// <summary>Applies a <paramref name="change"/> that cannot refuse.</summary>
    public Task<Result<InvoicingSettingsDto>> ChangeAsync(Action<InvoicingSettings> change, CancellationToken cancellationToken) =>
        ChangeAsync(
            s =>
            {
                change(s);
                return Result.Success();
            },
            cancellationToken
        );

    private async Task<Result<InvoicingSettingsDto>> ApplyAsync(
        Func<InvoicingSettings, Result> change,
        CancellationToken cancellationToken
    )
    {
        var settings = await context.InvoicingSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new InvoicingSettings();
            context.InvoicingSettings.Add(settings);
        }

        var changed = change(settings);
        if (changed.IsFailure)
            return Result.Failure<InvoicingSettingsDto>(changed.Error);

        await context.SaveChangesAsync(cancellationToken);
        return Describe(settings);
    }
}
