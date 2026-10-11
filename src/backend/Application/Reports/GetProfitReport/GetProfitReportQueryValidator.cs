namespace KuyumSmart.Application.Reports.GetProfitReport;

public sealed class GetProfitReportQueryValidator : AbstractValidator<GetProfitReportQuery>
{
    public GetProfitReportQueryValidator(ILocalizer localizer)
    {
        this.ApplyDateRangeRules(x => x.From, x => x.To, localizer);
    }
}
