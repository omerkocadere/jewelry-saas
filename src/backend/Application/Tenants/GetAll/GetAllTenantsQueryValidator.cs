namespace KuyumSmart.Application.Tenants.GetAll;

public class GetAllTenantsQueryValidator : AbstractValidator<GetAllTenantsQuery>
{
    public GetAllTenantsQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);

        // SearchTerm minimum length validation (3 chars for better tenant search quality)
        RuleFor(x => x.SearchTerm)
            .MinimumLength(3)
            .WithMessage(localizer.Format("Validation.SearchTerm.MinLength", 3))
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .WithName(localizer["PropertyName.SearchTerm"]);
    }
}
