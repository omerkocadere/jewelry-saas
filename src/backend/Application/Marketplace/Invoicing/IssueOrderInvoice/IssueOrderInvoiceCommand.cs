using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;

/// <summary>Issues the invoice for one ikas order, in the shop's mode — the owner's button.</summary>
/// <remarks>
/// An order gets one invoice per mode, ever: a second request finds the first and is refused. A refused invoice may be
/// issued again; one whose outcome PayFlex has not told us yet is asked about first, never sent twice.
/// </remarks>
public sealed record IssueOrderInvoiceCommand(string OrderId) : ICommand<OrderInvoiceStateDto>, ITenantScoped;

internal sealed class IssueOrderInvoiceCommandHandler(
    OrderInvoiceIssuer issuer,
    IkasCredentialsReader credentialsReader,
    IIkasClient ikas,
    ICurrentUser currentUser
) : ICommandHandler<IssueOrderInvoiceCommand, OrderInvoiceStateDto>
{
    public async Task<Result<OrderInvoiceStateDto>> Handle(IssueOrderInvoiceCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await issuer.SettingsAsync(tenantId, cancellationToken);
        if (settings is null)
            return Result.Failure<OrderInvoiceStateDto>(InvoicingErrors.SettingsIncomplete);

        var credentials = await credentialsReader.ReadAsync(tenantId, cancellationToken);
        if (credentials.IsFailure)
            return Result.Failure<OrderInvoiceStateDto>(credentials.Error);

        var order = await ikas.GetInvoiceSourceAsync(credentials.Value, request.OrderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<OrderInvoiceStateDto>(order.Error);

        var issued = await issuer.IssueAsync(tenantId, settings, order.Value, InvoiceOrigin.Manual, cancellationToken);
        return issued.IsFailure
            ? Result.Failure<OrderInvoiceStateDto>(issued.Error)
            : OrderInvoiceStateDto.From(issued.Value);
    }
}
