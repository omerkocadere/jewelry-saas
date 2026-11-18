using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Dhl.ExportDhlParcels;
using KuyumSmart.Application.OrderTracking.Dhl.GetDhlParcels;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>The Kargolar list and its Excel take the same question, bounded alike: a term no key could hold, a backward period.</summary>
public class DhlParcelFilterValidatorTests
{
    private static readonly string TooLong = new('a', DhlParcel.SearchKeyMaxLength + 1);

    [Fact]
    public void TheList_RefusesATermLongerThanAnyKey_AndABackwardPeriod()
    {
        var validator = new GetDhlParcelsQueryValidator(new FakeLocalizer());

        validator
            .TestValidate(new GetDhlParcelsQuery { SearchTerm = TooLong })
            .ShouldHaveValidationErrorFor(x => x.SearchTerm);
        validator
            .TestValidate(new GetDhlParcelsQuery { From = new DateOnly(2026, 11, 2), To = new DateOnly(2026, 11, 1) })
            .ShouldHaveValidationErrorFor(x => x.To);
        validator
            .TestValidate(
                new GetDhlParcelsQuery
                {
                    SearchTerm = "hande",
                    From = new DateOnly(2026, 11, 1),
                    To = new DateOnly(2026, 11, 1),
                }
            )
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void TheExcel_IsBoundedAsTheListIs()
    {
        var validator = new ExportDhlParcelsQueryValidator(new FakeLocalizer());

        validator
            .TestValidate(new ExportDhlParcelsQuery { SearchTerm = TooLong })
            .ShouldHaveValidationErrorFor(x => x.SearchTerm);
        validator
            .TestValidate(
                new ExportDhlParcelsQuery { From = new DateOnly(2026, 11, 2), To = new DateOnly(2026, 11, 1) }
            )
            .ShouldHaveValidationErrorFor(x => x.To);
    }
}
