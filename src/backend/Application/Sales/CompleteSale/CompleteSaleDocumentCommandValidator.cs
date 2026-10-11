using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Sales.CompleteSale;

public class CompleteSaleDocumentCommandValidator : AbstractValidator<CompleteSaleDocumentCommand>
{
    public CompleteSaleDocumentCommandValidator(ILocalizer localizer, IExchangeRateService exchangeRates)
    {
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        // A body that leaves the lock out binds it as the empty id. Whether a named lock still stands is
        // RateLockBehaviour's question, asked after this one.
        RuleFor(x => x.RateLockId).NotEmpty().WithName(localizer["PropertyName.RateLockId"]);

        RuleFor(x => x.Currency).IsInEnum().WithName(localizer["PropertyName.Currency"]);

        // Undefined past this, IsMetal() reads any out-of-range value as metal (it is
        // `unit >= SettlementUnit.PureGoldGram`), and ResolveResidual would size the debt as grams of
        // a metal the value does not name — silently, at the gold rate.
        RuleFor(x => x.CurrentAccountUnit).IsInEnum().WithName(localizer["PropertyName.Unit"]);

        RuleFor(x => x.Notes).MaximumLength(1000).WithName(localizer["PropertyName.Notes"]);

        // NotNull first: JSON binding never refuses a null element ("items": [null]), and a child
        // validator is not run on one — the handler would then dereference it and answer 500.
        RuleForEach(x => x.Items)
            .NotNull()
            .WithName(localizer["PropertyName.Items"])
            .SetValidator(new SaleItemInputValidator(localizer));
        RuleForEach(x => x.Tenders)
            .NotNull()
            .WithName(localizer["PropertyName.Tenders"])
            .SetValidator(new SaleTenderInputValidator(localizer));

        // A document that gives and takes the same valuable describes an exchange that did not
        // happen — see SaleLines.GivenAndTaken for what that costs. Refused here rather than repaired
        // downstream: the arithmetic is right, and it is the document that is wrong. It reads every
        // line, so it waits until none is null — that line is already refused above, by name.
        RuleFor(x => x)
            .Must(x => SaleLines.GivenAndTaken(x.Items, x.Tenders).Count == 0)
            .When(x => x.Items?.All(item => item is not null) != false && x.Tenders?.All(t => t is not null) != false)
            .WithName(localizer["PropertyName.Items"])
            .WithMessage(localizer["Sale.ValuableGivenAndTaken"]);

        // What a typed has gram rate is allowed to be — see EnteredPureGoldRateValidator. A child
        // validator because each entry carries its own currency, and the bound is measured against that
        // currency's last known rate. Absence is valid — while the feed can speak this list is never
        // sent.
        RuleForEach(x => x.EnteredPureGoldRates)
            .SetValidator(new EnteredPureGoldRateValidator(localizer, exchangeRates))
            .When(x => x.EnteredPureGoldRates is not null);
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

            // An item line's kind is any ValuableKind off the wire, and the handler would take whatever
            // is a valid valuable. Unbarcoded jewellery is one, and it does not go on a fiş — see
            // ValuableKindExtensions.IsOnTheCounter. The tender side cannot name it at all.
            RuleFor(x => x.Kind)
                .Must(kind => kind!.Value.IsOnTheCounter())
                .When(x => x.Kind.HasValue)
                .WithName(localizer["PropertyName.Kind"])
                .WithMessage(localizer[ValuableErrors.NotOnTheCounter.Code]);

            // Gold is taken in at any karat but handed out at one: gram altın. 22 ayar and 14 ayar leave as
            // finished pieces, which are barcoded stock — see ValuableErrors.OnlyGramGoldIsHandedOut.
            RuleFor(x => x.Purity)
                .Must(purity => purity == KaratFineness.GramGoldKarat)
                .When(x => x.Kind == ValuableKind.Gold)
                .WithName(localizer["PropertyName.Purity"])
                .WithMessage(localizer[ValuableErrors.OnlyGramGoldIsHandedOut.Code]);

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

            // Sterling money cannot be taken at all. Every tender lands in a vault — the drawer, or the
            // account a card or a havale settles in — and nothing quotes a has rate for sterling, so a
            // vault holding it could never be totalled in has. Said here so the refusal arrives
            // against the tender that caused it.
            //
            // A card or a havale is no exception: its money lands in a bank account, which is a vault
            // like the till. There is no sterling account to settle into either — Vault.OpenBankAccount
            // refuses the currency for the same reason this rule does.
            RuleFor(x => x.Currency)
                .Must(unit => unit!.Value.CanBeValuedInHas())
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

            // A card carries its terms; nothing else has anywhere to put them. One rule each way,
            // where there were six: three demanding the trio on a card and three refusing it
            // elsewhere, every one of them added after a field had been accepted and then dropped on
            // the floor — a cash line naming a bearer, a card arriving with no rate. Grouped on the
            // wire, "a non-card carrying card terms" is not a state a client can express, so there
            // is nothing left to talk back out of it.
            RuleFor(x => x.Card)
                .NotNull()
                .When(x => x.TenderKind.SettledByCard())
                .WithName(localizer["PropertyName.CommissionRate"]);

            RuleFor(x => x.Card)
                .Null()
                .When(x => !x.TenderKind.SettledByCard())
                .WithName(localizer["PropertyName.CommissionRate"]);

            RuleFor(x => x.Card!)
                .SetValidator(new SaleTenderCardInputValidator(localizer))
                .When(x => x.Card is not null);

            RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
        }
    }
}

