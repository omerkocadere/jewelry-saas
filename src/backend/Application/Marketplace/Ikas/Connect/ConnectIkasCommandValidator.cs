namespace KuyumSmart.Application.Marketplace.Ikas.Connect;

public sealed class ConnectIkasCommandValidator : AbstractValidator<ConnectIkasCommand>
{
    public ConnectIkasCommandValidator(ILocalizer localizer)
    {
        // NotEmpty refuses whitespace alone too: the handler trims both, and a blank one would reach ikas as a failed
        // call. OAuth writes a client id and secret in visible ASCII (RFC 6749, appendix A: *VSCHAR), so anything else
        // was mangled on its way from the ikas panel — and would only be a failed call there, too. It also keeps the
        // stored ciphertext inside its column: 500 ASCII characters are 500 bytes, where 500 of anything else could be
        // two thousand. Stop: an empty value has nothing to check the characters of.
        RuleFor(x => x.ClientId)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(200)
            .Must(BeVisibleAscii)
            .WithMessage(localizer["Validation.Marketplace.Credential.NotAscii"])
            .WithName(localizer["PropertyName.ClientId"]);

        RuleFor(x => x.ClientSecret)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(500)
            .Must(BeVisibleAscii)
            .WithMessage(localizer["Validation.Marketplace.Credential.NotAscii"])
            .WithName(localizer["PropertyName.ClientSecret"]);
    }

    /// <summary>The value as the handler uses it, trimmed: the line break a paste brings along is not part of it.</summary>
    private static bool BeVisibleAscii(string value) => value.Trim().All(c => c is >= '\x20' and <= '\x7E');
}
