namespace KuyumSmart.Application.Users.UpdateLanguage;

public class UpdateUserLanguageCommandValidator : AbstractValidator<UpdateUserLanguageCommand>
{
    public UpdateUserLanguageCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Language)
            .NotEmpty()
            .Must(lang => LanguageCodes.All.Contains(lang))
            .WithMessage(localizer.Format("Validation.Language.Invalid", string.Join(", ", LanguageCodes.All)))
            .WithName(localizer["PropertyName.PreferredLanguage"]);
    }
}
