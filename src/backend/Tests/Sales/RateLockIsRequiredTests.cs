using FluentValidation.TestHelper;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Domain.Common;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Sales;

/// <summary>A fiş names the rate lock its basket was priced under, or it is not completed.</summary>
public class RateLockIsRequiredTests
{
    private static CompleteSaleDocumentCommandValidator Validator() =>
        new(new FakeLocalizer(), new StubExchangeRateService(null));

    private static CompleteSaleDocumentCommand Fis(Guid rateLockId) =>
        new(
            VaultId: 1,
            CounterpartyId: null,
            Currency: DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: null,
            Notes: null,
            Items: [],
            Tenders: [],
            RateLockId: rateLockId
        );

    /// <summary>A body that leaves the field out binds it as the empty id, which is what this refuses.</summary>
    [Fact]
    public async Task AFisThatNamesNoLock_IsRefusedOnThatField()
    {
        var result = await Validator().TestValidateAsync(Fis(Guid.Empty));

        result.ShouldHaveValidationErrorFor(x => x.RateLockId);
    }

    [Fact]
    public async Task AFisThatNamesALock_PassesThatRule()
    {
        var result = await Validator().TestValidateAsync(Fis(Guid.NewGuid()));

        result.ShouldNotHaveValidationErrorFor(x => x.RateLockId);
    }
}
