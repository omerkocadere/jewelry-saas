namespace KuyumSmart.Application.Tenants.Update;

/// <summary>
/// Validator for UpdateTenantCommand.
/// </summary>
public class UpdateTenantCommandValidator : AbstractValidator<UpdateTenantCommand>
{
    public UpdateTenantCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.Id)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.Tenant.Id.Invalid"])
            .WithName(_ => localizer["PropertyName.Id"]);

        RuleFor(x => x.Name).NotEmpty().MaximumLength(200).WithName(_ => localizer["PropertyName.Name"]);

        RuleFor(x => x.Description).MaximumLength(1000).WithName(_ => localizer["PropertyName.Description"]);

        RuleFor(x => x.ContactEmail)
            .MaximumLength(255)
            .EmailAddress()
            .When(x => !string.IsNullOrEmpty(x.ContactEmail))
            .WithName(_ => localizer["PropertyName.ContactEmail"]);

        RuleFor(x => x.ContactPhone).MaximumLength(50).WithName(_ => localizer["PropertyName.ContactPhone"]);
    }
}
