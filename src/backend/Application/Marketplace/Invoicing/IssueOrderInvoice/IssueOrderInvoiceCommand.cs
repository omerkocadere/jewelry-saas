using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;

/// <summary>Issues the invoice for one ikas order, in the tenant's mode — the owner's button.</summary>
/// <param name="Mode">The mode the owner confirmed — the demo, a test invoice or a real one.</param>
/// <param name="LaborSharePercent">The workmanship share to issue it at — 0 leaves the workmanship line off; left empty, the tenant's own.</param>
/// <remarks>
/// <para>An order gets one invoice per mode, ever: a second request finds the first and is refused. A refused invoice
/// may be issued again; one whose outcome PayFlex has not told us yet is asked about first, never sent twice.</para>
/// <para>Refused when the tenant's mode is no longer the one confirmed — moved by another tab or another admin while
/// the order was open — or the owner, told it was a demo, would issue a real invoice.</para>
/// </remarks>
public sealed record IssueOrderInvoiceCommand(string OrderId, InvoicingMode Mode, decimal? LaborSharePercent = null)
    : ICommand<InvoiceStateDto>,
        ITenantScoped;

internal sealed class IssueOrderInvoiceCommandHandler(
    InvoicingSettingsService invoicingSettings,
    OrderInvoiceIssuer orders,
    ICurrentUser currentUser
) : ICommandHandler<IssueOrderInvoiceCommand, InvoiceStateDto>
{
    public async Task<Result<InvoiceStateDto>> Handle(
        IssueOrderInvoiceCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await invoicingSettings.FindAsync(tenantId, cancellationToken);
        if (settings is null)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.SettingsIncomplete);
        if (settings.Mode != request.Mode)
            return Result.Failure<InvoiceStateDto>(InvoicingErrors.ModeChanged);

        var order = await orders.ReadOrderAsync(tenantId, request.OrderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<InvoiceStateDto>(order.Error);

        var issued = await orders.IssueAsync(
            tenantId,
            settings,
            order.Value,
            InvoiceOrigin.Manual,
            request.LaborSharePercent,
            cancellationToken
        );
        return issued.IsFailure ? Result.Failure<InvoiceStateDto>(issued.Error) : InvoiceStateDto.From(issued.Value);
    }
}
