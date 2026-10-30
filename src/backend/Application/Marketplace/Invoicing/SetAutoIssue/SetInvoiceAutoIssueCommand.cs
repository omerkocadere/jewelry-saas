using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.SetAutoIssue;

/// <summary>Switches automatic invoicing on or off.</summary>
/// <param name="Enabled">On or off.</param>
/// <param name="FromDay">
/// Switching on, the tenant's day from whose start orders are invoiced — up to
/// <see cref="SetInvoiceAutoIssueCommandValidator.MaxDaysBack"/> days back. Null for from this moment.
/// </param>
/// <remarks>
/// On, the system invoices every paid order placed from that moment on — never one placed before, which may have been
/// invoiced in another program. A day chosen before today is the owner's word that none since was: an order invoiced
/// elsewhere and not recorded in ikas is invoiced again. Off and on again starts from the new moment.
/// </remarks>
public sealed record SetInvoiceAutoIssueCommand(bool Enabled, DateOnly? FromDay = null)
    : ICommand<InvoicingSettingsDto>,
        ITenantScoped;

internal sealed class SetInvoiceAutoIssueCommandHandler(
    InvoicingSettingsService settings,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<SetInvoiceAutoIssueCommand, InvoicingSettingsDto>
{
    public async Task<Result<InvoicingSettingsDto>> Handle(
        SetInvoiceAutoIssueCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var changed = await settings.ChangeAsync(
            tenantId,
            s =>
                request.Enabled
                    ? SwitchOn(tenantId, s, request.FromDay)
                    : s.SetAutoIssue(false, timeProvider.GetUtcNow()),
            cancellationToken
        );

        return changed.Map(s => settings.Describe(tenantId, s));
    }

    /// <summary>
    /// Only where an online order's invoice could be issued now: in a mode this server allows, with an account whose
    /// password opens and that has an internet-sale prefix.
    /// </summary>
    private Result SwitchOn(int tenantId, InvoicingSettings s, DateOnly? from)
    {
        if (settings.EnsureAllowed(s.Mode) is { IsFailure: true } locked)
            return locked;

        if (InvoicingSettings.EnvironmentOf(s.Mode) is not null)
        {
            if (settings.OpenPayFlex(tenantId, s, s.Mode) is { IsFailure: true } closed)
                return Result.Failure(closed.Error);

            // The run invoices online orders, and a person's invoice is an e-Arşiv one unless they take e-Fatura:
            // switched on without the internet-sale prefix, it would halt on the first order — over an account only
            // the platform can change.
            if (
                s.PayFlexAccount!.RequirePrefix(InvoiceKind.EArchive, InvoiceSourceKind.ChannelOrder) is
                { IsFailure: true } unnumbered
            )
                return Result.Failure(unnumbered.Error);
        }

        return s.SetAutoIssue(true, timeProvider.GetUtcNow(), from?.AtTenantMidnight());
    }
}
