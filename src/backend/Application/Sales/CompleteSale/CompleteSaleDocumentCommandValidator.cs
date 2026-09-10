using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Sales.CompleteSale;

public class CompleteSaleDocumentCommandValidator : AbstractValidator<CompleteSaleDocumentCommand>
{
    public CompleteSaleDocumentCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        RuleFor(x => x.Currency).IsInEnum().WithName(localizer["PropertyName.Currency"]);

        // Undefined past this, IsMetal() reads any out-of-range value as metal (it is
        // `unit >= SettlementUnit.PureGoldGram`), and ResolveResidualAsync would hand it straight to
        // GetMetalGramRateAsync — which now throws for a code it cannot map, rather than the silent
        // "priced as gold" a cast-in value used to fall through to.
        RuleFor(x => x.CurrentAccountUnit).IsInEnum().WithName(localizer["PropertyName.Unit"]);

        RuleFor(x => x.Notes).MaximumLength(1000).WithName(localizer["PropertyName.Notes"]);

        RuleForEach(x => x.Items).SetValidator(new SaleItemInputValidator(localizer));
        RuleForEach(x => x.Tenders).SetValidator(new SaleTenderInputValidator(localizer));

        // A document that gives and takes the same valuable describes no exchange, and the drawer
        // books a gain on it anyway — see SaleLines.GivenAndTaken for what that costs. Refused here
        // rather than repaired downstream: the arithmetic is right, and it is the document that is
        // describing something that did not happen.
        RuleFor(x => x)
            .Must(x => SaleLines.GivenAndTaken(x.Items, x.Tenders).Count == 0)
            .WithName(localizer["PropertyName.Items"])
            .WithMessage(localizer["Sale.ValuableGivenAndTaken"]);

