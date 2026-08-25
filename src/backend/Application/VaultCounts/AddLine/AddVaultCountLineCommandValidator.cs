using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.VaultCounts.AddLine;

public class AddVaultCountLineCommandValidator : AbstractValidator<AddVaultCountLineCommand>
{
    public AddVaultCountLineCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CountId).GreaterThan(0);
        RuleFor(x => x.Kind).IsInEnum().WithName(localizer["PropertyName.Kind"]);

        // Exactly one discriminator, of the right family for its kind. Without this a sheet can grow a
        // line claiming 22-karat lira, which no count, no price and no has conversion has an answer for.
        RuleFor(x => x)
            .Must(x => x.Asset.IsValid())
            .WithName(localizer["PropertyName.Kind"])
            .WithMessage(localizer["Valuable.InvalidReference"]);
    }
}
