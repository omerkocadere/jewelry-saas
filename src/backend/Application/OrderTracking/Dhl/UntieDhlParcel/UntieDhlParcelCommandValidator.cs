namespace KuyumSmart.Application.OrderTracking.Dhl.UntieDhlParcel;

public sealed class UntieDhlParcelCommandValidator : AbstractValidator<UntieDhlParcelCommand>
{
    public UntieDhlParcelCommandValidator(ILocalizer localizer) =>
        RuleFor(x => x.ParcelId).GreaterThan(0).WithName(localizer["PropertyName.DhlParcel"]);
}
