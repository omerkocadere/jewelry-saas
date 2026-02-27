namespace KuyumSmart.Application.Tenants.GetAll;

public class GetAllTenantsQueryValidator : AbstractValidator<GetAllTenantsQuery>
{
    public GetAllTenantsQueryValidator(IValidationLocalizer localizer)
    {
        // SearchTerm minimum length validation (3 chars for better tenant search quality)
        RuleFor(x => x.SearchTerm)
            .MinimumLength(3)
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .WithName(_ => localizer["PropertyName.SearchTerm"]);
    }
}
