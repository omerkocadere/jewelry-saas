using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the document's own rules: what it records when it is written, and the one thing that may
/// happen to it afterwards.
/// </summary>
public class SaleDocumentTests
{
    private static readonly SaleDocumentContext Counter = new(
        OccurredAt: new DateTimeOffset(2026, 8, 23, 10, 0, 0, TimeSpan.FromHours(3)),
        SellerId: 7,
        SellerFullName: "Ömer Koçadere"
    );

    private static SaleDocument Complete(
        SaleTotals totals,
        int? customerId = null,
        LedgerResidual? residual = null
    ) =>
        SaleDocument.Complete(
            documentNo: "FIS-2026-00001",
            storeId: 1,
            vaultId: 2,
            customerId: customerId,
            currency: DisplayCurrency.TRY,
            kind: SaleKind.Gold,
            totals: totals,
            items: [],
            tenders: [],
            // Defaults to the money residual, which is what a fiş carried before grams were an option.
            residual: residual
                ?? LedgerResidual.InMoney(SettlementUnit.TRY, totals.CurrentAccountAmount),
            seal: new SaleSeal(7_000m, PureGoldRateSource.Entered, PureSilverRate: null, CurrentAccountFineValue: 0m),
            context: Counter
        );

    [Fact]
    public void ACompletedDocument_KeepsItsOwnArithmetic()
    {
        var document = Complete(new SaleTotals(100_000m, 80_000m, 0m, 34.55m), customerId: 4);

        Assert.Equal(SaleDocumentStatus.Completed, document.Status);
        Assert.Equal(100_000m, document.ItemsTotal);
        Assert.Equal(80_000m, document.TendersTotal);

        // Stored, not recomputed on read: the totals are what the two parties agreed at the counter,
        // and a later change to a price list must not restate a closed fiş.
        Assert.Equal(20_000m, document.CurrentAccountAmount);
        Assert.Equal(34.55m, document.PureGoldIn);
    }

    [Fact]
    public void TheSeal_IsKeptAsTheCounterMadeIt()
    {
        var document = Complete(new SaleTotals(1_000m, 1_000m, 0m, 0m));

        // What sealed it and where the figure came from travel as one — a typed rate is never read as
        // the feed's.
        Assert.Equal(SaleKind.Gold, document.Kind);
        Assert.Equal(7_000m, document.PureGoldRate);
        Assert.Equal(PureGoldRateSource.Entered, document.PureGoldRateSource);
        Assert.Null(document.PureSilverRate);
    }

    [Fact]
    public void TheSeller_IsSnapshotted()
    {
        var document = Complete(new SaleTotals(1_000m, 1_000m, 0m, 0m));

        // Denormalised on purpose: the fiş has to keep reading correctly after the seller leaves and
        // their user row is soft-deleted.
        Assert.Equal("Ömer Koçadere", document.SellerFullName);
        Assert.Equal(7, document.SellerId);
    }

    [Fact]
    public void ADocumentCannotBeCompletedOnCreditWithNoCustomer()
    {
        // Veresiye with nobody's name on it is a debt the shop cannot collect. The handler returns a
        // field error long before this; the guard is here because it is the invariant, and a second
        // caller would otherwise get to skip it.
        var owing = new SaleTotals(100_000m, 80_000m, 0m, 0m);

        Assert.Throws<InvalidOperationException>(() => Complete(owing, customerId: null));
    }

    [Fact]
    public void APaidUpDocument_NeedsNoCustomer()
    {
        var document = Complete(new SaleTotals(1_000m, 1_000m, 0m, 0m), customerId: null);

        Assert.Null(document.CustomerId);
    }

    [Fact]
    public void CancellingRecordsWhoAndWhen()
    {
        var document = Complete(new SaleTotals(1_000m, 1_000m, 0m, 0m));
        var at = new DateTimeOffset(2026, 8, 24, 9, 0, 0, TimeSpan.FromHours(3));

        Assert.True(document.Cancel(at, userId: 9, userFullName: "Kısmet Hanım"));

        Assert.Equal(SaleDocumentStatus.Cancelled, document.Status);
        Assert.Equal(at, document.CancelledAt);
        Assert.Equal("Kısmet Hanım", document.CancelledByFullName);
    }

    [Fact]
    public void CancellingTwice_ChangesNothingTheSecondTime()
    {
        // Not an exception: two sellers hitting cancel is a race, not a programming error. The false
        // is what the handler turns into a 409 — and what stops a second set of reversing movements
        // from being written against a drawer.
        var document = Complete(new SaleTotals(1_000m, 1_000m, 0m, 0m));
        var first = new DateTimeOffset(2026, 8, 24, 9, 0, 0, TimeSpan.FromHours(3));

        Assert.True(document.Cancel(first, 9, "Kısmet Hanım"));
        Assert.False(document.Cancel(first.AddHours(1), 11, "Başkası"));

        Assert.Equal(first, document.CancelledAt);
        Assert.Equal("Kısmet Hanım", document.CancelledByFullName);
    }

    [Fact]
    public void ADocumentIsNeverSoftDeleted()
    {
        // A fiş is a ledger document: a mistake is cancelled, which writes the reversing movements,
        // never deleted, which would leave a drawer holding metal no document explains. Inheriting
        // FullAuditableEntity would hand every caller a Remove() that silently does the wrong thing.
        Assert.False(typeof(ISoftDeletable).IsAssignableFrom(typeof(SaleDocument)));
    }
}
