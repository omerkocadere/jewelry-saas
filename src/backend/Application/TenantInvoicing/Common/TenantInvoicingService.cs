using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.TenantInvoicing.Common;

/// <summary>Reads and changes another shop's invoicing, for the platform admin who manages it.</summary>
/// <remarks>
/// The session names no shop, so the shop is the caller's to name — and it is checked to exist, so a wrong id is a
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

    /// <summary>Applies <paramref name="change"/> to the shop's settings — created on the first change — and describes them as saved.</summary>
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

    private async Task<TenantInvoicingDto> DescribeAsync(int tenantId, InvoicingSettings? saved, CancellationToken cancellationToken)
    {
        var row = saved ?? new InvoicingSettings();
        var passwordOpens = settings.PasswordOpens(tenantId, row);
        var modules = (await subscriptions.GetStatusAsync(tenantId, cancellationToken)).EffectiveModules();

        return new TenantInvoicingDto(
            row.Mode,
            row.PayFlexAccount is { } account
                ? new PayFlexAccountDto(
                    account.Environment,
                    account.InstitutionId,
                    account.Username,
                    account.OnlineEArchivePrefix,
                    account.CounterEArchivePrefix,
                    account.EInvoicePrefix,
                    account.SenderAlias,
                    row.PayFlexVerifiedAt,
                    RequiresResave: !passwordOpens
                )
                : null,
            settings.LiveAllowed,
            SellsAtCounter: modules.Contains(TenantModules.Core),
            SellsOnline: modules.Contains(TenantModules.Marketplace),
            CanIssueCounter: row.CanIssueNow(InvoiceSourceKind.SaleDocument, settings.LiveAllowed, passwordOpens),
            CanIssueOnline: row.CanIssueNow(InvoiceSourceKind.ChannelOrder, settings.LiveAllowed, passwordOpens),
            row.AutoIssueEnabled
        );
    }
}
