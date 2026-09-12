using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Vaults.ResetCostBasis;

public class ResetVaultCostBasisCommandValidator : AbstractValidator<ResetVaultCostBasisCommand>
{
    public ResetVaultCostBasisCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Kind).IsInEnum().WithName(localizer["PropertyName.Kind"]);

        // Exactly one discriminator, and of the right family for its kind — the same rule a movement
        // obeys. Without it an anchor can claim to be 22-karat US dollars, and it would sit in the
        // table forever waiting for a position report that can never match it to a balance.
        RuleFor(x => x)
            .Must(x => x.Asset.IsValid())
            .WithName(localizer["PropertyName.Kind"])
            .WithMessage(localizer["Valuable.InvalidReference"]);

        // Zero is allowed and meaningful: it settles a valuable the shop has stopped carrying. Negative
        // is not — metal cannot have cost less than nothing to acquire.
        RuleFor(x => x.PureGoldCost).GreaterThanOrEqualTo(0m).WithName(localizer["PropertyName.PureGoldCost"]);

        // Required, because six months on this is the only thing that explains a figure the report
        // shows as earned. "Dönem kapanışı" is a sentence; an empty box is not.
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(200).WithName(localizer["PropertyName.Reason"]);
    }
}
