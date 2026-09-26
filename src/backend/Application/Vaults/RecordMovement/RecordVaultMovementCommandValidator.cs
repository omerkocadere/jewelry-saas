using KuyumSmart.Application.Valuables.Common;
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

        // A comparison on a nullable struct passes null — an ordinary entry replaces nothing.
        RuleFor(x => x.Replaces).GreaterThan(0).WithName(localizer["PropertyName.TransactionId"]);
    }
}

/// <summary>One valuable of a hand-typed movement: every line's rules, and the one only a movement has.</summary>
internal sealed class VaultMovementLineValidator : AbstractValidator<ValuableLineInput>
{
    public VaultMovementLineValidator(ILocalizer localizer, VaultMovementType movementType)
    {
        Include(new ValuableLineInputValidator(localizer));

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
