namespace KuyumSmart.Application.Valuables.GetCounterRate;

public sealed class GetCounterRateQueryValidator : AbstractValidator<GetCounterRateQuery>
{
    public GetCounterRateQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Metal).IsInEnum().WithName(localizer["PropertyName.Metal"]);
        RuleFor(x => x.Currency).IsInEnum().WithName(localizer["PropertyName.Currency"]);
    }
}
