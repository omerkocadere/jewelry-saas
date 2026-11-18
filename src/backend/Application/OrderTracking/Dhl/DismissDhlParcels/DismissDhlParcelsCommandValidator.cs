namespace KuyumSmart.Application.OrderTracking.Dhl.DismissDhlParcels;

public sealed class DismissDhlParcelsCommandValidator : AbstractValidator<DismissDhlParcelsCommand>
{
    public DismissDhlParcelsCommandValidator(ILocalizer localizer)
    {
        this.ApplyDhlParcelSelectionRules(localizer);
    }
}
