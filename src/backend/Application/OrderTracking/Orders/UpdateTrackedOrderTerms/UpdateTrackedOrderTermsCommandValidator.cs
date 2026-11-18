using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrderTerms;

public sealed class UpdateTrackedOrderTermsCommandValidator : AbstractValidator<UpdateTrackedOrderTermsCommand>
{
    public UpdateTrackedOrderTermsCommandValidator(ILocalizer localizer, IApplicationDbContext context)
    {
        // The day not to ship before is no earlier than the order. An order not found passes: the handler answers it.
        RuleFor(x => x.SpecialShipDate)
            .MustAsync(
                async (command, day, cancellation) =>
                {
                    var orderedAt = await context
                        .TrackedOrders.AsNoTracking()
                        .Where(o => o.Id == command.Id)
                        .Select(o => (DateTimeOffset?)o.OrderedAt)
                        .FirstOrDefaultAsync(cancellation);
                    return !(orderedAt is { } placed && day < placed.TenantDay());
                }
            )
            .WithMessage(localizer["Validation.OrderTracking.Day.BeforeOrder"])
            .WithName(localizer["PropertyName.SpecialShipDate"])
            .When(x => x.SpecialShipDate is not null);

        RuleFor(x => x.Note).MaximumLength(TrackedOrder.NoteMaxLength).WithName(localizer["PropertyName.Note"]);
        RuleFor(x => x.PaymentNote)
            .MaximumLength(TrackedOrder.NoteMaxLength)
            .WithName(localizer["PropertyName.PaymentNote"]);
        RuleFor(x => x.GiftNote).MaximumLength(TrackedOrder.NoteMaxLength).WithName(localizer["PropertyName.GiftNote"]);
    }
}
