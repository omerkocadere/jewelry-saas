using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrderTerms;

/// <summary>
/// What the shop decides about any order — a web order's only editable part: a resend or a new sale, the day it may not
/// ship before, urgency, the shop's note and the payment note.
/// </summary>
public sealed record UpdateTrackedOrderTermsCommand(
    int Id,
    OrderKind Kind,
    DateOnly? SpecialShipDate,
    bool IsUrgent,
    string? Note,
    string? PaymentNote
) : ICommand, ITenantScoped;

internal sealed class UpdateTrackedOrderTermsCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<UpdateTrackedOrderTermsCommand>
{
    public async Task<Result> Handle(UpdateTrackedOrderTermsCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var edited = order.EditTerms(
            new OrderTerms(request.Kind, request.SpecialShipDate, request.IsUrgent, request.Note, request.PaymentNote),
            timeProvider.GetUtcNow()
        );
        if (edited.IsFailure)
            return edited;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