        // A zero rate is not a rate: it is used as a divisor, and a fiş sealed at zero loses every
        // figure on it. Absence is valid — while the feed can speak this field is never filled in.
        RuleForEach(x => x.EnteredPureGoldRates)
            .Must(entered => entered.Rate > 0m)
            .When(x => x.EnteredPureGoldRates is not null)
            .WithName(localizer["PropertyName.Rate"]);
    }

    private sealed class SaleItemInputValidator : AbstractValidator<SaleItemInput>
    {
        public SaleItemInputValidator(ILocalizer localizer)
        {
            // Either a barcoded piece or a valuable — never both, never neither. A line that is both
            // would price the ring and take a coin out of the drawer for it.
            RuleFor(x => x)
                .Must(x => x.ProductId.HasValue ^ x.Kind.HasValue)
                .WithName(localizer["PropertyName.Product"])
                .WithMessage(localizer["Valuable.InvalidReference"]);

            // Skipped for a product: its quantity is fixed at one piece and the input's is ignored.
            //
            // The ceiling belongs here as much as on the price, and was missing: a valuable line is
            // quantity × unit price, so an unbounded quantity reaches `decimal(18,2)` through
            // `ItemsTotal` just as surely as an unbounded price would — the tender side of this same
            // validator says so about its own quantity and then bounds it.
            RuleFor(x => x.Quantity)
                .GreaterThan(0)
                .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
                .WithMessage(localizer.Format("Validation.Price.Max", ValidationLimits.MaxTypedAmount))
                .When(x => x.ProductId is null)
                .WithName(localizer["PropertyName.Quantity"]);

            // Zero is allowed — a piece thrown in for free is a real thing at a counter. Negative is
            // not: it would be a refund smuggled into a sale line, where nothing reverses it.
            //
            // The ceiling is ValidationLimits.MaxTypedAmount, the same one the product screen applies:
            // a mistyped price rides straight through to Product.SoldPrice, where every sales report
            // averages it in. The product screen has refused such a figure all along; the till, which
            // is where prices are actually typed, did not. It bounds whichever figure the seller
            // entered — a rate under PerUnit, the line's whole money under Lot — and both are what
            // reaches the ledger.
            RuleFor(x => x.Price)
                .GreaterThanOrEqualTo(0)
                .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
                .WithMessage(localizer.Format("Validation.Price.Max", ValidationLimits.MaxTypedAmount))
                .WithName(localizer["PropertyName.Price"]);

            // Nothing cross-checks a price against a total, because only one of them travels. The
            // basis says which, and an out-of-range basis would silently be read as PerUnit.
            RuleFor(x => x.Basis).IsInEnum().WithName(localizer["PropertyName.Price"]);

            RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
        }
    }

    private sealed class SaleTenderInputValidator : AbstractValidator<SaleTenderInput>
    {
        public SaleTenderInputValidator(ILocalizer localizer)
        {
            RuleFor(x => x.TenderKind).IsInEnum().WithName(localizer["PropertyName.TenderKind"]);

            // The ceiling has to sit here too, not only on the price. A money tender counts banknotes:
            // its quantity *is* the amount and its unit price is 1, so bounding the price alone left a
            // cash or card line free to run to decimal(18,2) — the hole this ceiling was added to
            // close, missed on the commonest line at the counter.
            RuleFor(x => x.Quantity)
                .GreaterThan(0)
                .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
                .WithMessage(localizer.Format("Validation.Price.Max", ValidationLimits.MaxTypedAmount))
                .WithName(localizer["PropertyName.Quantity"]);

            RuleFor(x => x.Price)
                .GreaterThanOrEqualTo(0)
                .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
                .WithMessage(localizer.Format("Validation.Price.Max", ValidationLimits.MaxTypedAmount))
                .WithName(localizer["PropertyName.Price"]);

            RuleFor(x => x.Basis).IsInEnum().WithName(localizer["PropertyName.Price"]);

            // Exactly the discriminator this tender's substance needs. Without it a line can claim to
            // be 22-karat dollars, and nothing downstream has an answer for that.
            RuleFor(x => x)
                .Must(x => x.Asset.IsValid())
                .WithName(localizer["PropertyName.TenderKind"])
                .WithMessage(localizer["Valuable.InvalidReference"]);

            // Sterling money cannot be taken at all, because nothing can put a has gram rate against
            // it: the tender would reach VaultPosting as an arrival, fail to seal and bring the whole
            // fiş down with ArrivalNotCosted, a 409 whose message names no line. Said here so the
            // refusal arrives against the tender that caused it.
            //
            // A sterling card used to be exempt, on the grounds that its money was at the bank and
            // wrote no drawer movement. It writes one now — into the account it settles in, which is a
            // holding like any other — so the exemption would only have moved the 409 rather than
            // avoided it. There is no sterling account to settle into either: Vault.OpenBankAccount
            // refuses the currency for the same reason this rule does.
            RuleFor(x => x.Currency)
                .Must(unit => unit!.Value.CanBeSealedInHas())
                .When(x => x.Currency is not null && x.TenderKind.ToValuableKind() == ValuableKind.Cash)
                .WithName(localizer["PropertyName.Currency"])
                .WithMessage(localizer[VaultErrors.CurrencyNotPriceable.Code]);

            // A havale or a card that does not say where it landed answers none of the questions it
            // exists for — chiefly "which terminal took today's takings", which the bank's statement
            // asks every morning.
            RuleFor(x => x.SettlementVaultId)
                .NotNull()
                .When(x => x.TenderKind.SettlesAtABank())
                .WithName(localizer["PropertyName.BankAccount"]);

            // And the negative half, which was missing: nothing stopped a cash line carrying an
            // account id, and unlike the card fields below it was not dropped on the way in — it was
            // persisted, so a banknote could name the account it never went near.
            RuleFor(x => x.SettlementVaultId)
                .Null()
                .When(x => !x.TenderKind.SettlesAtABank())
                .WithName(localizer["PropertyName.BankAccount"]);

            RuleFor(x => x.Instalments)
                .InclusiveBetween(1, SaleTenderCardTerms.MaxInstalments)
                .When(x => x.Instalments is not null)
                .WithName(localizer["PropertyName.Instalments"]);

            // Only a card is split over months. On anything else it is a number nobody would read
            // again and that would quietly appear on the fiş.
            RuleFor(x => x.Instalments)
                .Null()
                .When(x => !x.TenderKind.AllowsInstalments())
                .WithName(localizer["PropertyName.Instalments"]);

            // A card states its commission, under every condition. Zero is a statement — an
            // interest-free single charge is a real product — and blank is the absence of one, which
            // would put a card on the fiş that the shop knows nothing about. The frontend asks both
            // questions and pre-fills the rate from the terminal's sheet; this is the rule itself,
            // which is not a thing a client is allowed to hold.
            RuleFor(x => x.CommissionRate)
                .NotNull()
                .When(x => x.TenderKind.AllowsInstalments())
                .WithName(localizer["PropertyName.CommissionRate"]);

            RuleFor(x => x.CommissionBearer)
                .NotNull()
                .When(x => x.TenderKind.AllowsInstalments())
                .WithName(localizer["PropertyName.CommissionBearer"]);

            // The same bound the commission sheet enforces, from the same constant — they were two
            // literals before, and they disagreed: the sheet refused 100 and the fiş took it, so a
            // rate the counter could never be offered was still storable by typing it into the line.
            RuleFor(x => x.CommissionRate)
                .GreaterThanOrEqualTo(0m)
                .LessThan(SaleTenderCardTerms.CommissionRateCeiling)
                .When(x => x.CommissionRate is not null)
                .WithMessage(localizer["Validation.CommissionRate.Range"])
                .WithName(localizer["PropertyName.CommissionRate"]);

            // Only a card carries a bank's cut, and only a card has anywhere to record it —
            // SaleTenderCardTerms is the one place CommissionRate and CommissionBearer live. Sent on
            // a cash or havale line they used to be accepted and then dropped on the floor, so the
            // fiş reported a net the shop never received. Refused, so nothing goes missing quietly.
            RuleFor(x => x.CommissionRate)
                .Null()
                .When(x => !x.TenderKind.AllowsInstalments())
                .WithName(localizer["PropertyName.CommissionRate"]);

            // The third negative rule, completing the trio. `Instalments` and `CommissionRate` each
            // refuse to be sent on a non-card; the bearer did not, so a cash line could carry one and
            // have it silently dropped by `CardTerms` — the same "on the floor" failure the rate's own
            // note above says was fixed, left standing on its neighbour.
            RuleFor(x => x.CommissionBearer)
                .Null()
                .When(x => !x.TenderKind.AllowsInstalments())
                .WithName(localizer["PropertyName.CommissionBearer"]);

            RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
        }
    }
}
