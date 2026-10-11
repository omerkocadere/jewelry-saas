namespace KuyumSmart.Application.Reports.GetInvoicePulse;

public sealed class GetInvoicePulseQueryValidator : AbstractValidator<GetInvoicePulseQuery>
{
    public GetInvoicePulseQueryValidator(ILocalizer localizer)
    {
        // Read on the sales report's calendar, which counts hundreds of days back from the day asked.
        RuleFor(x => x.AsOf).InsideTheCalendar(localizer).WithName(localizer["PropertyName.Date"]);
    }
}
