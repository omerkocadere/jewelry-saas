using System.Collections;
using System.Reflection;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Confidentiality;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Confidentiality;

/// <summary>
/// What a seller may not read about what the shop earned, and the one gate that decides it.
/// </summary>
/// <remarks>
/// <para>A fiş's profit is the has of its incoming legs less the has of its outgoing ones, so the
/// redaction is only real if it reaches every leg: a seller holding each <c>FineValue</c> holds the
/// profit one subtraction away. The same goes for a fixed-cost line — its cost beside its visible line
/// total <i>is</i> its profit — and for every sum of those has values another screen prints: the day
/// summary's goods and the has a customer bought.</para>
///
/// <para>Every read path hands its finished DTO to <see cref="EarningsConfidentiality"/>; the handlers
/// that do are pinned against a real server in <c>SalesSummaryQueryTests</c>,
/// <c>Customer360QueryTests</c> and <c>VaultTransactionPagingTests</c>.</para>
/// </remarks>
public class EarningsConfidentialityTests
{
    private static LegDto Leg(string id, LegKind kind, LegDirection direction) =>
        new(
            Id: id,
            Kind: kind,
            Direction: direction,
            Asset: null,
            ProductId: null,
            ProductCode: null,
            ProductName: null,
            TenderKind: null,
            MovementType: null,
            Quantity: 1m,
            UnitPrice: 12_000m,
            Amount: 12_000m,
            AmountUnit: SettlementUnit.TRY,
            FineValue: 1.714m,
            CostAmount: null,
            CostCurrency: null,
            Profit: null,
            StandardAmount: null,
            RateUsed: null,
            Card: null,
            VaultId: null,
            VaultName: null,
            IsReversal: false,
            ActorFullName: "Ayşe",
            Description: null
        );

    /// <summary>A fiş carrying one leg of every kind, every earnings figure populated.</summary>
    private static SaleDocumentDto Fis() =>
        new(
            Id: 418,
            DocumentNo: "F-2026-000418",
            Status: SaleDocumentStatus.Completed,
            OccurredAt: DateTimeOffset.UnixEpoch,
            StoreId: 1,
            VaultId: 2,
            VaultName: "Vitrin",
            CustomerId: 5,
            CustomerName: "Mehmet",
            CustomerPhoneNumber: null,
            Currency: DisplayCurrency.TRY,
            Kind: SaleKind.Gold,
            ItemsTotal: 12_000m,
            TendersTotal: 7_000m,
            CurrentAccountAmount: 5_000m,
            CurrentAccountUnit: SettlementUnit.TRY,
            CurrentAccountUnitAmount: 5_000m,
            CurrentAccountRate: null,
            PureGoldRate: 7_000m,
            PureGoldRateSource: PureGoldRateSource.Entered,
            PureSilverRate: 60m,
            Profits: [new ProfitAmountDto(SettlementUnit.PureGoldGram, 0.054m)],
            IsProfitUncomputed: false,
            SellerFullName: "Ayşe",
            Notes: null,
            CancelledAt: null,
            CancelledByFullName: null,
            Legs:
            [
                Leg("item:1", LegKind.Product, LegDirection.Out) with
                {
                    ProductId = 42,
                    ProductCode = "YZK-001",
                },
                Leg("item:2", LegKind.Product, LegDirection.Out) with
                {
                    FineValue = null,
                    CostAmount = 100m,
                    CostCurrency = DisplayCurrency.EUR,
                    Profit = 100m,
                },
                Leg("tender:1", LegKind.Tender, LegDirection.In) with
                {
                    Asset = new ValuableRefDto(ValuableKind.ScrapGold, null, Karat.Karat14, null, "scrapgold:14"),
                    TenderKind = TenderKind.ScrapGold,
                    Quantity = 2.60m,
                    FineValue = 1.482m,
                    StandardAmount = 10_374m,
                    RateUsed = 7_000m,
                },
                Leg("tender:2", LegKind.Tender, LegDirection.In) with
                {
                    TenderKind = TenderKind.CreditCard,
                    FineValue = 0.279m,
                    Card = new LegCardDto(1, 2.5m, CommissionBearer.Store, 2_000m, 1_950m),
                },
                Leg("residual:418", LegKind.Receivable, LegDirection.In) with { FineValue = 0.714m },
            ]
        );

