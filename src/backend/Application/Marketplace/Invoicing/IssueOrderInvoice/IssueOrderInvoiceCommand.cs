using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;

/// <summary>Issues the invoice for one ikas order, in the shop's mode — the owner's button.</summary>
/// <param name="Mode">The mode the owner confirmed — the demo, a test invoice or a real one.</param>
/// <remarks>
/// <para>An order gets one invoice per mode, ever: a second request finds the first and is refused. A refused invoice
/// may be issued again; one whose outcome PayFlex has not told us yet is asked about first, never sent twice.</para>
/// <para>Refused when the shop's mode is no longer the one confirmed — moved by another tab or another admin while the
/// order was open — or the owner, told it was a demo, would issue a real invoice.</para>
/// </remarks>
public sealed record IssueOrderInvoiceCommand(string OrderId, InvoicingMode Mode) : ICommand<OrderInvoiceStateDto>, ITenantScoped;

internal sealed class IssueOrderInvoiceCommandHandler(OrderInvoiceIssuer issuer, ICurrentUser currentUser)
    : ICommandHandler<IssueOrderInvoiceCommand, OrderInvoiceStateDto>
{
    public async Task<Result<OrderInvoiceStateDto>> Handle(IssueOrderInvoiceCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await issuer.SettingsAsync(tenantId, cancellationToken);
        if (settings is null)
            return Result.Failure<OrderInvoiceStateDto>(InvoicingErrors.SettingsIncomplete);
        if (settings.Mode != request.Mode)
            return Result.Failure<OrderInvoiceStateDto>(InvoicingErrors.ModeChanged);

        var order = await issuer.ReadOrderAsync(tenantId, request.OrderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<OrderInvoiceStateDto>(order.Error);

        var issued = await issuer.IssueAsync(tenantId, settings, order.Value, InvoiceOrigin.Manual, cancellationToken);
        return issued.IsFailure
            ? Result.Failure<OrderInvoiceStateDto>(issued.Error)
            : OrderInvoiceStateDto.From(issued.Value);
    }
}
