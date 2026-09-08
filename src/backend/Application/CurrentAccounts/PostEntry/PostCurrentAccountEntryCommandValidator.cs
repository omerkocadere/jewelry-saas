using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.CurrentAccounts.PostEntry;

public class PostCurrentAccountEntryCommandValidator : AbstractValidator<PostCurrentAccountEntryCommand>
{
    public PostCurrentAccountEntryCommandValidator(ILocalizer localizer)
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
        RuleFor(x => x.Unit)
            .Must(unit => unit.CanBeSealedInHas())
            .When(x => x.VaultId is not null && x.EntryType == CurrentAccountEntryType.Collection)
            .WithName(localizer["PropertyName.Unit"])
            .WithMessage(localizer[VaultErrors.CurrencyNotPriceable.Code]);

        // Zero is not a rate, and below zero is not a number anybody typed on purpose.
        RuleFor(x => x.EnteredPureGoldRate)
            .GreaterThan(0)
            .When(x => x.EnteredPureGoldRate is not null)
            .WithName(localizer["PropertyName.Rate"]);

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