    /// <summary>The same fiş as the list draws it.</summary>
    private static SaleDocumentListItemDto ListRow() =>
        new(
            Id: 418,
            DocumentNo: "F-2026-000418",
            Status: SaleDocumentStatus.Completed,
            OccurredAt: DateTimeOffset.UnixEpoch,
            CustomerId: 5,
            CustomerName: "Mehmet",
            VaultName: "Vitrin",
            Currency: DisplayCurrency.TRY,
            ItemsTotal: 12_000m,
            TendersTotal: 7_000m,
            CurrentAccountAmount: 5_000m,
            PureGoldOut: 1.170m,
            PureGoldIn: 1.521m,
            SellerFullName: "Ayşe",
            LineCount: 4,
            Kind: SaleKind.Gold,
            Profits: [new ProfitAmountDto(SettlementUnit.PureGoldGram, 0.054m)],
            IsProfitUncomputed: false,
            PureGoldRate: 7_000m,
            PureGoldRateSource: PureGoldRateSource.Entered
        );

    /// <summary>
    /// A day of a gold ring and a watch sold, a hurda bought — every has on it known.
    /// </summary>
    private static SalesSummaryDto Day() =>
        new(
            From: new DateOnly(2026, 9, 14),
            To: new DateOnly(2026, 9, 14),
            Currency: DisplayCurrency.TRY,
            DocumentCount: 3,
            OtherCurrencyDocumentCount: 0,
            Money: new MoneyFlowDto(
                new MoneyReceivedDto(
                    21_000m,
                    0m,
                    [new TenderTotalDto(TenderKind.Cash, 2, 21_000m, 21_000m, 21_000m, [])]
                ),
                new MoneyPaidDto(10_000m, 1),
                11_000m,
                0m
            ),
            Goods: new GoodsFlowDto(
                Sold: new GoodsSideDto(
                    21_000m,
                    [new FineTotalDto(SettlementUnit.PureGoldGram, 1.714m)],
                    [
                        new GoodsRowDto(GoodsKind.Product, SettlementUnit.PureGoldGram, 1, 12_000m, 1.714m),
                        new GoodsRowDto(GoodsKind.Product, FineUnit: null, 1, 9_000m, Fine: null),
                    ]
                ),
                Bought: new GoodsSideDto(
                    10_000m,
                    [new FineTotalDto(SettlementUnit.PureGoldGram, 1.482m)],
                    [new GoodsRowDto(GoodsKind.ScrapGold, SettlementUnit.PureGoldGram, 1, 10_000m, 1.482m)]
                ),
                Net: [new FineTotalDto(SettlementUnit.PureGoldGram, -0.232m)]
            )
        );

    /// <summary>A customer who bought gold and silver, owes a little, and has a birthday coming.</summary>
    private static Customer360Dto Card() =>
        new(
            CustomerId: 5,
            FullName: "Mehmet",
            Currency: DisplayCurrency.TRY,
            TotalPurchases: 15_000m,
            HasBought:
            [
                new FineTotalDto(SettlementUnit.PureGoldGram, 1.714m),
                new FineTotalDto(SettlementUnit.PureSilverGram, 45.000m),
            ],
            DocumentCount: 2,
            LastPurchaseAt: DateTimeOffset.UnixEpoch,
            Balances: [new CurrentAccountBalanceDto(SettlementUnit.TRY, 5_000m)],
            UpcomingDates: [new CustomerSpecialDateDto(1, SpecialDateKind.Birthday, new DateOnly(1990, 9, 20), null, 3)]
        );

