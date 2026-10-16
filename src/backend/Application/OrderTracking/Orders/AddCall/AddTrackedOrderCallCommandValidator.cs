using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.AddCall;

public sealed class AddTrackedOrderCallCommandValidator : AbstractValidator<AddTrackedOrderCallCommand>
{
    public AddTrackedOrderCallCommandValidator(ILocalizer localizer, TimeProvider timeProvider)
    {
        RuleFor(x => x.Note).MaximumLength(TrackedOrderCall.NoteMaxLength).WithName(localizer["PropertyName.Note"]);

        RuleFor(x => x.CalledAt)
            .LessThanOrEqualTo(_ => timeProvider.GetUtcNow().AddMinutes(10))
            .WithName(localizer["PropertyName.CalledAt"])
            .When(x => x.CalledAt is not null);

        // A call with nothing said and nothing planned is not worth a row.
        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.Note) || x.CallBackOn is not null)
            .WithMessage(localizer["Validation.OrderTracking.Call.Empty"])
            .WithName(localizer["PropertyName.Note"])
            .OverridePropertyName(nameof(AddTrackedOrderCallCommand.Note));
    }
}
