using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A drawer's history is paged, filtered and sorted by transaction — and a transaction comes back whole.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because every rule here is SQL: the range of headers a page is,
/// the semi-join a filter becomes, the union a date range is, and the order a page boundary is cut
/// in.</para>
///
/// <para>One drawer, Kasa, on a board of has altın ₺7.000 / $100, has gümüş ₺60 and 14K counted at 570:
/// <list type="bullet">
/// <item>13 Sept — <b>M1</b> opening ₺50.000 (10:00); <b>T</b> ₺5.000 to Depo (12:00), rejected and
/// sent back (13:00).</item>
/// <item>14 Sept — <b>A</b> (10:00) a ring (1,714) for 2,60 gr 14K (1,482), ₺700 (0,100), $10 (0,100), a
/// ₺350 card that settles at Garanti POS (0,050) and ₺250 left on Mehmet's account (0,036): +0,054.
/// <b>B</b> (11:00) 5 gr of 24K bar for ₺35.000, cancelled on the 15th. <b>G</b> (12:00) a silver bar
/// bought: +5,000 has gümüş. <b>W</b> (13:00) a watch bought at 100 € sold for ₺9.000 at 45: +100 €.
/// <b>M2</b> (13:00, the same second as W) a ₺500 expense. <b>K</b> (14:00) a ring paid wholly by card —
/// nothing moves in Kasa.</item>
/// <item>15 Sept — B's two reversals (09:00), and nothing else.</item>
/// </list>
/// Eight transactions; newest first they read K, W, M2, G, B, A, T, M1. Their headers are written
/// oldest first, M2's before W's, so the pair that shares a second is ordered by id.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultTransactionPagingTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset ReadAt = new(2026, 9, 14, 9, 0, 0, TimeSpan.Zero);

    private static readonly ValuationBoard Board = new()
    {
        GoldRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(7_000m, PureGoldRateSource.Feed, ReadAt),
            [DisplayCurrency.USD] = new(100m, PureGoldRateSource.Feed, ReadAt),
        },
        SilverRates = new Dictionary<DisplayCurrency, FineRate>
        {
            [DisplayCurrency.TRY] = new(60m, PureGoldRateSource.Feed, ReadAt),
        },
        FineConversions = Boards.Conversions(scrap: new Dictionary<Karat, decimal> { [Karat.Karat14] = 0.570m }),
    };

    private static readonly FineSettlement GoldFis = new(FineMetal.Gold, Board);
    private static readonly FineSettlement SilverFis = new(FineMetal.Silver, Board);
    private static readonly FineSettlement FixedCostFis = new(null, Board);

    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);
    private static readonly ValuableRef Dollar = ValuableRef.Cash(SettlementUnit.USD);
    private static readonly ValuableRef Scrap14 = ValuableRef.Gold(Karat.Karat14);
    private static readonly ValuableRef Bar24 = ValuableRef.Gold(Karat.Karat24);
    private static readonly ValuableRef SilverBar = ValuableRef.SilverBar(Karat.Silver999);

    private static DateTimeOffset At(int day, int hour) => new(2026, 9, day, hour, 0, 0, TimeSpan.Zero);

    /// <summary>What a test needs back from the seed: where things are, and each transaction's id.</summary>
    /// <param name="Ids">
    /// Every header by name — Kasa's by the transaction's name, the bank account's as <c>A@bank</c>.
    /// </param>
    /// <param name="MovementIds">The hand-typed movements, by the name of their transaction.</param>
    private sealed record Seeded(
        int VaultId,
        int BankId,
        FakeCurrentUser Seller,
        IReadOnlyDictionary<string, int> Ids,
        IReadOnlyDictionary<string, int> MovementIds
    )
    {
        public int this[string name] => Ids[name];
    }

    private static SaleDocument Close(
        string no,
        int storeId,
        int vaultId,
        int? counterpartyId,
        SaleKind kind,
        FineSettlement settlement,
        DateTimeOffset at,
        SaleDocumentItem[] items,
        SaleDocumentTender[] tenders,
        decimal onAccount = 0m
    )
    {
        var fis = SaleDocument.Complete(
            no,
            storeId,
            vaultId,
            counterpartyId,
            DisplayCurrency.TRY,
            kind,
            items,
            tenders,
            LedgerResidual.InMoney(SettlementUnit.TRY, onAccount),
            new SaleSeal(
                7_000m,
                PureGoldRateSource.Feed,
                kind == SaleKind.Silver ? 60m : null,
                settlement.OfResidual(SettlementUnit.TRY, onAccount)
            ),
            new SaleDocumentContext(at, null, "Ayşe"),
            IdentificationStamps.Small
        );

        fis.TenantId = Tenant;
        return fis;
    }

    private static SaleDocumentTender Cash(
        ValuableRef money,
        decimal quantity,
        decimal price,
        FineSettlement settlement
    ) =>
        SaleDocumentTender.Take(
            TenderKind.Cash,
            money,
            LinePricing.Of(PriceBasis.PerUnit, quantity, price),
            0m,
            settlement
        );

    private static SaleDocumentTender Card(decimal amount, int bankId) =>
        SaleDocumentTender.Take(
            TenderKind.CreditCard,
            Lira,
            LinePricing.Of(PriceBasis.PerUnit, amount, 1m),
            0m,
            GoldFis,
            card: new SaleTenderCardTerms(1, null, null),
            bankAccountId: bankId
        );

    private static VaultTransaction Header(int vaultId, DateTimeOffset at, VaultSourceKind source, int? sourceId)
    {
        var header = VaultTransaction.Open(vaultId, source, sourceId, at);
        header.TenantId = Tenant;
        return header;
    }

    private static VaultMovement Move(
        VaultTransaction transaction,
        ValuableRef asset,
        decimal quantity,
        VaultMovementType type,
        DateTimeOffset at,
        VaultDirection? direction = null
    )
    {
        var movement = VaultMovement.Create(
            transaction,
            asset,
            quantity,
            type,
            new VaultMovementContext(at, null, "Ayşe"),
            direction
        );
        movement.TenantId = Tenant;
        return movement;
    }

    private static readonly VaultMovementContext Cancelling = new(At(15, 9), null, "Ayşe");

    private async Task<Seeded> SeedAsync()
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.Counterparties.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var seller = await CounterSeller.EnsureAsync(db);

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        var category = new Category { Code = "YZK", Name = "Yüzük" };
        db.Stores.Add(store);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        kasa.TenantId = Tenant;
        kasa.AssignedUsers.Add(new VaultUser { UserId = seller.UserId!.Value });
        var depo = Vault.OpenDrawer("Depo", store.Id);
        depo.TenantId = Tenant;
        var bank = Vault.OpenBankAccount("Garanti POS", SettlementUnit.TRY);
        bank.TenantId = Tenant;
        db.Vaults.AddRange(kasa, depo, bank);

        var mehmet = new Counterparty
        {
            TenantId = Tenant,
            FullName = "Mehmet Demir",
            Type = CounterpartyType.Individual,
        };
        db.Counterparties.Add(mehmet);

        Product Piece(string code, PricingMode mode, MetalType? metal) =>
            new()
            {
                TenantId = Tenant,
                StoreId = store.Id,
                CategoryId = category.Id,
                Code = code,
                PricingMode = mode,
                MetalType = metal,
                FixedCostInfo = mode == PricingMode.FixedCost ? new FixedCostInfo(100m, DisplayCurrency.EUR) : null,
            };

        var ring = Piece("YZK-0001", PricingMode.GramBased, MetalType.Gold);
        var cardRing = Piece("YZK-0002", PricingMode.GramBased, MetalType.Gold);
        var watch = Piece("SAT-0001", PricingMode.FixedCost, null);
        db.Products.AddRange(ring, cardRing, watch);
        await db.SaveChangesAsync();

        var a = Close(
            "2026-00001",
            store.Id,
            kasa.Id,
            mehmet.Id,
            SaleKind.Gold,
            GoldFis,
            At(14, 10),
            [SaleDocumentItem.ForProduct(ring, 12_124m, 1.170m, 1.714m)],
            [
                SaleDocumentTender.Take(
                    TenderKind.Gold,
                    Scrap14,
                    LinePricing.Of(PriceBasis.Lot, 2.60m, 10_374m),
                    PureMetal.GoldGrams(Karat.Karat14, 2.60m),
                    GoldFis
                ),
                Cash(Lira, 700m, 1m, GoldFis),
                Cash(Dollar, 10m, 45m, GoldFis),
                Card(350m, bank.Id),
            ],
            onAccount: 250m
        );

        var b = Close(
            "2026-00002",
            store.Id,
            kasa.Id,
            null,
            SaleKind.Gold,
            GoldFis,
            At(14, 11),
            [
                SaleDocumentItem.ForValuable(
                    Bar24,
                    LinePricing.Of(PriceBasis.Lot, 5m, 35_000m),
                    PureMetal.GoldGrams(Karat.Karat24, 5m),
                    GoldFis.Of(Bar24, 5m)
                ),
            ],
            [Cash(Lira, 35_000m, 1m, GoldFis)]
        );
        b.Cancel(At(15, 9), null, "Ayşe");

        var g = Close(
            "2026-00003",
            store.Id,
            kasa.Id,
            null,
            SaleKind.Silver,
            SilverFis,
            At(14, 12),
            [
                SaleDocumentItem.ForValuable(
                    Lira,
                    LinePricing.Of(PriceBasis.PerUnit, 2_697m, 1m),
                    0m,
                    SilverFis.Of(Lira, 2_697m)
                ),
            ],
            [
                SaleDocumentTender.Take(
                    TenderKind.SilverBar,
                    SilverBar,
                    LinePricing.Of(PriceBasis.Lot, 50m, 2_697m),
                    0m,
                    SilverFis
                ),
            ]
        );

        var w = Close(
            "2026-00004",
            store.Id,
            kasa.Id,
            null,
            SaleKind.FixedCost,
            FixedCostFis,
            At(14, 13),
            [
                SaleDocumentItem.ForFixedCostProduct(
                    watch,
                    9_000m,
                    DisplayCurrency.TRY,
                    new Dictionary<DisplayCurrency, decimal?> { [DisplayCurrency.TRY] = 1m / 45m }
                ),
            ],
            [Cash(Lira, 9_000m, 1m, FixedCostFis)]
        );

        var k = Close(
            "2026-00005",
            store.Id,
            kasa.Id,
            null,
            SaleKind.Gold,
            GoldFis,
            At(14, 14),
            [SaleDocumentItem.ForProduct(cardRing, 12_000m, 1.170m, 1.714m)],
            [Card(12_000m, bank.Id)]
        );

        db.SaleDocuments.AddRange(a, b, g, w, k);

        var t = VaultTransfer.Start(kasa.Id, depo.Id, At(13, 12), "Depoya", [VaultTransferItem.Create(Lira, 5_000m)]);
        t.TenantId = Tenant;
        db.VaultTransfers.Add(t);
        await db.SaveChangesAsync();

        t.Reject(seller.UserId.Value, At(13, 13), null);

        // Oldest first, one save each, so the ids follow the times — and M2's comes before W's.
        var headers = new (string Name, VaultTransaction Header)[]
        {
            ("M1", Header(kasa.Id, At(13, 10), VaultSourceKind.Manual, null)),
            ("T", Header(kasa.Id, At(13, 12), VaultSourceKind.VaultTransfer, t.Id)),
            ("A", Header(kasa.Id, At(14, 10), VaultSourceKind.SaleDocument, a.Id)),
            ("A@bank", Header(bank.Id, At(14, 10), VaultSourceKind.SaleDocument, a.Id)),
            ("B", Header(kasa.Id, At(14, 11), VaultSourceKind.SaleDocument, b.Id)),
            ("G", Header(kasa.Id, At(14, 12), VaultSourceKind.SaleDocument, g.Id)),
            ("M2", Header(kasa.Id, At(14, 13), VaultSourceKind.Manual, null)),
            ("W", Header(kasa.Id, At(14, 13), VaultSourceKind.SaleDocument, w.Id)),
            // Paid wholly by card: a header on the drawer it was rung on, and nothing moved there.
            ("K", Header(kasa.Id, At(14, 14), VaultSourceKind.SaleDocument, k.Id)),
            ("K@bank", Header(bank.Id, At(14, 14), VaultSourceKind.SaleDocument, k.Id)),
        }.ToDictionary(h => h.Name, h => h.Header);

        foreach (var header in headers.Values)
        {
            db.VaultTransactions.Add(header);
            await db.SaveChangesAsync();
        }

        var m1 = Move(headers["M1"], Lira, 50_000m, VaultMovementType.OpeningBalance, At(13, 10));
        var m2 = Move(headers["M2"], Lira, 500m, VaultMovementType.Expense, At(14, 13));

        var bSold = Move(headers["B"], Bar24, 5m, VaultMovementType.SaleItemOut, At(14, 11));
        var bTaken = Move(headers["B"], Lira, 35_000m, VaultMovementType.SaleTender, At(14, 11));

        db.VaultMovements.AddRange(
            m1,
            m2,
            Move(headers["T"], Lira, 5_000m, VaultMovementType.TransferOut, At(13, 12)),
            Move(headers["T"], Lira, 5_000m, VaultMovementType.Reversal, At(13, 13), VaultDirection.In),
            Move(headers["A"], Scrap14, 2.60m, VaultMovementType.SaleTender, At(14, 10)),
            Move(headers["A"], Lira, 700m, VaultMovementType.SaleTender, At(14, 10)),
            Move(headers["A"], Dollar, 10m, VaultMovementType.SaleTender, At(14, 10)),
            Move(headers["A@bank"], Lira, 350m, VaultMovementType.SaleTender, At(14, 10)),
            bSold,
            bTaken,
            Move(headers["G"], SilverBar, 50m, VaultMovementType.SaleTender, At(14, 12)),
            Move(headers["G"], Lira, 2_697m, VaultMovementType.SaleItemOut, At(14, 12)),
            Move(headers["W"], Lira, 9_000m, VaultMovementType.SaleTender, At(14, 13)),
            Move(headers["K@bank"], Lira, 12_000m, VaultMovementType.SaleTender, At(14, 14))
        );

        // B's undo joins B's transaction; the header keeps the 14th.
        var bReversed = bSold.Reverse(Cancelling);
        var bRefunded = bTaken.Reverse(Cancelling);
        bReversed.TenantId = Tenant;
        bRefunded.TenantId = Tenant;
        db.VaultMovements.AddRange(bReversed, bRefunded);

        await db.SaveChangesAsync();

        return new Seeded(
            kasa.Id,
            bank.Id,
            seller,
            headers.ToDictionary(h => h.Key, h => h.Value.Id),
            new Dictionary<string, int> { ["M1"] = m1.Id, ["M2"] = m2.Id }
        );
    }

    /// <summary>Clears what this class writes that holds a drawer in place.</summary>
    /// <remarks>
    /// After each test as well as before it: a drawer with history, a transfer or a fiş cannot be
    /// deleted, and neighbours on this container clear drawers without clearing those first.
    /// </remarks>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.VaultTransfers.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
    }

    private async Task<PaginatedList<VaultTransactionDto>> ReadAsync(
        GetVaultTransactionsQuery query,
        ICurrentUser? reader = null
    )
    {
        var user = reader ?? new FakeCurrentUser();

        await using var context = fixture.CreateContext(user);

        var result = await new GetVaultTransactionsQueryHandler(context, user).Handle(query, CancellationToken.None);

        Assert.True(result.IsSuccess);
        return result.Value;
    }

    /// <summary>Every transaction, one read, newest first — the reference the paged reads are held to.</summary>
    private Task<PaginatedList<VaultTransactionDto>> AllAsync(Seeded seeded, ICurrentUser? reader = null) =>
        ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.VaultId, PageSize = 50 }, reader);

    private static string[] Names(Seeded seeded, IEnumerable<VaultTransactionDto> transactions)
    {
        var byId = seeded.Ids.ToDictionary(pair => pair.Value, pair => pair.Key);
        return [.. transactions.Select(t => byId[t.Id])];
    }

    /// <summary>Runs a test on a fresh seed and leaves the container as it found it.</summary>
    private async Task WithSeedAsync(Func<Seeded, Task> test)
    {
        var seeded = await SeedAsync();

        try
        {
            await test(seeded);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public Task Paging_CountsTransactions_AndNeverSplitsOne() =>
        WithSeedAsync(async seeded =>
        {
            var whole = await AllAsync(seeded);
            var legsOf = whole.Items.ToDictionary(t => t.Id, t => t.Legs.Select(l => l.Id).ToArray());

            var seen = new List<VaultTransactionDto>();

            for (var pageNumber = 1; pageNumber <= 4; pageNumber++)
            {
                var page = await ReadAsync(
                    new GetVaultTransactionsQuery
                    {
                        VaultId = seeded.VaultId,
                        PageNumber = pageNumber,
                        PageSize = 2,
                    }
                );

                Assert.Equal(8, page.TotalCount);
                Assert.Equal(4, page.TotalPages);
                Assert.Equal(2, page.Items.Count);
                seen.AddRange(page.Items);
            }

            // No key on two pages, none missing, in the one order the unpaged read gives.
            Assert.Equal(["K", "W", "M2", "G", "B", "A", "T", "M1"], Names(seeded, seen));

            // Every block arrives with the same legs whichever page it falls on.
            Assert.All(seen, t => Assert.Equal(legsOf[t.Id], t.Legs.Select(l => l.Id)));

            // A's three movements here, its bank tender, its piece and its debt: one block of six legs.
            Assert.Equal(6, seen.Single(t => t.Id == seeded["A"]).Legs.Count);
            Assert.Equal(2, seen.Single(t => t.Id == seeded["T"]).Legs.Count);
        });

    [RequiresDockerFact]
    public Task AnAssetFilter_SelectsTheTransactionsThatMovedIt_Whole() =>
        WithSeedAsync(async seeded =>
        {
            var page = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    AssetKind = ValuableKind.Gold,
                    AssetPurity = Karat.Karat14,
                }
            );

            var a = Assert.Single(page.Items);
            Assert.Equal(seeded["A"], a.Id);
            Assert.Equal(1, page.TotalCount);

            // The hurda matched; the lira, the dollars, the card and the debt came along with it.
            Assert.Equal(6, a.Legs.Count);
        });

    [RequiresDockerFact]
    public Task ATypeFilter_SelectsTheTransactionsWithThatMovement_Whole() =>
        WithSeedAsync(async seeded =>
        {
            var page = await ReadAsync(
                new GetVaultTransactionsQuery { VaultId = seeded.VaultId, MovementType = VaultMovementType.Reversal }
            );

            Assert.Equal(["B", "T"], Names(seeded, page.Items));

            // B as its fiş reads — the bar and the lira, not the reversals; T as both of its movements.
            Assert.Equal(2, page.Items.First().Legs.Count);
            Assert.True(page.Items.First().IsCancelled);

            var transfer = page.Items.Last();
            Assert.True(transfer.IsCancelled);
            Assert.Equal(
                [VaultMovementType.TransferOut, VaultMovementType.Reversal],
                transfer.Legs.Select(l => l.MovementType!.Value)
            );
            Assert.Equal([LegDirection.Out, LegDirection.In], transfer.Legs.Select(l => l.Direction));
            Assert.Equal(VaultTransactionLinkTarget.VaultTransfer, transfer.Link!.Target);
            Assert.Equal("Depo", transfer.Link.Label);
            Assert.Equal($"T{transfer.Link.Id}", transfer.Number);
        });

    [RequiresDockerFact]
    public Task ADateRange_FindsAFisByItsCancellation_AndKeepsItsOwnTime() =>
        WithSeedAsync(async seeded =>
        {
            var page = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    From = At(15, 0),
                    To = At(15, 0),
                }
            );

            // Only B moved Kasa on the 15th — its reversals — and it is listed where it was rung up.
            var b = Assert.Single(page.Items);
            Assert.Equal(seeded["B"], b.Id);
            Assert.Equal(At(14, 11), b.OccurredAt);
            Assert.Equal("2026-00002", b.Number);
        });

    [RequiresDockerFact]
    public Task ANumber_FindsThatTransaction_AndOnlyThat_WhateverItsKind() =>
        WithSeedAsync(async seeded =>
        {
            var everything = (await AllAsync(seeded)).Items;

            // Every number the history prints — a fiş's, a transfer's, a hand-typed entry's, and K's,
            // a fiş paid wholly by card that moved nothing on this drawer — finds exactly its own.
            Assert.Equal(8, everything.Count);

            foreach (var transaction in everything)
            {
                var found = await ReadAsync(
                    new GetVaultTransactionsQuery { VaultId = seeded.VaultId, Number = transaction.Number }
                );

                Assert.Equal(transaction.Id, Assert.Single(found.Items).Id);
                Assert.Equal(1, found.TotalCount);

                // Found whole, with the legs it would have had unfiltered.
                Assert.Equal(transaction.Legs.Select(l => l.Id), found.Items.Single().Legs.Select(l => l.Id));
            }

            // Typed from a slip, in lower case and with a space either side.
            var transfer = everything.Single(t => t.Id == seeded["T"]);
            var lower = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    Number = $" {transfer.Number.ToLowerInvariant()} ",
                }
            );

            Assert.Equal(seeded["T"], Assert.Single(lower.Items).Id);
        });

    [RequiresDockerFact]
    public Task AFisNumber_IsMatchedFromTheFront_AndOnlyAmongFisler() =>
        WithSeedAsync(async seeded =>
        {
            async Task<string[]> Find(string number) =>
                Names(
                    seeded,
                    (await ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.VaultId, Number = number })).Items
                );

            // The year, and then more of the sequence: a long number said aloud finds its own fiş as
            // soon as enough of it is typed. The transfer and the two hand-typed entries are no fiş.
            Assert.Equal(["K", "W", "G", "B", "A"], await Find("2026-"));
            Assert.Equal(["K", "W", "G", "B", "A"], await Find("2026-0000"));
            Assert.Equal(["B"], await Find("2026-00002"));

            // From the front, never from inside: the bare sequence is not the beginning of any number.
            Assert.Empty(await Find("00002"));
            Assert.Empty(await Find("2027-"));
        });

    [RequiresDockerFact]
    public Task ANumberNobodyHas_FindsNothing_AndIsNotAnError() =>
        WithSeedAsync(async seeded =>
        {
            // Well-formed and absent, an unknown letter, an id too large to be one, and an id of zero.
            foreach (var number in new[] { "T999999", "X5", "T99999999999", "M0", "A", "S1" })
            {
                var page = await ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.VaultId, Number = number });

                Assert.Empty(page.Items);
                Assert.Equal(0, page.TotalCount);
            }
        });

    [RequiresDockerFact]
    public Task ANumber_MeetsTheOtherFilters_AsAnAnd() =>
        WithSeedAsync(async seeded =>
        {
            var all = (await AllAsync(seeded)).Items;
            var numberOf = (string name) => all.Single(t => t.Id == seeded[name]).Number;

            async Task<string[]> Find(string number, VaultMovementType type) =>
                Names(
                    seeded,
                    (
                        await ReadAsync(
                            new GetVaultTransactionsQuery
                            {
                                VaultId = seeded.VaultId,
                                Number = number,
                                MovementType = type,
                            }
                        )
                    ).Items
                );

            // Only B and T were ever reversed: a number names a transaction, and the type narrows it.
            Assert.Equal(["B"], await Find(numberOf("B"), VaultMovementType.Reversal));
            Assert.Equal(["T"], await Find(numberOf("T"), VaultMovementType.Reversal));
            Assert.Empty(await Find(numberOf("A"), VaultMovementType.Reversal));

            // A date alone finds a fiş by its header's own time, with the number beside it.
            var onTheFourteenth = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    Number = numberOf("K"),
                    From = At(14, 0),
                    To = At(14, 0),
                }
            );
            Assert.Equal(seeded["K"], Assert.Single(onTheFourteenth.Items).Id);

            // And the same number on a day it was not rung up finds nothing.
            var onTheThirteenth = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    Number = numberOf("K"),
                    From = At(13, 0),
                    To = At(13, 0),
                }
            );
            Assert.Empty(onTheThirteenth.Items);
        });

    [RequiresDockerFact]
    public Task BothOrders_AreTotal_AndMirrorEachOther() =>
        WithSeedAsync(async seeded =>
        {
            var newest = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    OrderBy = GetVaultTransactionsQuery.NewestFirst,
                }
            );
            var oldest = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    OrderBy = GetVaultTransactionsQuery.OldestFirst,
                    PageSize = 50,
                }
            );

            // W and M2 share a second; the tie breaks by the transaction's id, in the direction asked.
            Assert.True(seeded["W"] > seeded["M2"]);
            Assert.Equal(["K", "W", "M2", "G", "B", "A", "T", "M1"], Names(seeded, (await AllAsync(seeded)).Items));
            Assert.Equal(["M1", "T", "A", "B", "G", "M2", "W", "K"], Names(seeded, oldest.Items));

            // The default page is the head of the same order, read after read.
            Assert.Equal(["K", "W", "M2", "G", "B", "A", "T", "M1"], Names(seeded, newest.Items));
            Assert.Equal(Names(seeded, newest.Items), Names(seeded, (await AllAsync(seeded)).Items));
        });

    [RequiresDockerFact]
    public Task ASeller_ReadsNoProfit_AndNoLegsHas() =>
        WithSeedAsync(async seeded =>
        {
            var owner = await AllAsync(seeded);
            var seller = await AllAsync(seeded, seeded.Seller);

            Assert.Equal(0.054m, owner.Items.Single(t => t.Id == seeded["A"]).Profits!.Single().Amount);
            Assert.Contains(owner.Items.SelectMany(t => t.Legs), leg => leg.FineValue is not null);

            // The drawer is theirs, so they read every block — and nothing the tenant earned on any.
            Assert.Equal(Names(seeded, owner.Items), Names(seeded, seller.Items));
            Assert.All(
                seller.Items.Where(t => t.SourceKind == VaultSourceKind.SaleDocument),
                t =>
                {
                    Assert.NotNull(t.Profits);
                    Assert.Empty(t.Profits);
                    Assert.Null(t.IsProfitUncomputed);
                }
            );
            Assert.All(
                seller.Items.SelectMany(t => t.Legs),
                leg =>
                {
                    Assert.Null(leg.FineValue);
                    Assert.Null(leg.CostAmount);
                    Assert.Null(leg.Profit);
                }
            );

            // What crossed is still there.
            Assert.Equal(
                owner.Items.Single(t => t.Id == seeded["A"]).Legs.Select(l => (l.Id, l.Quantity)),
                seller.Items.Single(t => t.Id == seeded["A"]).Legs.Select(l => (l.Id, l.Quantity))
            );
        });

    [RequiresDockerFact]
    public Task AFisBlock_IsTheWholeFis_WithEachLegWhereItLanded() =>
        WithSeedAsync(async seeded =>
        {
            var a = (await AllAsync(seeded)).Items.Single(t => t.Id == seeded["A"]);

            Assert.Equal("2026-00001", a.Number);
            Assert.Equal(SaleKind.Gold, a.Kind);
            Assert.False(a.IsProfitUncomputed);
            Assert.Equal(VaultTransactionLinkTarget.SaleDocument, a.Link!.Target);
            // The number is the row's own; the link carries no second copy of it.
            Assert.Null(a.Link.Label);

            // The piece came off the shelf — no vault.
            var piece = Assert.Single(a.Legs, l => l.Kind == LegKind.Product);
            Assert.Null(piece.VaultId);
            Assert.Equal(1.714m, piece.FineValue);

            // The hurda, the lira and the dollars landed here.
            Assert.All(
                a.Legs.Where(l => l.Kind == LegKind.Tender && l.TenderKind != TenderKind.CreditCard),
                l => Assert.Equal((seeded.VaultId, "Kasa"), (l.VaultId!.Value, l.VaultName!))
            );
            Assert.Equal(1.482m, a.Legs.Single(l => l.TenderKind == TenderKind.Gold).FineValue);

            // The card settled at the bank, and says so.
            var card = Assert.Single(a.Legs, l => l.TenderKind == TenderKind.CreditCard);
            Assert.Equal((seeded.BankId, "Garanti POS"), (card.VaultId!.Value, card.VaultName!));
            Assert.Equal(0.050m, card.FineValue);

            // What Mehmet still owes is on his account — no vault either.
            var debt = Assert.Single(a.Legs, l => l.Kind == LegKind.Receivable);
            Assert.Null(debt.VaultId);
            Assert.Equal(250m, debt.Amount);
            Assert.Equal(0.036m, debt.FineValue);
        });

    [RequiresDockerFact]
    public Task EachFis_EarnsInItsOwnUnit() =>
        WithSeedAsync(async seeded =>
        {
            var all = (await AllAsync(seeded)).Items;

            Assert.Equal(
                new ProfitAmountDto(SettlementUnit.PureGoldGram, 0.054m),
                Assert.Single(all.Single(t => t.Id == seeded["A"]).Profits!)
            );
            Assert.Equal(
                new ProfitAmountDto(SettlementUnit.PureSilverGram, 5.000m),
                Assert.Single(all.Single(t => t.Id == seeded["G"]).Profits!)
            );
            Assert.Equal(
                new ProfitAmountDto(SettlementUnit.EUR, 100.00m),
                Assert.Single(all.Single(t => t.Id == seeded["W"]).Profits!)
            );

            // Nothing but a fiş earns: a transfer and a hand-typed row carry no profit at all.
            Assert.All(
                all.Where(t => t.SourceKind != VaultSourceKind.SaleDocument),
                t =>
                {
                    Assert.Null(t.Kind);
                    Assert.Null(t.Profits);
                    Assert.Null(t.IsProfitUncomputed);
                }
            );
        });

    [RequiresDockerFact]
    public Task AHandTypedMovement_IsATransactionOfItsOwn() =>
        WithSeedAsync(async seeded =>
        {
            var all = (await AllAsync(seeded)).Items;

            foreach (var name in new[] { "M1", "M2" })
            {
                var row = all.Single(t => t.Id == seeded[name]);
                var movementId = seeded.MovementIds[name];

                Assert.Equal(VaultSourceKind.Manual, row.SourceKind);
                // Numbered by its transaction, which holds this one movement and nothing else.
                Assert.Equal($"M{seeded[name]}", row.Number);
                Assert.Null(row.Link);
                Assert.False(row.IsCancelled);

                var leg = Assert.Single(row.Legs);
                Assert.Equal(LegKind.VaultMovement, leg.Kind);
                Assert.Equal($"movement:{movementId}", leg.Id);
                Assert.Equal((seeded.VaultId, "Kasa"), (leg.VaultId!.Value, leg.VaultName!));
                Assert.Null(leg.FineValue);
            }

            var expense = all.Single(t => t.Id == seeded["M2"]).Legs.Single();
            Assert.Equal(
                (LegDirection.Out, 500m, VaultMovementType.Expense),
                (expense.Direction, expense.Quantity, expense.MovementType!.Value)
            );
        });

    [RequiresDockerFact]
    public Task AFisPaidWhollyByCard_IsListedOnItsDrawer_OnlyWhileNothingIsFilteredByWhatMoved() =>
        WithSeedAsync(async seeded =>
        {
            var unfiltered = await AllAsync(seeded);
            var k = unfiltered.Items.Single(t => t.Id == seeded["K"]);

            Assert.Equal(At(14, 14), k.OccurredAt);
            Assert.Equal(2, k.Legs.Count);
            Assert.Equal(seeded.BankId, k.Legs.Single(l => l.TenderKind == TenderKind.CreditCard).VaultId);

            // A date range still finds it, by its own time.
            var sameDay = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    From = At(14, 0),
                    To = At(14, 0),
                }
            );
            Assert.Equal(["K", "W", "M2", "G", "B", "A"], Names(seeded, sameDay.Items));

            // Nothing of it moved here, so nothing of it can match a valuable or a type.
            var lira = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    AssetKind = ValuableKind.Cash,
                    AssetCurrency = SettlementUnit.TRY,
                    PageSize = 50,
                }
            );
            Assert.Equal(["W", "M2", "G", "B", "A", "T", "M1"], Names(seeded, lira.Items));

            var sales = await ReadAsync(
                new GetVaultTransactionsQuery { VaultId = seeded.VaultId, MovementType = VaultMovementType.SaleTender }
            );
            Assert.Equal(["W", "G", "B", "A"], Names(seeded, sales.Items));
        });

    [RequiresDockerFact]
    public Task EverySourceKind_ArrivesWithItsOwnLegs() =>
        WithSeedAsync(async seeded =>
        {
            // One movement for each kind that is neither a fiş nor hand-typed — today a transfer, a
            // count and a cari entry, tomorrow whatever is added — all under the same source id, on a
            // day nothing else touched. A kind the read forgot would come back as a block with no
            // legs; two kinds sharing an id would swap them.
            var kinds = Enum.GetValues<VaultSourceKind>()
                .Where(k => k is not (VaultSourceKind.Manual or VaultSourceKind.SaleDocument))
                .ToArray();

            var written = new Dictionary<VaultSourceKind, int>();

            await using (var db = fixture.CreateContext())
            {
                var hour = 1;
                var movements = kinds.ToDictionary(
                    kind => kind,
                    kind =>
                    {
                        var at = At(16, hour++);
                        return Move(
                            Header(seeded.VaultId, at, kind, 99),
                            Lira,
                            10m * hour,
                            VaultMovementType.Deposit,
                            at
                        );
                    }
                );
                db.VaultMovements.AddRange(movements.Values);
                await db.SaveChangesAsync();

                foreach (var (kind, movement) in movements)
                    written[kind] = movement.Id;
            }

            var page = await ReadAsync(
                new GetVaultTransactionsQuery
                {
                    VaultId = seeded.VaultId,
                    From = At(16, 0),
                    To = At(16, 0),
                    OrderBy = GetVaultTransactionsQuery.OldestFirst,
                }
            );

            Assert.Equal(kinds, page.Items.Select(t => t.SourceKind));
            Assert.All(
                page.Items,
                t =>
                {
                    Assert.Equal(TransactionNumber.For(t.SourceKind, 99, documentNo: null), t.Number);
                    Assert.Equal($"movement:{written[t.SourceKind]}", Assert.Single(t.Legs).Id);
                }
            );
        });

    [RequiresDockerFact]
    public Task TheBankAccount_ListsTheFislerThatSettledThere() =>
        WithSeedAsync(async seeded =>
        {
            // K was rung on Kasa and settled at the bank: the bank's history lists it once, by its
            // movement there, and does not list it a second time as a fiş rung elsewhere.
            var page = await ReadAsync(new GetVaultTransactionsQuery { VaultId = seeded.BankId });

            Assert.Equal(["K@bank", "A@bank"], Names(seeded, page.Items));

            // Whole here too: the piece on the shelf, the card at this account.
            var k = page.Items.First();
            Assert.Null(k.Legs.Single(l => l.Kind == LegKind.Product).VaultId);
            Assert.Equal(seeded.BankId, k.Legs.Single(l => l.TenderKind == TenderKind.CreditCard).VaultId);
        });

    [RequiresDockerFact]
    public Task ASeller_ReadsOnlyTheDrawersAssignedToThem() =>
        WithSeedAsync(async seeded =>
        {
            // The seller works Kasa, not the bank account its cards settle in.
            await using var context = fixture.CreateContext(seeded.Seller);

            var result = await new GetVaultTransactionsQueryHandler(context, seeded.Seller).Handle(
                new GetVaultTransactionsQuery { VaultId = seeded.BankId },
                CancellationToken.None
            );

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.NotAssigned.Code, result.Error.Code);
        });
}