    /// <summary>The fiş above as a drawer's history shows it — one block, whole.</summary>
    private static VaultTransactionDto FisBlock() =>
        new(
            Id: 7,
            SourceKind: VaultSourceKind.SaleDocument,
            SourceId: 418,
            Number: "F-2026-000418",
            OccurredAt: DateTimeOffset.UnixEpoch,
            IsCancelled: false,
            Kind: SaleKind.Gold,
            Profits: [new ProfitAmountDto(SettlementUnit.PureGoldGram, 0.054m)],
            IsProfitUncomputed: false,
            Link: new VaultTransactionLinkDto(VaultTransactionLinkTarget.SaleDocument, 418, "F-2026-000418"),
            Legs: Fis().Legs
        );

    /// <summary>A transfer out of the drawer: a quantity, and no earning anywhere on it.</summary>
    private static VaultTransactionDto TransferBlock() =>
        new(
            Id: 8,
            SourceKind: VaultSourceKind.VaultTransfer,
            SourceId: 12,
            Number: "T12",
            OccurredAt: DateTimeOffset.UnixEpoch,
            IsCancelled: false,
            Kind: null,
            Profits: null,
            IsProfitUncomputed: null,
            Link: new VaultTransactionLinkDto(VaultTransactionLinkTarget.VaultTransfer, 12, "Depo"),
            Legs:
            [
                Leg("movement:7", LegKind.VaultMovement, LegDirection.Out) with
                {
                    FineValue = null,
                    MovementType = VaultMovementType.TransferOut,
                    VaultId = 2,
                    VaultName = "Vitrin",
                },
            ]
        );

    [Theory]
    [InlineData(AppRoles.StoreStaff, false)]
    [InlineData(AppRoles.StockOfficer, false)]
    [InlineData(AppRoles.TenantAdmin, true)]
    [InlineData(AppRoles.SuperAdmin, true)]
    public void OnlyAnAdminMaySeeEarnings(string role, bool expected)
    {
        // A stock officer prices the stock and sees what a piece cost; what the shop earned on it is
        // the owner's alone.
        ICurrentUser user = new FakeCurrentUser { Role = role };

        Assert.Equal(expected, user.CanSeeEarnings);
    }

    [Fact]
    public void ASellerReadsNoProfitOffTheDocument()
    {
        var dto = EarningsConfidentiality.Redact(Fis(), showsEarnings: false);

        Assert.Empty(dto.Profits);
        // Withheld is its own answer: neither "computed" nor "uncomputed".
        Assert.Null(dto.IsProfitUncomputed);
    }

    [Fact]
    public void TheRedactionReachesEveryLeg()
    {
        // The totals are the obvious half. Every leg's has value left standing rebuilds the profit by
        // subtraction, and a fixed-cost cost rebuilds it against the line total.
        var dto = EarningsConfidentiality.Redact(Fis(), showsEarnings: false);

        Assert.Equal(5, dto.Legs.Count);
        Assert.All(
            dto.Legs,
            leg =>
            {
                Assert.Null(leg.FineValue);
                Assert.Null(leg.CostAmount);
                Assert.Null(leg.CostCurrency);
                Assert.Null(leg.Profit);
            }
        );
    }

    [Fact]
    public void WhatTheCustomerIsToldSurvives()
    {
        // Redaction hides what the shop made, never what the sale was. A seller who lost these could
        // not hand over the fiş.
        var dto = EarningsConfidentiality.Redact(Fis(), showsEarnings: false);

        Assert.Equal("F-2026-000418", dto.DocumentNo);
        Assert.Equal(SaleKind.Gold, dto.Kind);
        Assert.Equal(12_000m, dto.ItemsTotal);
        Assert.Equal(5_000m, dto.CurrentAccountAmount);

        // The rates the fiş was sealed at: what the counter quoted out loud, and the only record of
        // what the metal cost at that minute. Withholding them would hide nothing anyway — the hurda
        // leg below prints the same gram rate as RateUsed.
        Assert.Equal(7_000m, dto.PureGoldRate);
        Assert.Equal(PureGoldRateSource.Entered, dto.PureGoldRateSource);
        Assert.Equal(60m, dto.PureSilverRate);

        var scrap = dto.Legs.Single(l => l.Id == "tender:1");
        Assert.Equal(2.60m, scrap.Quantity);

        // The counter's own negotiating figure, priced at the shop's alış milyem rather than the has
        // one profit is measured by.
        Assert.Equal(10_374m, scrap.StandardAmount);
        Assert.Equal(7_000m, scrap.RateUsed);

        // The card's statement figures are what the seller reconciles the terminal against.
        Assert.Equal(1_950m, dto.Legs.Single(l => l.Id == "tender:2").Card!.Net);
    }

