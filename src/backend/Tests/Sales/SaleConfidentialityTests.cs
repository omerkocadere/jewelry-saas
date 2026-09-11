using System.Reflection;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// What a seller may not read off a fiş, and the one gate that decides it.
/// </summary>
/// <remarks>
/// The sibling of <c>ProductConfidentialityTests</c>, for the same reason. The rule used to be a
/// <c>showsProfit ? x : y</c> written once per field — fourteen of them across the document record and
/// both line mappers — which is fourteen chances to add a fifteenth column and forget it. A forgotten
/// one does not fail; it ships, and the payload is one fetch away in any browser.
/// </remarks>
public class SaleConfidentialityTests
{
    /// <summary>A one-line fiş with one tender, every earnings figure populated.</summary>
    private static SaleDocumentDto Fis() =>
        new(
            Id: 1,
            DocumentNo: "F-2026-000418",
            Status: SaleDocumentStatus.Completed,
            OccurredAt: DateTimeOffset.UnixEpoch,
            StoreId: 1,
            VaultId: 1,
            VaultName: "Vitrin",
            CustomerId: null,
            CustomerName: null,
            CustomerPhoneNumber: null,
            Currency: DisplayCurrency.TRY,
            ItemsTotal: 12_467m,
            TendersTotal: 12_467m,
            CurrentAccountAmount: 0m,
            CurrentAccountUnit: SettlementUnit.TRY,
            CurrentAccountUnitAmount: 0m,
            CurrentAccountRate: null,
            PureGoldOut: 1.781m,
            PureGoldIn: 0m,
            PureGoldRate: 7_000m,
            PureGoldRateSource: PureGoldRateSource.Entered,
            CostPureGold: 1.370m,
            TargetPureGold: 1.781m,
            RealizedPureGold: 1.781m,
            ItemProfitPureGold: 0.411m,
            TenderProfitPureGold: 0.053m,
            TotalProfitPureGold: 0.464m,
            FinenessSurplusPureGold: 0.039m,
            UncostedLineCount: 2,
            SellerFullName: "Ayşe",
            Notes: null,
            CancelledAt: null,
            CancelledByFullName: null,
            Items:
            [
                new SaleItemDto(
                    Id: 1,
                    ProductId: 42,
                    ProductCode: "YZK-001",
                    ProductName: "Tektaş",
                    Asset: null,
                    Quantity: 1m,
                    UnitPrice: 12_467m,
                    LineTotal: 12_467m,
                    PureGoldGrams: 1.781m,
                    CostPureGoldGrams: 1.370m,
                    TargetPureGoldGrams: 1.781m,
                    RealizedPureGoldGrams: 1.781m,
                    ProfitPureGoldGrams: 0.411m,
                    Description: null
                ),
            ],
            Tenders:
            [
                new SaleTenderDto(
                    Id: 1,
                    TenderKind: TenderKind.ScrapGold,
                    Asset: new ValuableRefDto(ValuableKind.ScrapGold, null, Karat.Karat22, null, "scrapgold:22"),
                    Quantity: 2.60m,
                    UnitPrice: 3_990m,
                    LineAmount: 10_374m,
                    ChargedAmount: 10_374m,
                    NetAmount: 10_374m,
                    PureGoldGrams: 1.482m,
                    StandardAmount: 10_374m,
                    // 10.374 ÷ 7.000, the book rung of the ladder. Divided into the surviving
                    // StandardAmount it gives the sealed rate back, so it is redacted with its twin.
                    StandardPureGoldGrams: 1.482m,
                    PureGoldValue: 1.482m,
                    ProfitPureGoldGrams: 0.053m,
                    RateUsed: 7_000m,
                    Instalments: null,
                    CommissionRate: null,
                    CommissionBearer: null,
                    SettlementVaultId: null,
                    BankAccountName: null,
                    Description: null
                ),
            ]
        );

