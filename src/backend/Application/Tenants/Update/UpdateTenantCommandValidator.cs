namespace KuyumSmart.Application.Tenants.Update;

/// <summary>
/// Validator for UpdateTenantCommand.
/// </summary>
public class UpdateTenantCommandValidator : AbstractValidator<UpdateTenantCommand>
{
    public UpdateTenantCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Valid tenant ID is required.");

        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Tenant name is required.")
            .MaximumLength(200)
            .WithMessage("Tenant name cannot exceed 200 characters.");

        RuleFor(x => x.Description).MaximumLength(1000).WithMessage("Description cannot exceed 1000 characters.");

        RuleFor(x => x.ContactEmail)
            .MaximumLength(255)
            .WithMessage("Email cannot exceed 255 characters.")
            .EmailAddress()
            .When(x => !string.IsNullOrEmpty(x.ContactEmail))
            .WithMessage("Invalid email format.");

        RuleFor(x => x.ContactPhone).MaximumLength(50).WithMessage("Phone cannot exceed 50 characters.");
    }
}
