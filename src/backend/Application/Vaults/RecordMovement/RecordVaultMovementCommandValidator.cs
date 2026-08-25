using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.RecordMovement;

public class RecordVaultMovementCommandValidator : AbstractValidator<RecordVaultMovementCommand>
{
    public RecordVaultMovementCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        // A positive magnitude only. Direction travels in the movement type, never in the sign, and a
        // zero movement moves no quantity while adding a line to the drawer's history.
        RuleFor(x => x.Quantity).GreaterThan(0).WithName(localizer["PropertyName.Quantity"]);

        // Which types may be typed in by hand is VaultMovementTypeExtensions.IsRecordableByHand,
        // checked in the handler so the counter reads why rather than "MovementType is invalid".
        RuleFor(x => x.MovementType).IsInEnum().WithName(localizer["PropertyName.MovementType"]);

        RuleFor(x => x.Direction)
            .NotNull()
            .When(x => x.MovementType.NaturalSign() is null)
            .WithName(localizer["PropertyName.Direction"]);

        // Exactly one discriminator, and of the right family for its kind. Without this a row can
        // claim to be 22-karat US dollars, and nothing downstream — pricing, has conversion, the
        // morning count — has an answer for it.
        RuleFor(x => x.Kind).IsInEnum().WithName(localizer["PropertyName.Kind"]);

        RuleFor(x => x)
            .Must(x => x.Asset.IsValid())
            .WithName(localizer["PropertyName.Kind"])
            .WithMessage(localizer["Valuable.InvalidReference"]);

        // A price without its currency is "50,000 of what?", which is not a price. The pair travels
        // together or not at all.
        RuleFor(x => x.ValuationCurrency)
            .NotNull()
            .When(x => x.Amount is not null || x.UnitPrice is not null)
            .WithName(localizer["PropertyName.Currency"]);

        RuleFor(x => x.ValuationCurrency)
            .Must(unit => unit!.Value.IsCurrency())
            .When(x => x.ValuationCurrency is not null)
            .WithName(localizer["PropertyName.Currency"]);

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
