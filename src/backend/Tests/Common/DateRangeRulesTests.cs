using FluentValidation.TestHelper;
using KuyumSmart.Application.Invoicing.GetInvoices;
using KuyumSmart.Application.Reports.GetProfitReport;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Application.Reports.GetSoldItems;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A day-shaped filter's ends must lie inside the calendar the handlers count in, and a page must exist. Past the
/// calendar's edges a handler's own arithmetic throws — the next midnight after 9999-12-31, 400 days before 0001-01-02 —
/// and a page of nought reaches SQL as a negative OFFSET: each was a 500 for what is only a mistyped query, and is a 400.
/// </summary>
public class DateRangeRulesTests
{
    private static readonly FakeLocalizer Localizer = new();

    public static TheoryData<DateOnly?, DateOnly?> OutOfTheCalendar =>
        new()
        {
            { null, DateOnly.MaxValue },
            { DateOnly.MinValue, null },
            { new DateOnly(1999, 12, 31), null },
            { null, new DateOnly(2100, 1, 1) },
        };

    [Theory]
    [MemberData(nameof(OutOfTheCalendar))]
    public void TheReports_RefuseADayOutsideTheCalendar(DateOnly? from, DateOnly? to)
    {
        Assert.False(new GetSoldItemsQueryValidator(Localizer).Validate(new GetSoldItemsQuery { From = from, To = to }).IsValid);
        Assert.False(new GetProfitReportQueryValidator(Localizer).Validate(new GetProfitReportQuery(from, to)).IsValid);
        Assert.False(new GetInvoicesQueryValidator(Localizer).Validate(new GetInvoicesQuery { From = from, To = to }).IsValid);
    }

    [Fact]
    public void TheSalesReport_RefusesADayItCannotCountBackFrom()
    {
        var validator = new GetSalesReportQueryValidator(Localizer);

        validator
            .TestValidate(new GetSalesReportQuery(AsOf: new DateOnly(1, 1, 2)))
            .ShouldHaveValidationErrorFor(q => q.AsOf)
            .WithErrorMessage("Validation.DateRange.OutOfRange");
        validator.TestValidate(new GetSalesReportQuery(AsOf: new DateOnly(2026, 10, 11))).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ABackwardsPeriod_IsRefused_AndAnOpenOrFutureOneIsNot()
    {
        var validator = new GetSoldItemsQueryValidator(Localizer);

        validator
            .TestValidate(new GetSoldItemsQuery { From = new DateOnly(2026, 10, 2), To = new DateOnly(2026, 10, 1) })
            .ShouldHaveValidationErrorFor(q => q.To);
        validator.TestValidate(new GetSoldItemsQuery { From = new DateOnly(2026, 10, 1) }).ShouldNotHaveAnyValidationErrors();
        // "This month", asked on the 11th: an end that has not come yet is a fair question.
        validator
            .TestValidate(new GetSoldItemsQuery { From = new DateOnly(2026, 10, 1), To = new DateOnly(2026, 10, 31) })
            .ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    [InlineData(null, 0)]
    [InlineData(null, 51)]
    public void TheInvoiceList_RefusesAPageThatIsNotThere(int? pageNumber, int? pageSize) =>
        Assert.False(
            new GetInvoicesQueryValidator(Localizer)
                .Validate(new GetInvoicesQuery { PageNumber = pageNumber, PageSize = pageSize })
                .IsValid
        );

    [Fact]
    public void TheInvoiceList_RefusesAStatusOrASourceTheEnumDoesNotHold()
    {
        var validator = new GetInvoicesQueryValidator(Localizer);

        validator.TestValidate(new GetInvoicesQuery { Status = (InvoiceStatus)99 }).ShouldHaveValidationErrorFor(q => q.Status);
        validator.TestValidate(new GetInvoicesQuery { Source = (InvoiceSourceKind)99 }).ShouldHaveValidationErrorFor(q => q.Source);
        validator
            .TestValidate(new GetInvoicesQuery { Status = InvoiceStatus.Pending, Source = InvoiceSourceKind.ChannelOrder })
            .ShouldNotHaveAnyValidationErrors();
    }
}