    /// <summary>The same fiş as the list draws it, every earnings figure populated.</summary>
    /// <remarks>
    /// A second read path over the same document, and the one the counter actually has open all day.
    /// It is not <see cref="SaleDocumentDto"/> and never passed through the gate, which is how it came
    /// to publish a rate and a rate <i>source</i> the fiş screen withholds.
    /// </remarks>
    private static SaleDocumentListItemDto ListRow() =>
        new(
            Id: 1,
            DocumentNo: "F-2026-000418",
            Status: SaleDocumentStatus.Completed,
            OccurredAt: DateTimeOffset.UnixEpoch,
            CustomerId: null,
            CustomerName: null,
            VaultName: "Vitrin",
            Currency: DisplayCurrency.TRY,
            ItemsTotal: 12_467m,
            TendersTotal: 12_467m,
            CurrentAccountAmount: 0m,
            PureGoldOut: 1.781m,
            PureGoldIn: 0m,
            SellerFullName: "Ayşe",
            LineCount: 2,
            TotalProfitPureGold: 0.464m,
            PureGoldRate: 7_000m,
            PureGoldRateSource: PureGoldRateSource.Entered
        );

    [Fact]
    public void ASellerReadsNothingThatSaysWhatTheFisEarned()
    {
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: false);

        Assert.Null(dto.PureGoldRate);
        // Travels with the rate, not separately: a source with no rate beside it would still tell a
        // seller whether the counter typed a number that day, which the rate itself was withheld to hide.
        Assert.Null(dto.PureGoldRateSource);
        Assert.Equal(0m, dto.CostPureGold);
        Assert.Equal(0m, dto.TargetPureGold);
        Assert.Equal(0m, dto.RealizedPureGold);
        Assert.Equal(0m, dto.ItemProfitPureGold);
        Assert.Equal(0m, dto.TenderProfitPureGold);
        Assert.Equal(0m, dto.TotalProfitPureGold);
        // The metal measured against what the shop paid for it: withheld from whoever the cost is.
        Assert.Equal(0m, dto.FinenessSurplusPureGold);
        Assert.Equal(0, dto.UncostedLineCount);
    }

    [Fact]
    public void TheListRowWithholdsWhatTheFisScreenWithholds()
    {
        // Two read paths over one document said opposite things about the same column. The rate
        // predates this branch and is partly reconstructible from the public figures beside it; the
        // source is reconstructible from nothing and says out loud whether somebody typed a number
        // that day — which is precisely the fact the rate was withheld to hide.
        var row = SaleConfidentiality.Redact(ListRow(), showsProfit: false);

        Assert.Null(row.TotalProfitPureGold);
        Assert.Null(row.PureGoldRate);
        Assert.Null(row.PureGoldRateSource);
    }

    [Fact]
    public void TheListRowKeepsWhatTheCustomerIsTold()
    {
        var row = SaleConfidentiality.Redact(ListRow(), showsProfit: false);

        Assert.Equal("F-2026-000418", row.DocumentNo);
        Assert.Equal(12_467m, row.ItemsTotal);
        Assert.Equal(1.781m, row.PureGoldOut);
    }

    [Fact]
    public void AnAdminKeepsEveryFigureOnTheListToo()
    {
        var row = SaleConfidentiality.Redact(ListRow(), showsProfit: true);

        Assert.Equal(0.464m, row.TotalProfitPureGold);
        Assert.Equal(7_000m, row.PureGoldRate);
        Assert.Equal(PureGoldRateSource.Entered, row.PureGoldRateSource);
    }

    [Fact]
    public void TheRedactionReachesTheLines_NotOnlyTheTotals()
    {
        // The totals are the obvious half. A per-line cost left standing rebuilds the document's own
        // by addition, which is the same failure the product side shipped once.
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: false);

        var item = Assert.Single(dto.Items);
        Assert.Null(item.CostPureGoldGrams);
        Assert.Null(item.TargetPureGoldGrams);
        Assert.Null(item.RealizedPureGoldGrams);
        Assert.Null(item.ProfitPureGoldGrams);

        var tender = Assert.Single(dto.Tenders);
        Assert.Null(tender.PureGoldValue);
        Assert.Null(tender.ProfitPureGoldGrams);
    }

    [Fact]
    public void TheStandardAmountSurvives_BecauseItIsWhatTheSellerNegotiatedAgainst()
    {
        // The shop's own value for the metal being taken in, shown at the counter. Not a margin — the
        // gain it implies is what goes.
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: false);

        var tender = Assert.Single(dto.Tenders);
        Assert.Equal(10_374m, tender.StandardAmount);
        Assert.Equal(1.482m, tender.PureGoldGrams);
        Assert.Null(tender.PureGoldValue);
    }

    [Fact]
    public void WhatTheCustomerIsToldSurvives()
    {
        // Redaction hides what the shop made, never what the sale was. A seller who lost the totals
        // could not hand over the fiş.
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: false);

        Assert.Equal("F-2026-000418", dto.DocumentNo);
        Assert.Equal(12_467m, dto.ItemsTotal);
        Assert.Equal(12_467m, dto.TendersTotal);
        Assert.Equal(1.781m, dto.PureGoldOut);
        Assert.Equal(12_467m, Assert.Single(dto.Items).LineTotal);
    }

    [Fact]
    public void AnAdminKeepsEveryFigure()
    {
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: true);

        Assert.Equal(7_000m, dto.PureGoldRate);
        Assert.Equal(PureGoldRateSource.Entered, dto.PureGoldRateSource);
        Assert.Equal(1.370m, dto.CostPureGold);
        Assert.Equal(0.464m, dto.TotalProfitPureGold);
        Assert.Equal(0.411m, Assert.Single(dto.Items).ProfitPureGoldGrams);
        Assert.Equal(0.053m, Assert.Single(dto.Tenders).ProfitPureGoldGrams);
    }

    /// <summary>
    /// Every earnings-bearing property on the three DTOs is either redacted or named here as
    /// deliberately left.
    /// </summary>
    /// <remarks>
    /// The one test that survives the next field. A column added to any of the three that says what
    /// the shop made fails this until someone decides which list it belongs on — which is the decision
    /// the fourteen inline ternaries had no way to force.
    /// </remarks>
    [Theory]
    [InlineData(typeof(SaleDocumentDto))]
    [InlineData(typeof(SaleItemDto))]
    [InlineData(typeof(SaleTenderDto))]
    [InlineData(typeof(SaleDocumentListItemDto))]
    public void EveryEarningsLookingProperty_IsAccountedFor(Type type)
    {
        // Left on purpose: what the sale was, not what it made. PureGoldOut/In are the metal that
        // physically crossed the counter — printed on the fiş. StandardAmount is the counter's own
        // negotiating figure. CurrentAccountRate converts a residual the customer is told about.
        HashSet<string> deliberatelyVisible =
        [
            nameof(SaleDocumentDto.PureGoldOut),
            nameof(SaleDocumentDto.PureGoldIn),
            nameof(SaleDocumentDto.CurrentAccountRate),
            nameof(SaleItemDto.PureGoldGrams),
            nameof(SaleTenderDto.StandardAmount),
            nameof(SaleTenderDto.RateUsed),
        ];

        var redacted = SaleConfidentiality.Redact(Fis(), showsProfit: false);

        object instance = type switch
        {
            _ when type == typeof(SaleItemDto) => redacted.Items.Single(),
            _ when type == typeof(SaleTenderDto) => redacted.Tenders.Single(),
            _ when type == typeof(SaleDocumentListItemDto) => SaleConfidentiality.Redact(ListRow(), showsProfit: false),
            _ => redacted,
        };

        var unaccounted = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p =>
                p.Name.Contains("Profit", StringComparison.Ordinal)
                || p.Name.Contains("Cost", StringComparison.Ordinal)
                || p.Name.Contains("Target", StringComparison.Ordinal)
                || p.Name.Contains("Realized", StringComparison.Ordinal)
                || p.Name.Contains("PureGold", StringComparison.Ordinal)
                || p.Name.Contains("Rate", StringComparison.Ordinal)
            )
            .Where(p => !deliberatelyVisible.Contains(p.Name))
            .Where(p => p.GetValue(instance) is not null and not 0m and not (short)0)
            .Select(p => p.Name)
            .ToList();

        Assert.Empty(unaccounted);
    }
}
