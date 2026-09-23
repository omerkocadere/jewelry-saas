using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.RecordMovement;

public class RecordVaultMovementCommandValidator : AbstractValidator<RecordVaultMovementCommand>
{
    public RecordVaultMovementCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        // Which types may be typed in by hand is VaultMovementTypeExtensions.IsRecordableByHand,
        // checked in the handler so the counter reads why rather than "MovementType is invalid".
        RuleFor(x => x.MovementType).IsInEnum().WithName(localizer["PropertyName.MovementType"]);

        RuleFor(x => x.Lines).NotEmpty().WithName(localizer["PropertyName.Items"]);

        // The line rules need the movement's direction — sterling may leave a drawer but not enter one —
        // so the child validator is built per command rather than once.
        RuleForEach(x => x.Lines).SetValidator(command => new VaultMovementLineValidator(localizer, command.MovementType));

        // Refused rather than summed, the same call a transfer makes: two lines of çeyrek are far more
        // often a double tap than a deliberate five.
        RuleFor(x => x.Lines)
            .Must(lines => lines.Select(line => line.Asset).Distinct().Count() == lines.Count)
            .When(x => x.Lines is { Count: > 1 })
            .WithName(localizer["PropertyName.Items"])
            .WithMessage(localizer["Vault.DuplicateAsset"]);

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}

/// <summary>One valuable of a hand-typed movement.</summary>
internal sealed class VaultMovementLineValidator : AbstractValidator<VaultMovementLine>
{
    public VaultMovementLineValidator(ILocalizer localizer, VaultMovementType movementType)
    {
        // A positive magnitude only. Direction travels in the movement type, never in the sign, and a
        // zero movement moves no quantity while adding a line to the drawer's history.
        RuleFor(x => x.Quantity).GreaterThan(0).WithName(localizer["PropertyName.Quantity"]);

        // Exactly one discriminator, and of the right family for its kind. Without this a row can
        // claim to be 22-karat US dollars, and nothing downstream — has conversion, the morning count —
        // has an answer for it.
        RuleFor(x => x.Kind).IsInEnum().WithName(localizer["PropertyName.Kind"]);

        RuleFor(x => x)
            .Must(x => x.Asset.IsValid())
            .WithName(localizer["PropertyName.Kind"])
            .WithMessage(localizer["Valuable.InvalidReference"]);

        // Sterling cannot be put into a drawer: nothing quotes a has rate for it, so a drawer holding
        // it could never be totalled in has. Refused on the line's currency, where the counter picked
        // it. A departure is left alone — it can only take out sterling an older row left behind, and
        // refusing it would strand that money in the drawer. See
        // SettlementUnitExtensions.CanBeValuedInHas.
        RuleFor(x => x.Currency)
            .Must(unit => unit!.Value.CanBeValuedInHas())
            .When(x => x.Kind == ValuableKind.Cash && x.Currency is not null && movementType.NaturalSign() is 1)
            .WithName(localizer["PropertyName.Currency"])
            .WithMessage(localizer[VaultErrors.CurrencyNotPriceable.Code]);
    }
}
