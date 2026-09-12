using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.RecordMovement;

public class RecordVaultMovementCommandValidator : AbstractValidator<RecordVaultMovementCommand>
{
    public RecordVaultMovementCommandValidator(ILocalizer localizer, IExchangeRateService exchangeRates)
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

        // What a valuable cost is knowable only to the person putting it in the drawer, and the
        // drawer can never work it out afterwards. An arrival carrying no figure leaves the whole
        // position for that valuable uncostable -- CarryingUnitCost returns null while a single one
        // stands -- so every later payout out of it books no profit. The screen used to send null
        // here for everything, and twenty grams of hand-posted hurda cost a shop every profit figure
        // it would ever have quoted on 22 ayar.
        RuleFor(x => x.Amount).NotNull().When(MustDeclareValue).WithName(localizer["PropertyName.Amount"]);

        // Free is a real answer -- inherited stock, a gift settled at nothing. Negative is not: metal
        // cannot have cost less than nothing to acquire, and the position would carry the difference
        // as invented profit the moment it left.
        RuleFor(x => x.Amount)
            .GreaterThanOrEqualTo(0)
            .When(x => x.Amount is not null)
            .WithName(localizer["PropertyName.Amount"]);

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

        // Sterling is refused here rather than by the drawer. Nothing can put a has gram rate against
        // it, so the movement would reach VaultPosting, fail to seal, and come back as
        // ArrivalNotCosted -- a 409 raised over a currency the counter picked in a field that is still
        // on screen, with the rate field hidden because there is no rate to type. See
        // SettlementUnitExtensions.CanBeSealedInHas; departures are untouched, since they relieve at an
        // average already in has.
        RuleFor(x => x.Currency)
            .Must(unit => unit!.Value.CanBeSealedInHas())
            .When(x => x.Kind == ValuableKind.Cash && x.Currency is not null && IsArrival(x))
            .WithName(localizer["PropertyName.Currency"])
            .WithMessage(localizer[VaultErrors.CurrencyNotPriceable.Code]);

        RuleFor(x => x.ValuationCurrency)
            .Must(unit => unit!.Value.CanBeSealedInHas())
            .When(x => x.Kind != ValuableKind.Cash && x.ValuationCurrency is not null && IsArrival(x))
            .WithName(localizer["PropertyName.Currency"])
            .WithMessage(localizer[VaultErrors.CurrencyNotPriceable.Code]);

        // Money is valued in its own money, and nothing else was checking it. A hundred dollars posted
        // with ValuationCurrency = TRY reaches VaultMovement.Create, which prices cash at its own
        // quantity, and the drawer seals a hundred *dollars* at the lira rate: a CASH:USD row costing
        // what a hundred lira costs, wrong by the exchange rate and unrecoverable, because nothing
        // rewrites a sealed movement. The fiş path never produced it — it always sends an Amount — so
        // this closes the hand-posted door, and a bank account makes hand-posted money commoner.
        RuleFor(x => x.ValuationCurrency)
            .Must((command, unit) => unit == command.Currency)
            .When(x => x.Kind == ValuableKind.Cash && x.ValuationCurrency is not null)
            .WithName(localizer["PropertyName.Currency"]);

        // What a typed has gram rate is allowed to be — see TypedPureGoldRateRule, which is the same
        // rule the fiş and a cari entry apply.
        this.MustCarryATypedPureGoldRate(x => x.EnteredPureGoldRate, x => x.SealCurrency, exchangeRates, localizer);

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }

    /// <summary>Whether this movement has to say what the valuable was worth.</summary>
    /// <remarks>
    /// <b>An arrival of something that is not money.</b> Money prices itself, so a caller omitting
    /// its value is withholding no judgement; a departure is relieved at the average the drawer
    /// already holds, in has, and needs no figure at all. What is left is the one case where only a
    /// person knows the answer and the ledger has nothing to derive it from.
    /// </remarks>
    private static bool MustDeclareValue(RecordVaultMovementCommand command) =>
        command.Kind != ValuableKind.Cash && IsArrival(command);

    /// <summary>Whether this movement puts something <i>into</i> the drawer.</summary>
    /// <remarks>
    /// The direction the seal rules are about: only an arrival needs a cost, and only an arrival is
    /// refused when nothing can establish one.
    /// </remarks>
    private static bool IsArrival(RecordVaultMovementCommand command) => command.MovementType.NaturalSign() is 1;
}
