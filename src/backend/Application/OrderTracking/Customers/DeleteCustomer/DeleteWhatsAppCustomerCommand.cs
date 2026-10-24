using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.DeleteCustomer;

/// <summary>
/// A customer record opened by mistake, deleted. Only one with no order at all — a cancelled one too: a mistaken
/// duplicate with orders goes by merging it into the right customer, never by losing what points at it.
/// </summary>
public sealed record DeleteWhatsAppCustomerCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteWhatsAppCustomerCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteWhatsAppCustomerCommand>
{
    public async Task<Result> Handle(DeleteWhatsAppCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (customer is null)
            return Result.Failure(OrderTrackingErrors.CustomerNotFound);
        if (await WhatsAppCustomers.OrdersOf(context, customer.Id).AnyAsync(cancellationToken))
            return Result.Failure(OrderTrackingErrors.CustomerHasOrders);

        context.WhatsAppCustomers.Remove(customer);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
