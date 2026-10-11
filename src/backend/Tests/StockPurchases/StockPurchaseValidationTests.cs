using FluentValidation.TestHelper;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.StockPurchases.RecordStockPurchase;
using KuyumSmart.Application.VaultTransfers.Create;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.StockPurchases;

/// <summary>
/// What the server refuses of a purchase before anything is written: a date ahead of now, and a line
/// that is not there at all.
/// </summary>
/// <remarks>
/// <para><b>A future date.</b> Dated tomorrow, a delivery sits on the supplier's statement and the
/// drawer's history after movements that really came later, and its cancellation — stamped now —
/// sorts before it. The dialog's calendar stops at today; this is the boundary behind it.</para>
///
/// <para><b>A null line.</b> JSON binding never refuses a null element, and a child validator is not
/// run on one, so <c>"lines": [null]</c> used to pass validation and answer 500 from the handler. The
/// till and the transfer commands bind their lines the same way and are held to the same rule.</para>
/// </remarks>
public class StockPurchaseValidationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 6, 9, 0, 0, TimeSpan.Zero);

    private static readonly StockPurchaseLineInput ALine = new(
        Karat.Karat14,
        10m,
        0.040m,
        SettlementUnit.PureGoldGram,
        PieceCount: null,
        Description: null
    );

    private static TestValidationResult<RecordStockPurchaseCommand> Validate(
        DateTimeOffset? occurredAt,
        params StockPurchaseLineInput[] lines
    ) =>
        new RecordStockPurchaseCommandValidator(new FakeLocalizer(), new FixedTimeProvider(Now)).TestValidate(
            new RecordStockPurchaseCommand(1, 1, lines, occurredAt, Notes: null)
        );

    [Fact]
    public void ADeliveryDatedTomorrow_IsRefusedOnTheDate()
    {
        Validate(Now.AddDays(1), ALine)
            .ShouldHaveValidationErrorFor(x => x.OccurredAt)
            .WithErrorMessage("StockPurchase.OccurredAt.InFuture");
    }

    /// <summary>Now, yesterday, no date (the server's now), and a phone a minute fast — all taken.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-24 * 60)]
    [InlineData(1)]
    public void ADeliveryDatedNowOrBefore_IsTaken(int minutesFromNow)
    {
        Validate(Now.AddMinutes(minutesFromNow), ALine).ShouldNotHaveValidationErrorFor(x => x.OccurredAt);
        Validate(null, ALine).ShouldNotHaveValidationErrorFor(x => x.OccurredAt);
    }

    [Fact]
    public void ANullLine_IsAFieldError_NotA500()
    {
        Validate(null, [null!]).ShouldHaveValidationErrorFor("Lines[0]");
    }

    [Fact]
    public async Task ANullLineOnAFis_IsAFieldError_NotA500()
    {
        var command = new CompleteSaleDocumentCommand(
            VaultId: 1,
            CounterpartyId: null,
            Currency: DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: null,
            Notes: null,
            Items: [null!],
            Tenders: [null!],
            RateLockId: Guid.NewGuid()
        );

        var result = await new CompleteSaleDocumentCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(command);

        result.ShouldHaveValidationErrorFor("Items[0]");
        result.ShouldHaveValidationErrorFor("Tenders[0]");
    }

    [Fact]
    public void ANullLineOnATransfer_IsAFieldError_NotA500()
    {
        new CreateVaultTransferCommandValidator(new FakeLocalizer())
            .TestValidate(new CreateVaultTransferCommand(1, 2, [null!], OccurredAt: null, Description: null))
            .ShouldHaveValidationErrorFor("Items[0]");
    }
}