/// <summary>
/// The bounds on one has gram rate typed at the counter, for a fiş that carries a list of them.
/// </summary>
/// <remarks>
/// <para><b>The one figure on a fiş that nothing downstream can check.</b> A rate typed while the feed
/// is silent values every money leg of the document, and so its profit, and converts a residual into a
/// metal debt the customer owes. None of it is rewritten afterwards, and every money field beside it
/// has been bounded by <see cref="ValidationLimits.MaxTypedAmount"/> all along. The fiş is the only
/// place a rate can be typed — a movement and a cari entry earn nothing and ask for none.</para>
///
/// <para>The rules are <see cref="TypedGramRateRules"/>, shared with the shop's own has fiyatı. The
/// last-known figure they measure against is the same one the counter is shown under the field, so the
/// client's ±10% notice and the server's refusal are measured against one number.</para>
/// </remarks>
internal sealed class EnteredPureGoldRateValidator : AbstractValidator<EnteredPureGoldRate>
{
    public EnteredPureGoldRateValidator(ILocalizer localizer, IExchangeRateService exchangeRates)
    {
        this.ApplyTypedGramRateRules(
            x => x.Rate,
            _ => SettlementUnit.PureGoldGram,
            x => x.Currency,
            localizer,
            exchangeRates
        );
    }
}

/// <summary>The bounds on a card's own three figures.</summary>
/// <remarks>
/// A child validator rather than three more rules on the tender, so the messages name the card's own
/// fields and "is this a card" is asked exactly once, by its parent.
/// </remarks>
internal sealed class SaleTenderCardInputValidator : AbstractValidator<SaleTenderCardInput>
{
    public SaleTenderCardInputValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Instalments)
            .InclusiveBetween(1, SaleTenderCardTerms.MaxInstalments)
            .When(x => x.Instalments is not null)
            .WithName(localizer["PropertyName.Instalments"]);

        // The same bound the commission sheet enforces, from the same constant — they were two
        // literals before, and they disagreed: the sheet refused 100 and the fiş took it, so a rate
        // the counter could never be offered was still storable by typing it into the line.
        //
        // Zero is a statement, not a blank: an interest-free single charge is a real product, which
        // is why the rate is non-nullable here and its absence is the absence of the whole card.
        RuleFor(x => x.CommissionRate)
            .GreaterThanOrEqualTo(0m)
            .LessThan(SaleTenderCardTerms.CommissionRateCeiling)
            .WithMessage(localizer["Validation.CommissionRate.Range"])
            .WithName(localizer["PropertyName.CommissionRate"]);

        RuleFor(x => x.Bearer).IsInEnum().WithName(localizer["PropertyName.CommissionBearer"]);
    }
}
