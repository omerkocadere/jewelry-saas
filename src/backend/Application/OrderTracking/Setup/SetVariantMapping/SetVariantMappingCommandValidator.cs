namespace KuyumSmart.Application.OrderTracking.Setup.SetVariantMapping;

public sealed class SetVariantMappingCommandValidator : AbstractValidator<SetVariantMappingCommand>
{
    public SetVariantMappingCommandValidator(ILocalizer localizer) =>
        RuleFor(x => x.Field).IsInEnum().WithName(localizer["PropertyName.LineField"]);
}
