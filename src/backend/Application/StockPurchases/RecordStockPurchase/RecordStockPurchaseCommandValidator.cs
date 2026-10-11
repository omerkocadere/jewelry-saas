using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.StockPurchases.RecordStockPurchase;

public class RecordStockPurchaseCommandValidator : AbstractValidator<RecordStockPurchaseCommand>
{
    /// <summary>
    /// The most lines one purchase carries. A delivery is a handful of rates; a hundred lines is a
    /// paste gone wrong, and every one of them is a row on the drawer's history.
    /// </summary>
    public const int MaxLines = 50;

    /// <summary>
    /// How far ahead of the server's clock a date may be: a phone whose clock runs a little fast sends
    /// "now" a minute or two in the future.
    /// </summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    public RecordStockPurchaseCommandValidator(ILocalizer localizer, TimeProvider timeProvider)
    {
        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.Supplier"]);
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        // A delivery is entered when it arrived or later, never ahead of it. Dated tomorrow, it would sit
        // on the supplier's statement and the drawer's history after movements that really came later —
        // and a cancellation, stamped now, would sort before the purchase it undoes.
        RuleFor(x => x.OccurredAt)
            .Must(at => at is null || at <= timeProvider.GetUtcNow().Add(ClockSkew))
            .WithName(localizer["PropertyName.Date"])
            .WithMessage(localizer["StockPurchase.OccurredAt.InFuture"]);

        RuleFor(x => x.Lines).NotEmpty().WithName(localizer["PropertyName.Items"]);

        RuleFor(x => x.Lines)
            .Must(lines => lines.Count <= MaxLines)
            .When(x => x.Lines is not null)
            .WithName(localizer["PropertyName.Items"])
            .WithMessage(localizer.Format("StockPurchase.TooManyLines", MaxLines));

        // NotNull first: JSON binding never refuses a null element ("lines": [null]), and a child
        // validator is not run on one — the handler would then dereference it and answer 500.
        RuleForEach(x => x.Lines)
            .NotNull()
            .WithName(localizer["PropertyName.Items"])
            .SetValidator(new StockPurchaseLineInputValidator(localizer));

        RuleFor(x => x.Notes).MaximumLength(1000).WithName(localizer["PropertyName.Notes"]);
    }
}

/// <summary>What one typed line must be before the domain is asked to build it.</summary>
internal sealed class StockPurchaseLineInputValidator : AbstractValidator<StockPurchaseLineInput>
{
    public StockPurchaseLineInputValidator(ILocalizer localizer)
    {
        // Alloyed gold only: the goods land as ValuableKind.GoldJewelry, a drawer has no row for unbarcoded
        // silver, and 24 ayar is gram altın rather than a piece of jewellery.
        RuleFor(x => x.Purity)
            .Must(purity => KaratFineness.AlloyedGoldKarats.Contains(purity))
            .WithName(localizer["PropertyName.Purity"])
            .WithMessage(localizer["StockPurchase.Purity.NotJewelry"]);

        // A scale reading: positive, and two decimals — the column is (9,2) and a third digit would be
        // rounded away under the figure the supplier is debited with.
        RuleFor(x => x.Grams)
            .GreaterThan(0)
            .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
            .PrecisionScale(9, 2, ignoreTrailingZeros: true)
            .WithName(localizer["PropertyName.Grams"]);

        RuleFor(x => x.LabourUnit)
            .Must(StockPurchaseLine.IsLabourUnit)
            .WithName(localizer["PropertyName.LabourUnit"])
            .WithMessage(localizer["StockPurchase.LabourUnit.Invalid"]);

        // Milyem is a fraction below one, to the milyem — the bound and the digits a product's işçilik
        // has. Money a gram is a rate, kept to the four decimals every rate here is.
        RuleFor(x => x.LabourRate)
            .InclusiveBetween(0m, StockPurchaseLine.MaxFineLabourRate)
            .PrecisionScale(4, 3, ignoreTrailingZeros: true)
            .When(x => x.LabourUnit is SettlementUnit.PureGoldGram)
            .WithName(localizer["PropertyName.LabourRate"]);

        RuleFor(x => x.LabourRate)
            .InclusiveBetween(0m, ValidationLimits.MaxTypedAmount)
            .PrecisionScale(18, 4, ignoreTrailingZeros: true)
            .When(x => x.LabourUnit is not SettlementUnit.PureGoldGram)
            .WithName(localizer["PropertyName.LabourRate"]);

        // A comparison on a nullable struct passes null — a line nobody counted names no pieces.
        RuleFor(x => x.PieceCount).GreaterThan(0).WithName(localizer["PropertyName.PieceCount"]);

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
