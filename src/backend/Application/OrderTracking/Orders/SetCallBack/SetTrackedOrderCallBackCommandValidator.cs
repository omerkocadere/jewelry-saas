using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.SetCallBack;

public sealed class SetTrackedOrderCallBackCommandValidator : AbstractValidator<SetTrackedOrderCallBackCommand>
{
    public SetTrackedOrderCallBackCommandValidator(ILocalizer localizer, TimeProvider timeProvider)
    {
        RuleFor(x => x.Note)
            .MaximumLength(TrackedOrder.CallBackNoteMaxLength)
            .WithName(localizer["PropertyName.Note"]);

        // A call-back is a day to come: never one already gone, on the tenant's day.
        RuleFor(x => x.CallBackOn)
            .Must(day => day >= timeProvider.GetTenantToday())
            .WithMessage(localizer["Validation.OrderTracking.Call.DayPast"])
            .WithName(localizer["PropertyName.CallBackOn"]);
    }
}
