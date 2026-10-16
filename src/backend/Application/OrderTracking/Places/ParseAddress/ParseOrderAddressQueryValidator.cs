namespace KuyumSmart.Application.OrderTracking.Places.ParseAddress;

public sealed class ParseOrderAddressQueryValidator : AbstractValidator<ParseOrderAddressQuery>
{
    /// <summary>A long chat message; a pasted conversation is not an address.</summary>
    public const int MaxLength = 2000;

    public ParseOrderAddressQueryValidator(ILocalizer localizer) =>
        RuleFor(x => x.Text).NotEmpty().MaximumLength(MaxLength).WithName(localizer["PropertyName.Message"]);
}
