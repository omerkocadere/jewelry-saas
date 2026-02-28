namespace KuyumSmart.Application.Users.UpdateProfile;

public class UpdateUserProfileCommandValidator : AbstractValidator<UpdateUserProfileCommand>
{
    public UpdateUserProfileCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.FirstName"]);

        RuleFor(x => x.LastName).NotEmpty().MaximumLength(50).WithName(localizer["PropertyName.LastName"]);

        RuleFor(x => x.PhoneNumber).MaximumLength(15).WithName(localizer["PropertyName.PhoneNumber"]);

        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(50)
            .WithName(localizer["PropertyName.Email"]);

        RuleFor(x => x.PreferredLanguage)
            .Must(lang => LanguageCodes.All.Contains(lang))
            .WithMessage(localizer.Format("Validation.Language.Invalid", string.Join(", ", LanguageCodes.All)))
            .When(x => x.PreferredLanguage is not null)
            .WithName(localizer["PropertyName.PreferredLanguage"]);
    }
}
