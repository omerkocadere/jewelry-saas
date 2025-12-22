namespace KuyumSmart.Application.Tenants.GetAll;

public class GetAllTenantsQueryValidator : AbstractValidator<GetAllTenantsQuery>
{
    public GetAllTenantsQueryValidator()
    {
        // SearchTerm minimum length validation (3 chars for better tenant search quality)
        RuleFor(x => x.SearchTerm)
            .MinimumLength(3)
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm))
            .WithMessage("Arama terimi en az 3 karakter olmalıdır");
    }
}