    [Fact]
    public void TheListRowWithholdsWhatTheDocumentWithholds()
    {
        var row = EarningsConfidentiality.Redact(ListRow(), showsEarnings: false);

        Assert.Empty(row.Profits);
        Assert.Null(row.IsProfitUncomputed);

        Assert.Equal("F-2026-000418", row.DocumentNo);
        Assert.Equal(12_000m, row.ItemsTotal);
        Assert.Equal(1.170m, row.PureGoldOut);
        Assert.Equal(SaleKind.Gold, row.Kind);

        // The card's rate line, which dates every figure on the row.
        Assert.Equal(7_000m, row.PureGoldRate);
        Assert.Equal(PureGoldRateSource.Entered, row.PureGoldRateSource);
    }

    [Fact]
    public void TheDaySummary_KeepsItsCountsAndMoney_AndLosesEveryHas()
    {
        var day = Day();
        var dto = EarningsConfidentiality.Redact(day, showsEarnings: false);

        // Per row, per side and the net — each is a sum of the same FineValues.
        Assert.Empty(dto.Goods.Sold.Fine);
        Assert.Empty(dto.Goods.Bought.Fine);
        Assert.Empty(dto.Goods.Net);
        Assert.All(dto.Goods.Sold.Rows.Concat(dto.Goods.Bought.Rows), row => Assert.Null(row.Fine));

        // What the counter rang up stays: the rows, their register, their count and their money.
        Assert.Equal(
            day.Goods.Sold.Rows.Select(r => (r.Kind, r.FineUnit, r.LineCount, r.Amount)),
            dto.Goods.Sold.Rows.Select(r => (r.Kind, r.FineUnit, r.LineCount, r.Amount))
        );
        Assert.Equal(21_000m, dto.Goods.Sold.Amount);
        Assert.Equal(10_000m, dto.Goods.Bought.Amount);
        Assert.Same(day.Money, dto.Money);
        Assert.Equal(3, dto.DocumentCount);
    }

    [Fact]
    public void TheCustomerCard_KeepsWhatTheyPaid_AndLosesTheHasTheyBought()
    {
        var dto = EarningsConfidentiality.Redact(Card(), showsEarnings: false);

        Assert.Empty(dto.HasBought);

        Assert.Equal(15_000m, dto.TotalPurchases);
        Assert.Equal(2, dto.DocumentCount);
        Assert.Equal(5_000m, Assert.Single(dto.Balances).Balance);
        Assert.Single(dto.UpcomingDates);
    }

    [Fact]
    public void ADrawersFisBlock_WithholdsWhatTheFisWithholds()
    {
        // The third read path onto the same document: the history shows the fiş whole, so it loses the
        // profit and every leg's has, and keeps what crossed and where.
        var block = EarningsConfidentiality.Redact(FisBlock(), showsEarnings: false);

        Assert.NotNull(block.Profits);
        Assert.Empty(block.Profits);
        Assert.Null(block.IsProfitUncomputed);
        Assert.Equal(5, block.Legs.Count);
        Assert.All(block.Legs, leg => Assert.Null(leg.FineValue));

        Assert.Equal("F-2026-000418", block.Number);
        Assert.Equal(SaleKind.Gold, block.Kind);
        Assert.Equal(2.60m, block.Legs.Single(l => l.Id == "tender:1").Quantity);
    }

