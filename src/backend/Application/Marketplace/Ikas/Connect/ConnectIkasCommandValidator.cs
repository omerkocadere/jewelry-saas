namespace KuyumSmart.Application.Marketplace.Ikas.Connect;

public sealed class ConnectIkasCommandValidator : AbstractValidator<ConnectIkasCommand>
{
    public ConnectIkasCommandValidator(ILocalizer localizer)
    {
        // NotEmpty refuses whitespace alone too: the handler trims the id, and a blank one would reach ikas as a
        // failed call.
        RuleFor(x => x.ClientId)
            .NotEmpty()
            .MaximumLength(200)
            .WithName(localizer["PropertyName.ClientId"]);

        RuleFor(x => x.ClientSecret)
            .NotEmpty()
            .MaximumLength(500)
            .WithName(localizer["PropertyName.ClientSecret"]);
    }
}
