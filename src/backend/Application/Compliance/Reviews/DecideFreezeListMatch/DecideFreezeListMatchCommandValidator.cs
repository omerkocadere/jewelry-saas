using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.DecideFreezeListMatch;

public class DecideFreezeListMatchCommandValidator : AbstractValidator<DecideFreezeListMatchCommand>
{
    public DecideFreezeListMatchCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);
        RuleFor(x => x.Decision).IsInEnum();
        RuleFor(x => x.Reason)
            .NotEmpty()
            .When(x => x.Decision == FreezeListMatchDecision.FalsePositive)
            .WithName(localizer["PropertyName.DecisionReason"]);
        RuleFor(x => x.Reason).MaximumLength(1000).WithName(localizer["PropertyName.DecisionReason"]);
    }
}