    [Fact]
    public void ADrawersTransfer_KeepsItsShape_ForEveryReader()
    {
        // Nothing on it is an earning, so a seller reads the same row an owner does — a transfer does
        // not turn "no profit" into "profit withheld".
        var transfer = TransferBlock();
        var block = EarningsConfidentiality.Redact(transfer, showsEarnings: false);

        Assert.Null(block.Profits);
        Assert.Null(block.IsProfitUncomputed);
        Assert.Equal(transfer.Legs, block.Legs);
        Assert.Equal(transfer.Link, block.Link);
    }

    [Fact]
    public void AnAdminKeepsEveryFigure()
    {
        // Nothing is rebuilt on the way through: an admin's read is the very object that went in.
        var fis = Fis();
        var row = ListRow();
        var day = Day();
        var card = Card();
        var block = FisBlock();

        Assert.Same(fis, EarningsConfidentiality.Redact(fis, showsEarnings: true));
        Assert.Same(row, EarningsConfidentiality.Redact(row, showsEarnings: true));
        Assert.Same(day, EarningsConfidentiality.Redact(day, showsEarnings: true));
        Assert.Same(card, EarningsConfidentiality.Redact(card, showsEarnings: true));
        Assert.Same(block, EarningsConfidentiality.Redact(block, showsEarnings: true));

        Assert.Equal(0.054m, Assert.Single(fis.Profits).Amount);
        Assert.Equal(-0.232m, Assert.Single(day.Goods.Net).Amount);
        Assert.Equal(2, card.HasBought.Count);
    }

