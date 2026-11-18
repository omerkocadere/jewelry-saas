namespace KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;

public sealed class GetDhlParcelsQueryValidator : AbstractValidator<GetDhlParcelsQuery>
{
    public GetDhlParcelsQueryValidator(ILocalizer localizer)
    {
        this.ApplyDhlParcelFilterRules(localizer);
    }
}
