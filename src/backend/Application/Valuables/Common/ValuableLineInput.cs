using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>One valuable a drawer command moves, and how much of it.</summary>
/// <param name="Quantity">
/// A positive magnitude. Direction comes from the command — a movement's type, a transfer's two ends —
/// never from a sign; see <c>VaultMovement.Create</c>.
/// </param>
/// <remarks>
/// The line of a hand-typed movement and of a transfer alike. The two were separate records with the
/// same five fields and the same rules, which is two places for "22-karat US dollars" to slip through.
/// </remarks>
public sealed record ValuableLineInput(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity
)
{
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);
}

/// <summary>What every valuable line must be, whichever command carries it.</summary>
internal sealed class ValuableLineInputValidator : AbstractValidator<ValuableLineInput>
{
    public ValuableLineInputValidator(ILocalizer localizer)
    {
        // A positive magnitude only. Direction travels in the command, never in the sign, and a zero line
        // moves no quantity while adding a line to the drawer's history.
        RuleFor(x => x.Quantity).GreaterThan(0).WithName(localizer["PropertyName.Quantity"]);

        RuleFor(x => x.Kind).IsInEnum().WithName(localizer["PropertyName.Kind"]);

        // Exactly one discriminator, and of the right family for its kind. Without this a line can claim
        // to be 22-karat US dollars, and nothing downstream — has conversion, the morning count — has an
        // answer for it.
        RuleFor(x => x)
            .Must(x => x.Asset.IsValid())
            .WithName(localizer["PropertyName.Kind"])
            .WithMessage(localizer["Valuable.InvalidReference"]);
    }
}
