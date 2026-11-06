using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrderTerms;

/// <summary>
/// What the tenant decides about any order — a web order's only editable part: the day it may not ship before, urgency,
/// the tenant's note and the payment note. The kind is how the order came to be, never set here.
/// </summary>
/// <param name="GiftNote">A WhatsApp order's gift note; ignored on a web order, whose gift note is the web shop's.</param>
public sealed record UpdateTrackedOrderTermsCommand(
    int Id,
    DateOnly? SpecialShipDate,
    bool IsUrgent,
    string? Note,
    string? PaymentNote,
    string? GiftNote
) : ICommand, ITenantScoped;

internal sealed class UpdateTrackedOrderTermsCommandHandler(
    IApplicationDbContext context,
    ILocalizer localizer,
    TimeProvider timeProvider
) : ICommandHandler<UpdateTrackedOrderTermsCommand>
{
    public async Task<Result> Handle(UpdateTrackedOrderTermsCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);
        var noted = await PaymentNotes.ResolveAsync(
            context,
            localizer,
            request.PaymentNote,
            order.PaymentNoteId,
            cancellationToken
        );
        if (noted.IsFailure)
            return Result.Failure(noted.Error);

        var edited = order.EditTerms(
            new OrderTerms(request.SpecialShipDate, request.IsUrgent, request.Note, noted.Value),
            request.GiftNote,
            timeProvider.GetUtcNow()
        );
        if (edited.IsFailure)
            return edited;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
