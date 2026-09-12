using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.CurrentAccounts.PostEntry;

public class PostCurrentAccountEntryCommandValidator : AbstractValidator<PostCurrentAccountEntryCommand>
{
    public PostCurrentAccountEntryCommandValidator(ILocalizer localizer, IExchangeRateService exchangeRates)
    {
        RuleFor(x => x.CustomerId).GreaterThan(0).WithName(localizer["PropertyName.CustomerId"]);

        RuleFor(x => x.Unit).IsInEnum().WithName(localizer["PropertyName.Unit"]);

        // A positive magnitude only. Direction travels in the entry type, never in the sign, and a
        // zero entry moves no balance while adding a line to every statement from here on.
        RuleFor(x => x.Amount).GreaterThan(0).WithName(localizer["PropertyName.Amount"]);

        // Which types may be typed in by hand is CurrentAccountEntryTypeExtensions.IsPostableByHand,
        // checked in the handler so the counter reads why rather than "EntryType is invalid".
        RuleFor(x => x.EntryType).IsInEnum().WithName(localizer["PropertyName.EntryType"]);

        // The two correction types go either way, so they refuse to be posted without being told
        // which. Better a field error than a guess: a wrong guess reverses a balance in silence.
        RuleFor(x => x.Direction)
            .NotNull()
            .When(x => x.EntryType.NaturalSign() is null)
            .WithName(localizer["PropertyName.Direction"]);

        // A collection into a drawer is cash arriving, and sterling cannot arrive: nothing can put a
        // has gram rate against it, so the deposit would reach VaultPosting, fail to seal and come
        // back as ArrivalNotCosted -- a 409 over a unit the counter picked in a field still on screen,
        // with no rate field beside it because there is no rate to type. A payment out is untouched:
        // it relieves at an average the drawer already holds, in has. See
        // SettlementUnitExtensions.CanBeSealedInHas.
        //
        // Money only, and the exclusion is the point. CanBeSealedInHas is false for has gram and fine
        // silver too -- they have no DisplayCurrency -- so unscoped this rule reached a gold debt
        // settled in grams and refused it as an unpriceable *currency*, about the has gram itself.
        // The handler's own refusal says the true thing ("a drawer has no row that means has gram",
        // CurrentAccountErrors.VaultNotForMetalUnit) and never ran, so one mistake read two different
        // ways depending only on which way the money was going.
        RuleFor(x => x.Unit)
            .Must(unit => unit.CanBeSealedInHas())
            .When(x => x.VaultId is not null && x.EntryType == CurrentAccountEntryType.Collection && !x.Unit.IsMetal())
            .WithName(localizer["PropertyName.Unit"])
            .WithMessage(localizer[VaultErrors.CurrencyNotPriceable.Code]);

        // What a typed has gram rate is allowed to be — see TypedPureGoldRateRule, which is the same
        // rule the fiş and a hand-posted movement apply. The currency is the entry's own unit, which
        // is what the handler declares against; a metal unit names none and asks no rate question.
        this.MustCarryATypedPureGoldRate(
            x => x.EnteredPureGoldRate,
            x => x.Unit.ToDisplayCurrency(),
            exchangeRates,
            localizer
        );

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
