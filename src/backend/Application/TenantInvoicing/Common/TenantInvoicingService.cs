using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.TenantInvoicing.Common;

/// <summary>The ways a tenant sells: over the counter, online, both — or, on a plan that names neither, none.</summary>
/// <param name="AtCounter">Its plan has the counter: its fişler are numbered from a normal-sale e-Arşiv prefix.</param>
/// <param name="Online">Its plan has the online orders: their invoices are numbered from an internet-sale e-Arşiv prefix.</param>
public readonly record struct SellingWays(bool AtCounter, bool Online);

/// <summary>Reads and changes another tenant's invoicing, for the platform admin who manages it.</summary>
/// <remarks>
/// The session names no tenant, so the tenant is the caller's to name — and it is checked to exist, so a wrong id is a
/// "not found" and never a settings row created for nobody.
/// </remarks>
public sealed class TenantInvoicingService(
    IApplicationDbContext context,
    InvoicingSettingsService settings,
    ISubscriptionStatusService subscriptions
)
{
    public async Task<Result> EnsureExistsAsync(int tenantId, CancellationToken cancellationToken) =>
        await context.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken)
            ? Result.Success()
            : Result.Failure(TenantErrors.NotFound);

    public async Task<Result<TenantInvoicingDto>> DescribeAsync(int tenantId, CancellationToken cancellationToken)
    {
        if (await EnsureExistsAsync(tenantId, cancellationToken) is { IsFailure: true } missing)
            return Result.Failure<TenantInvoicingDto>(missing.Error);

        return await DescribeAsync(tenantId, await settings.FindAsync(tenantId, cancellationToken), cancellationToken);
    }

    /// <summary>Applies <paramref name="change"/> to the tenant's settings — created on the first change — and describes them as saved.</summary>
    public async Task<Result<TenantInvoicingDto>> ChangeAsync(
        int tenantId,
        Func<InvoicingSettings, Result> change,
        CancellationToken cancellationToken
    )
    {
        if (await EnsureExistsAsync(tenantId, cancellationToken) is { IsFailure: true } missing)
            return Result.Failure<TenantInvoicingDto>(missing.Error);

        var changed = await settings.ChangeAsync(tenantId, change, cancellationToken);
        return changed.IsFailure
            ? Result.Failure<TenantInvoicingDto>(changed.Error)
            : await DescribeAsync(tenantId, changed.Value, cancellationToken);
    }

    /// <summary>Applies a <paramref name="change"/> that cannot refuse.</summary>
    public Task<Result<TenantInvoicingDto>> ChangeAsync(
        int tenantId,
        Action<InvoicingSettings> change,
        CancellationToken cancellationToken
    ) => ChangeAsync(tenantId, InvoicingSettingsService.Always(change), cancellationToken);

    /// <summary>The ways the tenant sells, as its plan has them — which is which e-Arşiv prefix its account has to have.</summary>
    /// <remarks>
    /// Read here for the dialog, which draws a prefix box for each, and for the account's validator, which holds a
    /// tenant that sells one way to that way's prefix: one reading, so the form cannot ask for what the save does not.
    /// </remarks>
    public async Task<SellingWays> SellingWaysAsync(int tenantId, CancellationToken cancellationToken)
    {
        var modules = (await subscriptions.GetStatusAsync(tenantId, cancellationToken)).EffectiveModules();
        return new SellingWays(modules.Contains(TenantModules.Core), modules.Contains(TenantModules.Marketplace));
    }

    private async Task<TenantInvoicingDto> DescribeAsync(
        int tenantId,
        InvoicingSettings? saved,
        CancellationToken cancellationToken
    )
    {
        var row = saved ?? new InvoicingSettings();
        var passwordOpens = settings.PasswordOpens(tenantId, row);
        var ways = await SellingWaysAsync(tenantId, cancellationToken);

        return new TenantInvoicingDto(
            row.Mode,
            settings.SelectableModes(row),
            row.PayFlexAccount is { } account
                ? new PayFlexAccountDto(
                    account.Environment,
                    account.InstitutionId,
                    account.Username,
                    account.OnlineEArchivePrefix,
                    account.CounterEArchivePrefix,
                    account.EInvoicePrefix,
                    account.EInvoiceSenderAlias,
                    account.EArchiveSenderAlias,
                    row.PayFlexVerifiedAt,
                    RequiresResave: !passwordOpens
                )
                : null,
            settings.LiveAllowed,
            SellsAtCounter: ways.AtCounter,
            SellsOnline: ways.Online,
            CanIssueCounter: row.CanIssueNow(InvoiceSourceKind.SaleDocument, settings.LiveAllowed, passwordOpens),
            CanIssueOnline: row.CanIssueNow(InvoiceSourceKind.ChannelOrder, settings.LiveAllowed, passwordOpens),
            row.AutoIssueEnabled
        );
    }
}
