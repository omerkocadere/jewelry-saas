namespace KuyumSmart.Application.CurrentAccounts.SetCreditLimit;

public class SetCreditLimitCommandValidator : AbstractValidator<SetCreditLimitCommand>
{
    public SetCreditLimitCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.CustomerId).GreaterThan(0).WithName(localizer["PropertyName.CustomerId"]);

        RuleFor(x => x.Limit).GreaterThanOrEqualTo(0).When(x => x.Limit.HasValue).WithName(localizer["PropertyName.CreditLimit"]);

        // "50,000 of what?" — a limit whose unit is unknown cannot be checked against anything. The
        // domain refuses it too; catching it here makes it a field error instead of a 500.
        RuleFor(x => x.Unit).NotNull().IsInEnum().When(x => x.Limit.HasValue).WithName(localizer["PropertyName.Unit"]);
    }
}
