using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.CurrentAccounts.PostEntry;

public class PostCurrentAccountEntryCommandValidator : AbstractValidator<PostCurrentAccountEntryCommand>
{
    public PostCurrentAccountEntryCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CounterpartyId).GreaterThan(0).WithName(localizer["PropertyName.CounterpartyId"]);

        RuleFor(x => x.Unit).IsInEnum().WithName(localizer["PropertyName.Unit"]);

        // A positive magnitude only. Direction travels in the entry type, never in the sign, and a
        // zero entry moves no balance while adding a line to every statement from here on. Zero as the
        // ledger holds it: 0,004 is typed as something and would be stored as nothing.
        RuleFor(x => CurrentAccountEntry.AtLedgerPrecision(x.Amount))
            .GreaterThan(0)
            .OverridePropertyName(nameof(PostCurrentAccountEntryCommand.Amount))
            .WithName(localizer["PropertyName.Amount"]);

        // Which types may be typed in by hand is CurrentAccountEntryTypeExtensions.IsPostableByHand,
        // checked in the handler so the counter reads why rather than "EntryType is invalid".
        RuleFor(x => x.EntryType).IsInEnum().WithName(localizer["PropertyName.EntryType"]);

        // The two correction types go either way, so they refuse to be posted without being told
        // which. Better a field error than a guess: a wrong guess reverses a balance in silence.
        RuleFor(x => x.Direction)
            .NotNull()
            .When(x => x.EntryType.NaturalSign() is null)
            .WithName(localizer["PropertyName.Direction"]);

        // Money that changed hands lands somewhere a count can find it: the drawer it went into, or the
        // account a havale reached. Left empty, a collection settles the debt and the money reaches no
        // till — the count comes out over and no screen can say why. Only the two money types, and
        // only in a currency: a has gram debt settles in metal the fiş records, and a correction moves
        // nothing at all.
        RuleFor(x => x.VaultId)
            .NotNull()
            .When(x =>
                x.EntryType is CurrentAccountEntryType.Collection or CurrentAccountEntryType.Payment
                && !x.Unit.IsMetal()
            )
            .WithName(localizer["PropertyName.VaultId"])
            .WithMessage(localizer["Validation.CurrentAccount.VaultRequired"]);

        // A collection into a drawer is cash arriving, and sterling cannot arrive: nothing quotes a has
        // rate for it, so a drawer holding it could never be totalled in has. Refused here, on the unit
        // the counter picked, rather than discovered on the Kasa screen. A payment out is left alone —
        // it can only take out sterling an older row left behind. See
        // SettlementUnitExtensions.CanBeValuedInHas.
        //
        // Money only, and the exclusion is the point. CanBeValuedInHas is false for has gram and fine
        // silver too -- they have no DisplayCurrency -- so unscoped this rule reached a gold debt
        // settled in grams and refused it as an unpriceable *currency*, about the has gram itself.
        // The handler's own refusal says the true thing ("a drawer has no row that means has gram",
        // CurrentAccountErrors.VaultNotForMetalUnit) and never ran, so one mistake read two different
        // ways depending only on which way the money was going.
        RuleFor(x => x.Unit)
            .Must(unit => unit.CanBeValuedInHas())
            .When(x => x.VaultId is not null && x.EntryType == CurrentAccountEntryType.Collection && !x.Unit.IsMetal())
            .WithName(localizer["PropertyName.Unit"])
            .WithMessage(localizer[VaultErrors.CurrencyNotPriceable.Code]);

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);
    }
}