    /// <summary>
    /// What a seller reads off each shape, by name. Everything else on it is withheld.
    /// </summary>
    /// <remarks>
    /// <para><b>An allow-list, not a list of suspicious names.</b> A new member added to any of these
    /// records is populated by the fixture below and is then either on this list — somebody decided a
    /// seller may read it — or withheld; a member that is neither fails the theory until somebody
    /// decides. Matching names like "Profit" or "Rate" let a figure through simply by being called
    /// something else.</para>
    ///
    /// <para><b>Every shape the gate touches has a row</b>, the nested ones included — a goods row
    /// inside a side inside a day — and <see cref="EveryRedactedShape_HasARowHere"/> fails when an
    /// overload is added without one.</para>
    ///
    /// <para>What stays readable is what the sale was — the document, the money, the metal that
    /// crossed, the counter's own negotiating figures, a drawer row's value at the rate it moved. What
    /// goes is what the shop made, what it paid, and the has its goods were valued at; see
    /// <see cref="EarningsConfidentiality"/> for what that does and does not protect.</para>
    /// </remarks>
    public static TheoryData<Type, string[]> VisibleToSellers() =>
        new()
        {
            {
                typeof(SaleDocumentDto),
                [
                    nameof(SaleDocumentDto.Id),
                    nameof(SaleDocumentDto.DocumentNo),
                    nameof(SaleDocumentDto.Status),
                    nameof(SaleDocumentDto.OccurredAt),
                    nameof(SaleDocumentDto.StoreId),
                    nameof(SaleDocumentDto.VaultId),
                    nameof(SaleDocumentDto.VaultName),
                    nameof(SaleDocumentDto.CustomerId),
                    nameof(SaleDocumentDto.CustomerName),
                    nameof(SaleDocumentDto.CustomerPhoneNumber),
                    nameof(SaleDocumentDto.Currency),
                    nameof(SaleDocumentDto.Kind),
                    nameof(SaleDocumentDto.ItemsTotal),
                    nameof(SaleDocumentDto.TendersTotal),
                    nameof(SaleDocumentDto.CurrentAccountAmount),
                    nameof(SaleDocumentDto.CurrentAccountUnit),
                    nameof(SaleDocumentDto.CurrentAccountUnitAmount),
                    nameof(SaleDocumentDto.CurrentAccountRate),
                    // The rates the fiş was sealed at — public on the shop's rate bar, and printed
                    // again by every metal leg's RateUsed, which is on this list too.
                    nameof(SaleDocumentDto.PureGoldRate),
                    nameof(SaleDocumentDto.PureGoldRateSource),
                    nameof(SaleDocumentDto.PureSilverRate),
                    nameof(SaleDocumentDto.SellerFullName),
                    nameof(SaleDocumentDto.Notes),
                    nameof(SaleDocumentDto.CancelledAt),
                    nameof(SaleDocumentDto.CancelledByFullName),
                    // The legs travel; what each may carry is the LegDto row's question.
                    nameof(SaleDocumentDto.Legs),
                ]
            },
            {
                typeof(SaleDocumentListItemDto),
                [
                    nameof(SaleDocumentListItemDto.Id),
                    nameof(SaleDocumentListItemDto.DocumentNo),
                    nameof(SaleDocumentListItemDto.Status),
                    nameof(SaleDocumentListItemDto.OccurredAt),
                    nameof(SaleDocumentListItemDto.CustomerId),
                    nameof(SaleDocumentListItemDto.CustomerName),
                    nameof(SaleDocumentListItemDto.VaultName),
                    nameof(SaleDocumentListItemDto.Currency),
                    nameof(SaleDocumentListItemDto.ItemsTotal),
                    nameof(SaleDocumentListItemDto.TendersTotal),
                    nameof(SaleDocumentListItemDto.CurrentAccountAmount),
                    nameof(SaleDocumentListItemDto.PureGoldOut),
                    nameof(SaleDocumentListItemDto.PureGoldIn),
                    nameof(SaleDocumentListItemDto.SellerFullName),
                    nameof(SaleDocumentListItemDto.LineCount),
                    nameof(SaleDocumentListItemDto.Kind),
                    nameof(SaleDocumentListItemDto.PureGoldRate),
                    nameof(SaleDocumentListItemDto.PureGoldRateSource),
                ]
            },
            {
                typeof(LegDto),
                [
                    nameof(LegDto.Id),
                    nameof(LegDto.Kind),
                    nameof(LegDto.Direction),
                    nameof(LegDto.Asset),
                    nameof(LegDto.ProductId),
                    nameof(LegDto.ProductCode),
                    nameof(LegDto.ProductName),
                    nameof(LegDto.TenderKind),
                    nameof(LegDto.MovementType),
                    nameof(LegDto.Quantity),
                    nameof(LegDto.UnitPrice),
                    nameof(LegDto.Amount),
                    nameof(LegDto.AmountUnit),
                    nameof(LegDto.StandardAmount),
                    nameof(LegDto.RateUsed),
                    nameof(LegDto.Card),
                    nameof(LegDto.VaultId),
                    nameof(LegDto.VaultName),
                    nameof(LegDto.IsReversal),
                    nameof(LegDto.ActorFullName),
                    nameof(LegDto.Description),
                ]
            },
            {
                typeof(SalesSummaryDto),
                [
                    nameof(SalesSummaryDto.From),
                    nameof(SalesSummaryDto.To),
                    nameof(SalesSummaryDto.Currency),
                    nameof(SalesSummaryDto.DocumentCount),
                    nameof(SalesSummaryDto.OtherCurrencyDocumentCount),
                    // Money is money: taken, paid, per instrument and per account — all rung up.
                    nameof(SalesSummaryDto.Money),
                    // The goods travel; what they carry is the GoodsFlowDto row's question.
                    nameof(SalesSummaryDto.Goods),
                ]
            },
            {
                typeof(GoodsFlowDto),
                [nameof(GoodsFlowDto.Sold), nameof(GoodsFlowDto.Bought)]
            },
            {
                typeof(GoodsSideDto),
                [nameof(GoodsSideDto.Amount), nameof(GoodsSideDto.Rows)]
            },
            {
                typeof(GoodsRowDto),
                [
                    nameof(GoodsRowDto.Kind),
                    // The register is the fiş's kind, which the seller chose — it is what tells a gold
                    // ring from a silver bracelet on the card.
                    nameof(GoodsRowDto.FineUnit),
                    nameof(GoodsRowDto.LineCount),
                    nameof(GoodsRowDto.Amount),
                ]
            },
            {
                typeof(Customer360Dto),
                [
                    nameof(Customer360Dto.CustomerId),
                    nameof(Customer360Dto.FullName),
                    nameof(Customer360Dto.Currency),
                    nameof(Customer360Dto.TotalPurchases),
                    nameof(Customer360Dto.DocumentCount),
                    nameof(Customer360Dto.LastPurchaseAt),
                    nameof(Customer360Dto.Balances),
                    nameof(Customer360Dto.UpcomingDates),
                ]
            },
            {
                typeof(VaultTransactionDto),
                [
                    nameof(VaultTransactionDto.Id),
                    nameof(VaultTransactionDto.SourceKind),
                    nameof(VaultTransactionDto.SourceId),
                    nameof(VaultTransactionDto.Number),
                    nameof(VaultTransactionDto.OccurredAt),
                    nameof(VaultTransactionDto.IsCancelled),
                    // The register the seller rang the fiş up in.
                    nameof(VaultTransactionDto.Kind),
                    // A fiş number, a drawer's name, a customer's name — all on the counter's own screens.
                    nameof(VaultTransactionDto.Link),
                    // The legs travel; what each may carry is the LegDto row's question.
                    nameof(VaultTransactionDto.Legs),
                ]
            },
        };

