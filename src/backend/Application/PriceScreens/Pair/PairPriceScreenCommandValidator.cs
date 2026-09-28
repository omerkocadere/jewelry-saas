namespace KuyumSmart.Application.PriceScreens.Pair;

public class PairPriceScreenCommandValidator : AbstractValidator<PairPriceScreenCommand>
{
    public PairPriceScreenCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Code).NotEmpty().Matches(@"^\d{6}$").WithName(localizer["PropertyName.PairingCode"]);
        RuleFor(x => x.StoreId).GreaterThan(0).WithName(localizer["PropertyName.StoreId"]);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100).WithName(localizer["PropertyName.Name"]);
    }
}
