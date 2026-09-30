namespace KuyumSmart.Application.PriceScreens.CompletePairing;

public class CompletePriceScreenPairingCommandValidator : AbstractValidator<CompletePriceScreenPairingCommand>
{
    public CompletePriceScreenPairingCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Code).NotEmpty().Matches(@"^\d{6}$").WithName(localizer["PropertyName.PairingCode"]);

        // 32 random bytes in base64url are 43 characters; the ceiling only keeps an anonymous body small.
        RuleFor(x => x.Secret).NotEmpty().MaximumLength(64).WithName(localizer["PropertyName.PairingSecret"]);
    }
}
