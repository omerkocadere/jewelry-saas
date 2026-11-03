namespace KuyumSmart.Application.OrderTracking.Dhl.ExportDhlParcels;

public sealed class ExportDhlParcelsQueryValidator : AbstractValidator<ExportDhlParcelsQuery>
{
    public ExportDhlParcelsQueryValidator(ILocalizer localizer)
    {
        // The list's question, bounded as the list bounds it.
        this.ApplyDhlParcelFilterRules(localizer);
    }
}
