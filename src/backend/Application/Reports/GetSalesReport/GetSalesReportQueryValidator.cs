namespace KuyumSmart.Application.Reports.GetSalesReport;

public sealed class GetSalesReportQueryValidator : AbstractValidator<GetSalesReportQuery>
{
    public GetSalesReportQueryValidator(ILocalizer localizer)
    {
        // The report counts 400 days and 24 months back from the day it is read as of.
        RuleFor(x => x.AsOf).InsideTheCalendar(localizer).WithName(localizer["PropertyName.Date"]);
    }
}