    /// <summary>The shapes the allow-list names, for the checks that need the set rather than a row.</summary>
    private static readonly HashSet<Type> Governed = [.. VisibleToSellers().Select(row => (Type)row[0])];

    [Theory]
    [MemberData(nameof(VisibleToSellers))]
    public void ASeller_ReadsExactlyTheAllowedFields_AndNothingElse(Type type, string[] visible)
    {
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        // The list names real members — a rename cannot leave a stale entry quietly allowing nothing.
        Assert.Empty(visible.Except(properties.Select(p => p.Name)));

        var original = Populated(type);

        // The fixture's own promise: every member carries something, so a withheld one is visibly gone.
        Assert.All(properties, p => Assert.True(Says(p.GetValue(original)), $"{type.Name}.{p.Name} was left empty"));

        var redacted = RedactedForASeller(original);

        foreach (var property in properties)
        {
            var before = property.GetValue(original);
            var after = property.GetValue(redacted);

            if (!visible.Contains(property.Name))
            {
                Assert.False(Says(after), $"{type.Name}.{property.Name} reaches a seller");
            }
            else if (Governed.Contains(ShapeOf(property.PropertyType)))
            {
                // A shape with its own row travels, and what it may carry is that row's question —
                // here it only has to arrive, and a list of them whole.
                Assert.True(Says(after), $"{type.Name}.{property.Name} was dropped");
                if (before is IEnumerable sequence)
                    Assert.Equal(sequence.Cast<object>().Count(), ((IEnumerable)after!).Cast<object>().Count());
            }
            else if (before is IEnumerable sequence and not string)
            {
                // Everything else a seller reads arrives untouched; records compare by value.
                Assert.Equal(sequence.Cast<object>(), ((IEnumerable)after!).Cast<object>());
            }
            else
            {
                Assert.Equal(before, after);
            }
        }
    }

    [Theory]
    [MemberData(nameof(VisibleToSellers))]
    public void NoHasTotalAndNoProfitRow_IsReadableBySellers_WhateverCarriesIt(Type type, string[] visible)
    {
        // The two shapes that are nothing but an earnings figure. Wherever one is carried, the member
        // carrying it is withheld whole — so adding one to a record and to its allow-list at once
        // fails here rather than shipping.
        Type[] earningsOnly = [typeof(FineTotalDto), typeof(ProfitAmountDto)];

        var exposed = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => visible.Contains(p.Name) && earningsOnly.Contains(ShapeOf(p.PropertyType)))
            .Select(p => p.Name);

