using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.SetAutoIssue;

/// <summary>Switches automatic invoicing on or off.</summary>
/// <remarks>
/// On, the system invoices every paid order placed from this moment on — never one placed before, which may have been
/// invoiced in another program. Off and on again starts from the new moment.
/// </remarks>
public sealed record SetInvoiceAutoIssueCommand(bool Enabled) : ICommand<InvoicingSettingsDto>, ITenantScoped;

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
            s => request.Enabled ? SwitchOn(tenantId, s) : s.SetAutoIssue(false, timeProvider.GetUtcNow()),
            cancellationToken
        );

        return changed.Map(s => settings.Describe(tenantId, s));
    }

    /// <summary>Only where an invoice could be issued now: in a mode this server allows, with an account whose password opens.</summary>
    private Result SwitchOn(int tenantId, InvoicingSettings s)
    {
        if (settings.EnsureAllowed(s.Mode) is { IsFailure: true } locked)
            return locked;

        if (
            InvoicingSettings.EnvironmentOf(s.Mode) is not null
            && settings.OpenPayFlex(tenantId, s, s.Mode) is { IsFailure: true } closed
        )
            return Result.Failure(closed.Error);

        return s.SetAutoIssue(true, timeProvider.GetUtcNow());
    }
}
