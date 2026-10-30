using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.AddCall;

public sealed class AddTrackedOrderCallCommandValidator : AbstractValidator<AddTrackedOrderCallCommand>
{
    public AddTrackedOrderCallCommandValidator(ILocalizer localizer, TimeProvider timeProvider)
    {
        RuleFor(x => x.Note).MaximumLength(TrackedOrderCall.NoteMaxLength).WithName(localizer["PropertyName.Note"]);
        RuleFor(x => x.After).IsInEnum();

        // "Aynı kalsın" changes nothing but this row, so the row must say something.
        RuleFor(x => x.Note)
            .Must(note => !string.IsNullOrWhiteSpace(note))
            .When(x => x.After == CallBackChoice.Keep)
            .WithMessage(localizer["Validation.OrderTracking.Call.Empty"])
            .WithName(localizer["PropertyName.Note"]);

        RuleFor(x => x.CallBackOn)
            .NotNull()
            .When(x => x.After == CallBackChoice.Set)
            .WithMessage(localizer["Validation.OrderTracking.Call.DayMissing"])
            .WithName(localizer["PropertyName.CallBackOn"]);

        // A call-back is a day to come: never one already gone, on the tenant's day.
        RuleFor(x => x.CallBackOn)
            .Must(day => day >= timeProvider.GetTenantToday())
            .When(x => x.After == CallBackChoice.Set && x.CallBackOn is not null)
            .WithMessage(localizer["Validation.OrderTracking.Call.DayPast"])
            .WithName(localizer["PropertyName.CallBackOn"]);
    }
}
