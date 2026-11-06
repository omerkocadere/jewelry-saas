namespace KuyumSmart.Application.OrderTracking.Dhl.RestoreDhlParcels;

public sealed class RestoreDhlParcelsCommandValidator : AbstractValidator<RestoreDhlParcelsCommand>
{
    public RestoreDhlParcelsCommandValidator(ILocalizer localizer)
    {
        this.ApplyDhlParcelSelectionRules(localizer);
    }
}
