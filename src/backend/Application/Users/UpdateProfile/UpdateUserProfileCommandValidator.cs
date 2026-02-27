namespace KuyumSmart.Application.Users.UpdateProfile;

public class UpdateUserProfileCommandValidator : AbstractValidator<UpdateUserProfileCommand>
{
    public UpdateUserProfileCommandValidator()
    {
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(50);

        RuleFor(x => x.LastName).NotEmpty().MaximumLength(50);

        RuleFor(x => x.PhoneNumber).MaximumLength(15);

        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(50);

        RuleFor(x => x.PreferredLanguage)
            .Must(lang => LanguageCodes.All.Contains(lang))
            .WithMessage($"Supported languages: {string.Join(", ", LanguageCodes.All)}")
            .When(x => x.PreferredLanguage is not null);
    }
}
