using System.Collections;
using System.Reflection;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// What a seller may not read off a fiş, and the one gate that decides it.
/// </summary>
/// <remarks>
/// <para>A fiş's profit is the has of its incoming legs less the has of its outgoing ones, so the
/// redaction is only real if it reaches every leg: a seller holding each <c>FineValue</c> holds the
/// profit one subtraction away. The same goes for a fixed-cost line — its cost beside its visible line
/// total <i>is</i> its profit.</para>
///
/// <para>Two read paths — the document and the list row — carry the same figures, and both pass
/// through this gate.</para>
/// </remarks>
public class SaleConfidentialityTests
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
            PureGoldGrams: 1.170m,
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
            PureGoldOut: 1.170m,
            PureGoldIn: 1.521m,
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
                    PureGoldGrams = 0m,
                    CostAmount = 100m,
                    CostCurrency = DisplayCurrency.EUR,
                    Profit = 100m,
                },
                Leg("tender:1", LegKind.Tender, LegDirection.In) with
                {
                    Asset = new ValuableRefDto(ValuableKind.ScrapGold, null, Karat.Karat14, null, "scrapgold:14"),
                    TenderKind = TenderKind.ScrapGold,
                    Quantity = 2.60m,
                    PureGoldGrams = 1.521m,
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
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: false);

        Assert.Empty(dto.Profits);
        // Withheld is its own answer: neither "computed" nor "uncomputed".
        Assert.Null(dto.IsProfitUncomputed);
        Assert.Null(dto.PureGoldRate);
        Assert.Null(dto.PureGoldRateSource);
        Assert.Null(dto.PureSilverRate);
    }

    [Fact]
    public void TheRedactionReachesEveryLeg()
    {
        // The totals are the obvious half. Every leg's has value left standing rebuilds the profit by
        // subtraction, and a fixed-cost cost rebuilds it against the line total.
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: false);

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
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: false);

        Assert.Equal("F-2026-000418", dto.DocumentNo);
        Assert.Equal(SaleKind.Gold, dto.Kind);
        Assert.Equal(12_000m, dto.ItemsTotal);
        Assert.Equal(5_000m, dto.CurrentAccountAmount);
        Assert.Equal(1.170m, dto.PureGoldOut);

        var scrap = dto.Legs.Single(l => l.Id == "tender:1");
        Assert.Equal(2.60m, scrap.Quantity);
        Assert.Equal(1.521m, scrap.PureGoldGrams);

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
        var row = SaleConfidentiality.Redact(ListRow(), showsProfit: false);

        Assert.Empty(row.Profits);
        Assert.Null(row.IsProfitUncomputed);
        Assert.Null(row.PureGoldRate);
        Assert.Null(row.PureGoldRateSource);

        Assert.Equal("F-2026-000418", row.DocumentNo);
        Assert.Equal(12_000m, row.ItemsTotal);
        Assert.Equal(1.170m, row.PureGoldOut);
        Assert.Equal(SaleKind.Gold, row.Kind);
    }

    [Fact]
    public void AnAdminKeepsEveryFigure()
    {
        var dto = SaleConfidentiality.Redact(Fis(), showsProfit: true);

        Assert.Equal(7_000m, dto.PureGoldRate);
        Assert.Equal(PureGoldRateSource.Entered, dto.PureGoldRateSource);
        Assert.False(dto.IsProfitUncomputed);
        Assert.Equal(0.054m, Assert.Single(dto.Profits).Amount);
        Assert.Equal(1.714m, dto.Legs.Single(l => l.Id == "item:1").FineValue);
        Assert.Equal(100m, dto.Legs.Single(l => l.Id == "item:2").Profit);

        var row = SaleConfidentiality.Redact(ListRow(), showsProfit: true);

        Assert.Equal(0.054m, Assert.Single(row.Profits).Amount);
        Assert.False(row.IsProfitUncomputed);
        Assert.Equal(7_000m, row.PureGoldRate);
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
    /// <para>What stays readable is what the sale was — the document, the money, the metal that
    /// crossed, the counter's own negotiating figures. What goes is what the shop made and the has each
    /// leg was worth; see <see cref="SaleConfidentiality"/> for what that does and does not protect.</para>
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
                    nameof(SaleDocumentDto.PureGoldOut),
                    nameof(SaleDocumentDto.PureGoldIn),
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
                    nameof(LegDto.PureGoldGrams),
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
        };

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

            if (visible.Contains(property.Name))
            {
                // Collections are compared by what they hold, not by reference.
                if (before is IEnumerable sequence and not string)
                    Assert.Equal(sequence.Cast<object>().Count(), ((IEnumerable)after!).Cast<object>().Count());
                else
                    Assert.Equal(before, after);
            }
            else
            {
                Assert.False(Says(after), $"{type.Name}.{property.Name} reaches a seller");
            }
        }
    }

    /// <summary>The redaction a seller's read goes through, for whichever shape is asked.</summary>
    private static object RedactedForASeller(object dto) =>
        dto switch
        {
            SaleDocumentDto document => SaleConfidentiality.Redact(document, showsProfit: false),
            SaleDocumentListItemDto row => SaleConfidentiality.Redact(row, showsProfit: false),
            // A leg is only ever read inside its document, so it is redacted the way it travels.
            LegDto leg => SaleConfidentiality
                .Redact((SaleDocumentDto)Populated(typeof(SaleDocumentDto)) with { Legs = [leg] }, showsProfit: false)
                .Legs.Single(),
            _ => throw new NotSupportedException(dto.GetType().Name),
        };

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
