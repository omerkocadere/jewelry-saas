namespace KuyumSmart.Application.Tenants.UpdateSellerLatitude;

/// <summary>
/// Bounds the one number staff negotiate inside.
/// </summary>
/// <remarks>
/// <b>Zero is allowed and is the default</b> — it means the shop's price is the price. The ceiling is
/// 100 because a latitude of 100% is a floor of nothing: a seller could hand the piece over for free
/// and the red line at the cost would be the only thing left, which is not a latitude any more.
/// </remarks>
public class UpdateSellerLatitudeCommandValidator : AbstractValidator<UpdateSellerLatitudeCommand>
{
    public UpdateSellerLatitudeCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Percent)
            .InclusiveBetween(0m, 100m)
            .WithName(localizer["PropertyName.SellerLatitude"]);
    }
}
