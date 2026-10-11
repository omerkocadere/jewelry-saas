namespace KuyumSmart.Application.Counterparties.GetCounterparties;

public sealed class GetCounterpartiesQueryValidator : AbstractValidator<GetCounterpartiesQuery>
{
    public GetCounterpartiesQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
    }
}
