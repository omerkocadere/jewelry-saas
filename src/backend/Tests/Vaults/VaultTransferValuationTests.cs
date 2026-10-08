using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A transfer's has total is the Kasa's has for the same goods, never a second figure.
/// </summary>
/// <remarks>
/// The owner's figures: 14K hurda counted at 570 milyem where its hallmark says 585, a çeyrek at the
/// shop's has çarpanı. Five çeyrek and 2,60 g of 14K are 8,025 + 1,482 = 9,507 has on the Kasa card, so
/// a transfer moving them reads 9,507 — not the 9,546 the hallmark would give.
/// </remarks>
public class VaultTransferValuationTests
{
    private const int CeyrekId = 7;

    private static readonly ValuationBoard Board = new()
    {
        GoldRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(7_000m, PureGoldRateSource.Feed, AsOf: null),
        },
        SilverRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(60m, PureGoldRateSource.Feed, AsOf: null),
        },
        FineConversions = Boards.Conversions(
            scrap: new Dictionary<Karat, decimal> { [Karat.Karat14] = 0.570m },
            coins: new Dictionary<int, decimal> { [CeyrekId] = 1.605m }
        ),
    };

    private static VaultTransferDto Transfer(params VaultTransferLineRow[] lines) => Transfer(Board, lines);

    private static VaultTransferDto Transfer(ValuationBoard board, params VaultTransferLineRow[] lines) =>
        VaultTransferMapper.Map(
            new VaultTransferRow(
                Id: 1,
                VaultTransferStatus.Approved,
                SourceVaultId: 1,
                SourceVaultName: "Çekmece 1",
                TargetVaultId: 2,
                TargetVaultName: "Vitrin",
                Description: null,
                OccurredAt: DateTimeOffset.UnixEpoch,
                Created: DateTimeOffset.UnixEpoch,
                InitiatedByUserId: null,
                ReviewedByUserId: null,
                ReviewedAt: null,
                ReviewNote: null,
                lines
            ),
            board,
            UserNameLookup.Empty
        );

    private static VaultTransferLineRow Coins(decimal count) => new(ValuableKind.GoldCoin, null, null, CeyrekId, count);

    private static VaultTransferLineRow Scrap14(decimal grams) => new(ValuableKind.Gold, null, Karat.Karat14, null, grams);

    [Fact]
    public void GoldValuables_AreValuedAtTheShopsOwnHasFigures_AsTheKasaValuesThem()
    {
        var transfer = Transfer(Coins(5m), Scrap14(2.60m));

        Assert.Equal(9.507m, transfer.TotalPureGold);
    }

    [Fact]
    public void ACoin_CountsAtTheShopsOwnCarpan_NotTheCatalogFigure()
    {
        // A shop that counts a çeyrek at 1,610 rather than the catalog's 1,605 — the difference is the
        // whole point of the board, and a transfer must read the shop's figure like the Kasa card does.
        var ownBoard = new ValuationBoard
        {
            GoldRates = Board.GoldRates,
            SilverRates = Board.SilverRates,
            FineConversions = new Dictionary<ValuableRef, decimal>(Board.FineConversions)
            {
                [ValuableRef.Coin(CeyrekId)] = 1.610m,
            },
        };

        var transfer = Transfer(ownBoard, Coins(2m));

        Assert.Equal(3.220m, transfer.TotalPureGold);
    }

    [Fact]
    public void AnUnlistedKarat_FallsBackToItsHallmark_AsTheKasaDoes()
    {
        var transfer = Transfer(new VaultTransferLineRow(ValuableKind.Gold, null, Karat.Karat22, null, 10m));

        Assert.Equal(9.160m, transfer.TotalPureGold);
    }

    [Fact]
    public void ABar_CountsAtItsHallmark()
    {
        var transfer = Transfer(new VaultTransferLineRow(ValuableKind.Gold, null, Karat.Karat24, null, 100m));

        Assert.Equal(99.500m, transfer.TotalPureGold);
    }

    [Fact]
    public void CashAndSilver_StayOutOfTheTotal_SoARecordNeverDriftsWithTheRate()
    {
        var transfer = Transfer(
            Coins(1m),
            new VaultTransferLineRow(ValuableKind.Cash, SettlementUnit.TRY, null, null, 70_000m),
            new VaultTransferLineRow(ValuableKind.SilverBar, null, Karat.Silver999, null, 1_000m)
        );

        Assert.Equal(1.605m, transfer.TotalPureGold);
        Assert.Equal(3, transfer.ItemCount);
        Assert.Equal(["COIN:7", "CASH:TRY", "SBAR:999"], transfer.Items.Select(i => i.Asset.AssetKey));
    }

    [Fact]
    public void EachLineCarriesItsOwnHas_AndTheLinesAddUpToTheTotal()
    {
        // The list writes a line's has beside its quantity, so it is the same arithmetic as the total:
        // five çeyrek 8,025 and 2,60 g of 14K hurda 1,482.
        var transfer = Transfer(Coins(5m), Scrap14(2.60m));

        Assert.Equal([8.025m, 1.482m], transfer.Items.Select(i => i.PureGold));
        Assert.Equal(transfer.TotalPureGold, transfer.Items.Sum(i => i.PureGold));
    }

    [Fact]
    public void ALineTheTotalDoesNotCount_CarriesNoHas()
    {
        var transfer = Transfer(
            Coins(1m),
            new VaultTransferLineRow(ValuableKind.Cash, SettlementUnit.TRY, null, null, 70_000m),
            new VaultTransferLineRow(ValuableKind.SilverBar, null, Karat.Silver999, null, 1_000m)
        );

        // Nought, so the screen writes no "(0 has)" beside a lira line.
        Assert.Equal([1.605m, 0m, 0m], transfer.Items.Select(i => i.PureGold));
    }
}