        Assert.Empty(exposed);
    }

    [Fact]
    public void EveryRedactedShape_HasARowHere()
    {
        // An overload added for a new read path is a new shape a seller reads; without a row above,
        // nothing would say which of its members may reach them.
        var redacted = typeof(EarningsConfidentiality)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == nameof(EarningsConfidentiality.Redact))
            .Select(m => m.GetParameters()[0].ParameterType);

        Assert.Empty(redacted.Except(Governed));
    }

    /// <summary>The redaction a seller's read goes through, for whichever shape is asked.</summary>
    /// <remarks>
    /// A nested shape is only ever read inside its parent, so it is redacted the way it travels: a leg
    /// inside a fiş, a goods row inside a side inside a day.
    /// </remarks>
    private static object RedactedForASeller(object dto) =>
        dto switch
        {
            SaleDocumentDto document => EarningsConfidentiality.Redact(document, showsEarnings: false),
            SaleDocumentListItemDto row => EarningsConfidentiality.Redact(row, showsEarnings: false),
            LegDto leg => EarningsConfidentiality
                .Redact(Populated<SaleDocumentDto>() with { Legs = [leg] }, showsEarnings: false)
                .Legs.Single(),
            SalesSummaryDto summary => EarningsConfidentiality.Redact(summary, showsEarnings: false),
            GoodsFlowDto goods => InADay(goods).Goods,
            GoodsSideDto side => InADay(Populated<GoodsFlowDto>() with { Sold = side }).Goods.Sold,
            GoodsRowDto row => InADay(
                    Populated<GoodsFlowDto>() with
                    {
                        Sold = Populated<GoodsSideDto>() with { Rows = [row] },
                    }
                )
                .Goods.Sold.Rows.Single(),
            Customer360Dto card => EarningsConfidentiality.Redact(card, showsEarnings: false),
            VaultTransactionDto transaction => EarningsConfidentiality.Redact(transaction, showsEarnings: false),
            _ => throw new NotSupportedException(dto.GetType().Name),
        };

    private static SalesSummaryDto InADay(GoodsFlowDto goods) =>
        EarningsConfidentiality.Redact(Populated<SalesSummaryDto>() with { Goods = goods }, showsEarnings: false);

    /// <summary>The record a member carries — itself, or what its list holds.</summary>
    private static Type ShapeOf(Type type)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;

        return target.IsGenericType && target.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)
            ? target.GetGenericArguments()[0]
            : target;
    }

    private static T Populated<T>() => (T)Populated(typeof(T));

    /// <summary>
    /// An instance with every member set to something — through the widest constructor, recursively.
    /// </summary>
    private static object Populated(Type type)
    {
        var constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();

        return constructor.Invoke([.. constructor.GetParameters().Select(p => SomeValue(p.ParameterType))]);
    }

    private static object SomeValue(Type type)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;

        if (target == typeof(string))
            return "x";
        if (target == typeof(int))
            return 7;
        if (target == typeof(decimal))
            return 1.5m;
        if (target == typeof(bool))
            return true;
        if (target == typeof(DateTimeOffset))
            return DateTimeOffset.UnixEpoch;
        if (target == typeof(DateOnly))
            return new DateOnly(2026, 9, 14);
        if (target.IsEnum)
            return Enum.GetValues(target).Cast<object>().Last();

        if (target.IsGenericType && target.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            var element = target.GetGenericArguments()[0];
            var array = Array.CreateInstance(element, 1);
            array.SetValue(SomeValue(element), 0);
            return array;
        }

        return Populated(target);
    }

    /// <summary>Whether a value still says something: null and an empty list say nothing.</summary>
    private static bool Says(object? value) =>
        value switch
        {
            null => false,
            string => true,
            IEnumerable sequence => sequence.GetEnumerator().MoveNext(),
            _ => true,
        };
}
