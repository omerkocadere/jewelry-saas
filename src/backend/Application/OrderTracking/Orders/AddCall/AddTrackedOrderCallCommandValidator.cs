using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.AddCall;

public sealed class AddTrackedOrderCallCommandValidator : AbstractValidator<AddTrackedOrderCallCommand>
{
    public AddTrackedOrderCallCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Note).MaximumLength(TrackedOrderCall.NoteMaxLength).WithName(localizer["PropertyName.Note"]);

        // A call with nothing said and nothing planned is not worth a row.
        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.Note) || x.CallBackOn is not null)
            .WithMessage(localizer["Validation.OrderTracking.Call.Empty"])
            .WithName(localizer["PropertyName.Note"])
            .OverridePropertyName(nameof(AddTrackedOrderCallCommand.Note));
    }
}
