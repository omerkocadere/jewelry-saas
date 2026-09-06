# Tek Kâr Modeli — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kasadan çıkan bir fiş satırının maliyeti, dükkânın kendi satış listesi yerine kasanın gerçek alış ortalaması olsun — böylece uygulamada tek bir "kâr" kalsın ve o kâr Muhammet Bey'in modeliyle birebir örtüşsün.

**Architecture:** Fiş açılırken kasanın o anki taşıma değeri bir kez okunur ve fişin bütün çıkan satırları o değere göre maliyetlenir. Dayanağı, çıkan malın ağırlıklı ortalamayı oynatmaması: ortalamayı sadece giren mal değiştirir, dolayısıyla satır sırası sonucu değiştirmez. Kasa Pozisyonu ekranı ikinci bir kâr rakamı göstermeyi bırakır; hesap değişmez, sahibi değişir.

**Tech Stack:** .NET 10 / C# 14 · EF Core · MediatR · xUnit · Angular 22 (standalone, zoneless, signals) · PrimeNG 22 · Tailwind v4 · Vitest · Orval

**Spec:** [`docs/superpowers/specs/2026-09-06-tek-kar-modeli-design.md`](../specs/2026-09-06-tek-kar-modeli-design.md)

## Global Constraints

- **Dal:** `feat/tek-kar-modeli`. **Dönüş noktası:** `checkpoint/kar-modeli-oncesi`. `develop`'a dokunma.
- **Yama yok.** Bir dosyanın şekli yoluna çıkıyorsa dosyayı baştan yaz. Mevcut bir kusuru sarmalayan kod yazma.
- **Mobile-first, 375 px önce.** Her ekran 375×667'de doğrulanır; `scrollWidth === clientWidth` olmalı.
- **`src/angular/src/app/core/api/` elle düzenlenmez.** Orval `clean: true` ile üretir; sözleşme değişince sen yeniden üret.
- **Üç i18n dosyası birlikte:** `tr-TR`, `en-US`, `de-DE`. Dosyalar **CRLF** satır sonlu ve yalnızca *çoğunlukla* sıralı — aileler elle gruplanmış. **Asla `json.dumps` ile yeniden serileştirme;** satır satır düzenle, `os.linesep` koru.
- **Has rakamları üç ondalık**, `MidpointRounding.AwayFromZero`. Ara adımda yuvarlama yok, yalnız kenarda.
- **Tenant kimliği asla istemciden alınmaz** — `ICurrentUser.TenantId`.
- **Sözlük sabit:** `kâr` · `maliyet` · `getirdiği` · `hedef` · `kasaya giriş değeri`. Eşanlamlı bir hatadır.
- Doğrulama kapısı: `dotnet build src/backend/Api` · `dotnet test src/backend/Tests` · `npm run lint` · `npm test` · `npm run build` — hepsi yeşil.

---

### Task 1: Kasanın taşıma değeri — saf aritmetik

Bir kıymetin bir biriminin has cinsinden taşıma değeri, ve **ne zaman cevap verilmeyeceği**. Kural saf fonksiyonda yaşar ve orada test edilir; sorgu ince kalır — `VaultPositionMath` / `VaultPositionReader` ayrımının aynısı.

**Files:**
- Modify: `src/backend/Domain/Vaults/VaultPositionMath.cs`
- Test: `src/backend/Tests/Vaults/VaultCarryingValueTests.cs` (create)

**Interfaces:**
- Consumes: mevcut `VaultPosition` record struct (`Quantity`, `PureGoldCost`, `RealizedPureGold`, `UnsealedMovementCount`)
- Produces: `VaultPositionMath.CarryingUnitCost(VaultPosition replayed, decimal ledgerQuantity) → decimal?`

- [ ] **Step 1: Write the failing tests**

`src/backend/Tests/Vaults/VaultCarryingValueTests.cs`:

```csharp
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// What one unit of a valuable is held at — the figure a fiş measures a payout against.
/// </summary>
/// <remarks>
/// <para>The whole design rests on one property, so it is pinned first:
/// <b>metal leaving does not move the average.</b> That is what lets a fiş cost every outgoing line
/// against the average that stood when it opened, without caring what order its lines are in.</para>
///
/// <para>The two refusals matter as much as the answers. A holding the replay cannot account for in
/// full has no average worth quoting — a cost covering part of the metal divided by all of it is not
/// a rough figure, it is a figure about nothing — and null must never arrive as zero, which would
/// report the metal as acquired for free and turn its whole value into profit the moment it left.</para>
/// </remarks>
public class VaultCarryingValueTests
{
    private static int _nextId;

    private static PositionEntry In(decimal quantity, decimal? cost) =>
        new(
            ++_nextId,
            DateTimeOffset.UnixEpoch.AddMinutes(_nextId),
            VaultMovementType.SaleTender,
            VaultSourceKind.Manual,
            null,
            quantity,
            cost,
            cost
        );

    private static PositionEntry Out(decimal quantity, decimal? fetched) =>
        new(
            ++_nextId,
            DateTimeOffset.UnixEpoch.AddMinutes(_nextId),
            VaultMovementType.SaleItemOut,
            VaultSourceKind.Manual,
            null,
            -quantity,
            null,
            fetched
        );

    [Fact]
    public void TheAverageIsWeightedByQuantity()
    {
        // 20 g in at 0,890 a gram and 10 g in at 0,950: 17,800 + 9,500 over 30 g.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, 9.500m)]);

        Assert.Equal(0.91m, VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 30m));
    }

    [Fact]
    public void MetalLeavingDoesNotMoveTheAverage()
    {
        // The property the whole fiş-time read depends on. 30 g held at 0,910; 15 g leaves at
        // anything at all, and the rest is still held at 0,910.
        var position = VaultPositionMath.Replay(
            VaultPosition.Empty,
            [In(20m, 17.800m), In(10m, 9.500m), Out(15m, 99m)]
        );

        Assert.Equal(0.91m, VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 15m));
    }

    [Fact]
    public void AnUnsealedMovement_LeavesNoAverageAtAll()
    {
        // A movement written during a rate outage carries no figure. The cost below it covers 20 of
        // the 30 grams held, and 17,800 ÷ 30 would quote a bargain nobody struck.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, null)]);

        Assert.Equal(1, position.UnsealedMovementCount);
        Assert.Null(VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 30m));
    }

    [Fact]
    public void AReplayShortOfTheDrawer_LeavesNoAverage()
    {
        // The drawer holds 30 g; the replay accounts for 20. The missing metal predates the ledger
        // and cost something nobody recorded.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        Assert.Null(VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 30m));
    }

    [Fact]
    public void AnEmptyDrawer_HasNothingToAverage()
    {
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), Out(20m, 18m)]);

        Assert.Null(VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 0m));
    }

    [Fact]
    public void CashIsHeldAtARatePerUnitOfItsOwnMoney()
    {
        // 50.000 ₺ in when has stood at 7.153: 6,990 has. One lira is held at 0,0001398 has, and the
        // figure is not rounded on the way out — rounding a per-unit cost to three decimals reports
        // every lira as free.
        var position = VaultPositionMath.Replay(VaultPosition.Empty, [In(50_000m, 6.990m)]);

        Assert.Equal(0.0001398m, VaultPositionMath.CarryingUnitCost(position, ledgerQuantity: 50_000m));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

```powershell
dotnet test src/backend/Tests --filter FullyQualifiedName~VaultCarryingValueTests
```

Expected: derleme hatası — `CarryingUnitCost` yok.

- [ ] **Step 3: Add the function**

`src/backend/Domain/Vaults/VaultPositionMath.cs` içine, `Replay`'in hemen altına:

```csharp
    /// <summary>
    /// What one unit of a valuable is held at, in grams of fine gold — or <c>null</c> when the replay
    /// cannot answer for everything the drawer holds.
    /// </summary>
    /// <param name="replayed">The position <see cref="Replay"/> produced for this valuable.</param>
    /// <param name="ledgerQuantity">
    /// What the drawers actually hold, summed from <c>VaultBalance</c>. The replay is checked against
    /// it rather than trusted over it — the same rule <c>VaultPositionRowDto.IsComplete</c> states.
    /// </param>
    /// <remarks>
    /// <para><b>Null is not zero, and the difference is the whole point.</b> Zero says the metal was
    /// acquired for nothing, which turns its entire value into profit the moment it leaves. Null says
    /// the shop does not know, and a line costed from null is left out of every profit figure and
    /// counted in <c>SaleDocument.UncostedLineCount</c>.</para>
    ///
    /// <para><b>Not rounded.</b> A lira is held at 0,0001398 has and three decimals would report it as
    /// free. The caller multiplies by a quantity first and rounds the product, which is the only
    /// rounding the figure should ever see.</para>
    ///
    /// <para><b>Metal leaving does not move this.</b> <see cref="Replay"/> relieves an outgoing
    /// movement at the average and leaves the average where it was, so every outgoing line of one fiş
    /// may be costed against the figure that stood when the fiş opened, in any order.</para>
    /// </remarks>
    public static decimal? CarryingUnitCost(VaultPosition replayed, decimal ledgerQuantity)
    {
        if (replayed.UnsealedMovementCount > 0)
            return null;

        // The replay must account for everything held. Metal that predates the ledger cost something
        // nobody recorded, and averaging the part that is known over the whole would quote a price the
        // shop never paid.
        if (replayed.Quantity != ledgerQuantity || ledgerQuantity <= 0m)
            return null;

        return replayed.PureGoldCost / ledgerQuantity;
    }
```

- [ ] **Step 4: Run the tests to verify they pass**

```powershell
dotnet test src/backend/Tests --filter FullyQualifiedName~VaultCarryingValueTests
```

Expected: 6/6 PASS.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Domain/Vaults/VaultPositionMath.cs src/backend/Tests/Vaults/VaultCarryingValueTests.cs
git commit -m "feat(vaults): kasanın bir birimi neye mal olduğunu söyler, bilmediğinde susar

Çıkan malın ortalamayı oynatmadığı burada pinlendi — bir fişin bütün
çıkan satırlarını tek ortalamaya göre maliyetlemenin dayanağı bu.
Eksik mühür ya da defterle tutmayan replay cevap üretmez: sıfır,
malın bedavaya geldiğini söylerdi.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 2: Taşıma değerini okuyan servis

`VaultPositionReader`'ın replay'ini fişin ihtiyaç duyduğu kıymetlere daraltır. Yeni aritmetik yok — Task 1'in fonksiyonunu çağırır.

**Files:**
- Create: `src/backend/Application/Vaults/Common/VaultCarryingValues.cs`
- Modify: `src/backend/Application/DependencyInjection.cs:47` (kayıt satırının yanına)

**Interfaces:**
- Consumes: `VaultPositionMath.CarryingUnitCost` (Task 1) · `VaultPositionReader.Unsettled(movements, anchors)` (mevcut, `internal static`)
- Produces: `VaultCarryingValues.ReadAsync(IReadOnlyCollection<ValuableRef> assets, CancellationToken) → Task<IReadOnlyDictionary<ValuableRef, decimal>>`

- [ ] **Step 1: Write the reader**

`src/backend/Application/Vaults/Common/VaultCarryingValues.cs`:

```csharp
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// What the named valuables are held at right now, so a fiş can measure a payout against it.
/// </summary>
/// <remarks>
/// <para><b>The narrow twin of <see cref="VaultPositionReader"/>.</b> That one answers for everything
/// the shop holds and is read by a screen; this one answers for the handful of valuables on one fiş
/// and is read inside a sale. Same anchor, same replay, same completeness rule — the arithmetic is
/// <c>VaultPositionMath</c>'s in both cases, so the fiş and the position screen can never quote
/// different costs for the same metal.</para>
///
/// <para><b>Across every drawer.</b> Cost belongs to the shop, quantity to a çekmece; see
/// <see cref="VaultCostBasis"/> for why a per-drawer basis would book profit on carrying gold from
/// the depo to the counter.</para>
///
/// <para><b>A valuable the replay cannot answer for in full is simply absent from the result.</b>
/// Not zero, not an entry with a null — the caller asks the dictionary and gets nothing, and a line
/// costed from nothing is left out of every profit figure and counted as uncosted.</para>
/// </remarks>
internal sealed class VaultCarryingValues(IApplicationDbContext context)
{
    /// <returns>
    /// Per-unit carrying cost in grams of fine gold, keyed by valuable. Unrounded — a lira is held at
    /// 0,0001398 has and three decimals would report it as free.
    /// </returns>
    public async Task<IReadOnlyDictionary<ValuableRef, decimal>> ReadAsync(
        IReadOnlyCollection<ValuableRef> assets,
        CancellationToken cancellationToken
    )
    {
        if (assets.Count == 0)
            return new Dictionary<ValuableRef, decimal>();

        var keys = assets.Select(a => a.AssetKey).ToHashSet();

        // Closed drawers included: a drawer is closed rather than emptied, and what it still holds is
        // still the shop's.
        var vaultIds = await context.Vaults.AsNoTracking().Select(v => v.Id).ToListAsync(cancellationToken);

        var ledger = await LedgerAsync(vaultIds, keys, cancellationToken);
        var anchors = await AnchorsAsync(keys, cancellationToken);
        var movements = await MovementsAsync(vaultIds, keys, cancellationToken);

        var byAsset = movements.ToLookup(m => m.Asset, m => m.Entry);
        var result = new Dictionary<ValuableRef, decimal>();

        foreach (var asset in assets)
        {
            var anchor = anchors.GetValueOrDefault(asset);

            var opening = anchor is null
                ? VaultPosition.Empty
                : new VaultPosition(anchor.Quantity, anchor.PureGoldCost, anchor.RealizedPureGold, 0);

            // Written after the anchor, in the ledger's own order — see
            // VaultCostBasis.SettledThroughMovementId for why this is not a date comparison.
            var replayed = VaultPositionMath.Replay(
                opening,
                byAsset[asset].Where(e => anchor is null || e.Id > anchor.SettledThroughMovementId)
            );

            if (VaultPositionMath.CarryingUnitCost(replayed, ledger.GetValueOrDefault(asset)) is { } unit)
                result[asset] = unit;
        }

        return result;
    }

    /// <summary>What the drawers hold of these valuables, summed across them.</summary>
    /// <remarks>
    /// Filtered on <c>AssetKey</c> rather than on the four columns: the key is a stored, indexed
    /// column and a four-way OR across a handful of assets is a query plan nobody wants to read.
    /// </remarks>
    private async Task<Dictionary<ValuableRef, decimal>> LedgerAsync(
        List<int> vaultIds,
        HashSet<string> keys,
        CancellationToken cancellationToken
    )
    {
        var rows = await context
            .VaultBalances.AsNoTracking()
            .Where(b => vaultIds.Contains(b.VaultId) && keys.Contains(b.AssetKey))
            .GroupBy(b => new
            {
                b.Kind,
                b.Currency,
                b.Purity,
                b.GoldCoinId,
            })
            .Select(g => new
            {
                g.Key.Kind,
                g.Key.Currency,
                g.Key.Purity,
                g.Key.GoldCoinId,
                Quantity = g.Sum(b => b.Quantity),
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            r => ValuableRef.From(r.Kind, r.Currency, r.Purity, r.GoldCoinId),
            r => r.Quantity
        );
    }

    /// <summary>The newest anchor per valuable, picked in memory over a handful of rows.</summary>
    private async Task<Dictionary<ValuableRef, VaultCostBasis>> AnchorsAsync(
        HashSet<string> keys,
        CancellationToken cancellationToken
    )
    {
        var anchors = await context
            .VaultCostBases.AsNoTracking()
            .Where(a => keys.Contains(a.AssetKey))
            .ToListAsync(cancellationToken);

        return anchors
            .GroupBy(a => a.Asset)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(a => a.EffectiveAt).ThenByDescending(a => a.Id).First()
            );
    }

    /// <summary>Every movement of these valuables that no anchor has settled yet.</summary>
    private async Task<List<AssetEntry>> MovementsAsync(
        List<int> vaultIds,
        HashSet<string> keys,
        CancellationToken cancellationToken
    )
    {
        var rows = await VaultPositionReader
            .Unsettled(
                context.VaultMovements.AsNoTracking().Where(m => vaultIds.Contains(m.VaultId) && keys.Contains(m.AssetKey)),
                context.VaultCostBases
            )
            .Select(m => new
            {
                m.Id,
                m.OccurredAt,
                m.MovementType,
                m.SourceKind,
                m.SourceId,
                m.Quantity,
                m.CostBasisPureGold,
                m.PureGoldValue,
                m.Kind,
                m.Currency,
                m.Purity,
                m.GoldCoinId,
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(m => new AssetEntry(
                ValuableRef.From(m.Kind, m.Currency, m.Purity, m.GoldCoinId),
                new PositionEntry(
                    m.Id,
                    m.OccurredAt,
                    m.MovementType,
                    m.SourceKind,
                    m.SourceId,
                    m.Quantity,
                    m.CostBasisPureGold,
                    m.PureGoldValue
                )
            )),
        ];
    }

    private sealed record AssetEntry(ValuableRef Asset, PositionEntry Entry);
}
```

- [ ] **Step 2: Check that `AssetKey` is a stored column on both entities**

```powershell
Select-String -Path src/backend/Infrastructure/Data/Configurations/VaultBalanceConfiguration.cs,src/backend/Infrastructure/Data/Configurations/VaultMovementConfiguration.cs,src/backend/Infrastructure/Data/Configurations/VaultCostBasisConfiguration.cs -Pattern "AssetKey"
```

Eğer `AssetKey` **hesaplanan ve EF-ignore edilmiş** bir property ise (`ValuableRef.AssetKey` üzerinden), yukarıdaki üç `keys.Contains(...)` filtresi SQL'e çevrilemez ve sessizce belleğe düşer. O durumda üç filtreyi de dört sütun üzerinden yaz:

```csharp
.Where(b => vaultIds.Contains(b.VaultId)
    && refs.Any(r => r.Kind == b.Kind && r.Currency == b.Currency
                  && r.Purity == b.Purity && r.GoldCoinId == b.GoldCoinId))
```

`refs`, `assets`'ten kurulan anonim dörtlü listesi olur. **Hangisini kullandığını commit mesajında yaz.**

- [ ] **Step 3: Register it**

`src/backend/Application/DependencyInjection.cs`, `VaultPositionReader` kaydının hemen altına:

```csharp
        services.AddScoped<Vaults.Common.VaultCarryingValues>();
```

- [ ] **Step 4: Build**

```powershell
dotnet build src/backend/Api
```

Expected: sıfır hata.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/Vaults/Common/VaultCarryingValues.cs src/backend/Application/DependencyInjection.cs
git commit -m "feat(vaults): fişin ihtiyaç duyduğu kıymetler için taşıma değeri okuyucusu

VaultPositionReader'ın dar ikizi: aynı çıpa, aynı replay, aynı
eksiksizlik kuralı. Aritmetik iki tarafta da VaultPositionMath'in,
o yüzden fiş ile pozisyon ekranı aynı metale iki farklı maliyet
söyleyemez.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 3: Fişin maliyeti kasadan gelir

`LineCosting.FromStandard` gider, `FromVault` gelir. Eski davranışı pinleyen üç test kasten değişir; Muhammet Bey'in senaryolarını pinleyen testler **değişmez ve yeşil kalır** — asıl kanıt odur.

**Files:**
- Modify: `src/backend/Domain/Sales/SaleProfit.cs`
- Test: `src/backend/Tests/Sales/SaleProfitTests.cs:234-317`

**Interfaces:**
- Produces: `LineCosting.FromVault(decimal? pureGoldRate, decimal? unitCarryingCost, decimal quantity) → LineCosting`
- Removes: `LineCosting.FromStandard` — çağıran tek yer Task 5'te güncellenir

- [ ] **Step 1: Rewrite the three tests that pin the old behaviour**

`src/backend/Tests/Sales/SaleProfitTests.cs` — `ADrawerLineSoldAboveTheShopsOwnQuote_EarnsTheDifference` (234), `CashPaidOut` yardımcısı + `CashPaidOutForScrap_IsMeantToFetchExactlyWhatItCost` (268) ve `ADrawerLineSoldAboveItsQuote_IsThatMuchAheadOfTheLabels` (288) yerine:

```csharp
    [Fact]
    public void ADrawerLineIsMeasuredAgainstWhatTheDrawerPaid()
    {
        // Two çeyrek the drawer holds at 1,550 has apiece, sold at 11.000 each. What the shop's own
        // board would have asked for them does not enter this: a gain is what a sale fetched over what
        // the metal cost, and the board is a plan rather than a cost.
        var coins = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2m, price: 11_000m),
            pureGoldGrams: 3.213328m,
            LineCosting.FromVault(HasRate, unitCarryingCost: 1.550m, quantity: 2m)
        );

        Assert.Equal(22_000m, coins.LineTotal);

        // Held at 2 × 1,550 = 3,100; realised 22.000 ÷ 7.000 = 3,143.
        Assert.Equal(3.100m, coins.CostPureGoldGrams);
        Assert.Equal(3.143m, coins.RealizedPureGoldGrams);
        Assert.Equal(0.043m, coins.ProfitPureGoldGrams);

        // No target: the drawer bought this, it was never labelled.
        Assert.Null(coins.TargetPureGoldGrams);
    }

    /// <summary>
    /// The lira a hurda alımı counts out, held at the rate the drawer took it in at.
    /// </summary>
    /// <remarks>
    /// 0,0001398 has a lira is 50.000 ₺ taken in when has stood at 7.153 — the shop's money bought
    /// more metal then than it does now, and spending it books the difference.
    /// </remarks>
    private static SaleDocumentItem CashPaidOut(decimal amount, decimal unitCarryingCost) =>
        SaleDocumentItem.ForValuable(
            ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, null, null),
            LinePricing.Of(PriceBasis.PerUnit, quantity: amount, price: 1m),
            pureGoldGrams: 0m,
            LineCosting.FromVault(HasRate, unitCarryingCost, amount)
        );

    [Fact]
    public void CashPaidOutEarnsWhatTheRateDidWhileTheShopHeldIt()
    {
        // 50.000 ₺ that came in at 7.153 a gram, paid out on a day has stands at 7.000.
        var cash = CashPaidOut(50_000m, unitCarryingCost: 0.0001398m);

        // Held at 50.000 × 0,0001398 = 6,990; worth 50.000 ÷ 7.000 = 7,143 today.
        Assert.Equal(6.990m, cash.CostPureGoldGrams);
        Assert.Equal(7.143m, cash.RealizedPureGoldGrams);
        Assert.Equal(0.153m, cash.ProfitPureGoldGrams);

        // Money the shop bought at no label, so nothing to fall short of.
        Assert.Null(cash.TargetPureGoldGrams);
    }

    [Fact]
    public void CashPaidOutAfterGoldRose_BooksALoss()
    {
        // The mirror. The same lira came in at 6.800 and buys less metal now.
        var cash = CashPaidOut(50_000m, unitCarryingCost: 0.000147m);

        Assert.Equal(7.350m, cash.CostPureGoldGrams);
        Assert.Equal(7.143m, cash.RealizedPureGoldGrams);
        Assert.Equal(-0.207m, cash.ProfitPureGoldGrams);
    }

    [Fact]
    public void ADrawerLineWithNoCarryingValue_IsCountedRatherThanZeroed()
    {
        // The drawer holds metal the replay cannot account for. Null, never zero: zero would report
        // the whole 22.000 ₺ as profit.
        var coins = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2m, price: 11_000m),
            pureGoldGrams: 3.213328m,
            LineCosting.FromVault(HasRate, unitCarryingCost: null, quantity: 2m)
        );

        Assert.Null(coins.CostPureGoldGrams);
        Assert.Null(coins.ProfitPureGoldGrams);
        Assert.Equal(3.143m, coins.RealizedPureGoldGrams);

        var totals = SaleProfitTotals.Of(HasRate, [coins], []);
        Assert.Equal(1, totals.UncostedLineCount);
    }
```

`ADayOfOneSaleAndOnePurchase_IsMeasuredAgainstTheRingsLabelAlone` (304) çağrısını da güncelle: `CashPaidOut(60_000m)` → `CashPaidOut(60_000m, unitCarryingCost: 60_000m > 0 ? 8.571m / 60_000m : 0m)` yerine sabit yaz — `CashPaidOut(60_000m, unitCarryingCost: 0.00014285m)`. Beklenen değerler Task 4'te düzeltilecek; şimdilik bu test **kırmızı kalabilir** ve Task 4'ün kapısıdır.

- [ ] **Step 2: Run to verify they fail**

```powershell
dotnet test src/backend/Tests --filter FullyQualifiedName~SaleProfitTests
```

Expected: derleme hatası — `LineCosting.FromVault` yok.

- [ ] **Step 3: Replace `FromStandard` with `FromVault`**

`src/backend/Domain/Sales/SaleProfit.cs` — `LineCosting` içindeki `FromStandard` metodunu **tamamen** şununla değiştir:

```csharp
    /// <summary>A line off the drawer, measured against what the drawer paid for it.</summary>
    /// <param name="unitCarryingCost">
    /// What one unit is held at, in grams of fine gold — <c>VaultPositionMath.CarryingUnitCost</c>.
    /// <c>null</c> when the drawer cannot account for the whole holding, which leaves the line
    /// uncosted rather than free.
    /// </param>
    /// <remarks>
    /// <para><b>What the shop's own board would have asked is not a cost.</b> It used to be the basis
    /// here, and it made a real gain disappear: scrap taken in at 890 milyem and sold at the board's
    /// 916 earned 0,026 a gram, and measuring the sale against the board reported nothing. The board
    /// is a plan. A gain is what a sale fetched over what the metal cost.</para>
    ///
    /// <para><b>No <see cref="Target"/>.</b> The drawer bought this; it was never labelled, and a
    /// target invented for it would put an unearned plan into <c>TargetVariance</c>.</para>
    ///
    /// <para>Rounded once, on the product — the per-unit figure is deliberately unrounded (a lira is
    /// held at 0,0001398 has) and rounding it first would report money as free.</para>
    /// </remarks>
    public static LineCosting FromVault(decimal? pureGoldRate, decimal? unitCarryingCost, decimal quantity) =>
        new(
            pureGoldRate,
            unitCarryingCost is { } unit ? ValuationMath.Round(unit * quantity) : null,
            Target: null
        );
```

`ValuationMath.Round` yoksa `Math.Round(unit * quantity, 3, MidpointRounding.AwayFromZero)` yaz ve `SaleProfitMath` içine `internal static decimal Round(decimal v)` olarak koy — üç ondalığın ikinci bir yazılışı olmasın.

- [ ] **Step 4: Run the tests**

```powershell
dotnet test src/backend/Tests --filter FullyQualifiedName~SaleProfitTests
```

Expected: `ADayOfOneSaleAndOnePurchase_...` dışında hepsi PASS. **Muhammet Bey'in senaryolarını pinleyen testler yeşil olmalı** — `AllCashFis_EarnsExactlyWhatTheRingEarned`, `HowItWasPaidDoesNotMoveWhatTheSaleEarned`, `ScrapTakenBelowTheShopsOwnMilyem_EarnsItsOwnProfit`. Biri kırmızıysa **dur**: değişiklik onun modelini bozmuş demektir.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Domain/Sales/SaleProfit.cs src/backend/Tests/Sales/SaleProfitTests.cs
git commit -m "feat(sales): kasadan çıkan satır, kasanın ödediğine göre ölçülür

Maliyet olarak dükkânın kendi satış listesi kullanılıyordu. Liste bir
plandır; kazanç, satışın malın maliyetinin üstüne koyduğudur. 890'dan
alınıp 916'dan satılan hurda gramda 0,026 kazandırıyor ve listeye göre
ölçülünce sıfır okunuyordu.

Muhammet Bey'in iki senaryosunu pinleyen testler değişmedi ve yeşil.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 4: Hedef sapması etiketsiz satırdan arınır

`Cost` artık kotasyon değil, o yüzden etiketi olmayan bir satırın kârı `TargetVariance`'a sızıyor. Ayrımı taşıyan tek bir sütun ekleniyor.

**Files:**
- Modify: `src/backend/Domain/Sales/SaleProfit.cs` (`SaleProfitTotals`)
- Modify: `src/backend/Domain/Sales/SaleDocument.cs:96-154, 234-242`
- Modify: `src/backend/Infrastructure/Data/Configurations/SaleDocumentConfiguration.cs`
- Create: migration `AddDrawerProfitToSaleDocument`
- Test: `src/backend/Tests/Sales/SaleProfitTests.cs`

**Interfaces:**
- Consumes: `LineCosting.FromVault` (Task 3)
- Produces: `SaleProfitTotals.DrawerProfit` · `SaleDocument.DrawerProfitPureGold`

- [ ] **Step 1: Write the failing tests**

`SaleProfitTests.cs` sonuna ekle, ve `ADayOfOneSaleAndOnePurchase_...`'i şununla değiştir:

```csharp
    [Fact]
    public void DrawerProfitIsExcludedFromTheTargetVariance()
    {
        // A labelled ring and an unlabelled payout on one fiş. The ring fell 0,067 short of its label;
        // the cash earned 0,153 on a rate that moved while the shop held it. The two must not cancel:
        // the shop discounted a ring and separately profited from timing, and a variance that netted
        // them would report a discount as a win.
        var totals = SaleProfitTotals.Of(
            HasRate,
            [RingSoldFor(12_000m), CashPaidOut(50_000m, unitCarryingCost: 0.0001398m)],
            []
        );

        Assert.Equal(0.153m, totals.DrawerProfit);
        Assert.Equal(0.344m + 0.153m, totals.ItemProfit);

        // The ring alone is measured against the ring's label: 0,344 made against 0,411 planned.
        Assert.Equal(-0.067m, totals.TargetVariance);
    }

    [Fact]
    public void TheThreeSourcesAddUpToTheTotal()
    {
        // Muhammet Bey's three letters: AS from the shelf, what the drawer paid out, HG from taking
        // metal in. Nothing else earns, and nothing is counted twice.
        var totals = SaleProfitTotals.Of(
            HasRate,
            [RingSoldFor(12_000m), CashPaidOut(50_000m, unitCarryingCost: 0.0001398m)],
            [ScrapTakenFor(10_000m)]
        );

        var labelled = totals.ItemProfit - totals.DrawerProfit;

        Assert.Equal(0.344m, labelled);
        Assert.Equal(labelled + totals.DrawerProfit + totals.TenderProfit, totals.TotalProfit);
    }
```

`ScrapTakenFor` mevcut dosyada `ScrapTakenBelowTheShopsOwnMilyem_EarnsItsOwnProfit` içinde inline kuruluyorsa, oradaki gövdeyi aynı adla bir `private static SaleDocumentTender ScrapTakenFor(decimal amount)` yardımcısına çıkar ve testi ona bağla — iki yerde iki kopya kurma.

- [ ] **Step 2: Run to verify they fail**

```powershell
dotnet test src/backend/Tests --filter FullyQualifiedName~SaleProfitTests
```

Expected: derleme hatası — `DrawerProfit` yok.

- [ ] **Step 3: Add `DrawerProfit` to the fold**

`SaleProfit.cs` — `SaleProfitTotals` kaydına parametre ekle (`ItemProfit`'in hemen ardına, sıra sözleşmedir):

```csharp
public readonly record struct SaleProfitTotals(
    decimal? PureGoldRate,
    decimal Cost,
    decimal Target,
    decimal Realized,
    decimal ItemProfit,
    decimal DrawerProfit,
    decimal TenderProfit,
    short UncostedLineCount
)
```

XML yorumuna ekle:

```csharp
/// <param name="DrawerProfit">
/// The part of <paramref name="ItemProfit"/> that came off the drawer rather than the shelf — a
/// payout of cash the rate moved under, a çeyrek sold above what it was held at.
/// <b>Carried so the variance can exclude it.</b> A drawer line was never labelled, so it planned
/// nothing to fall short of; folded into <see cref="TargetVariance"/> it reported a discounted ring
/// as beating its price list.
/// </param>
```

`Of` içine:

```csharp
            ItemProfit: items.Sum(i => i.ProfitPureGoldGrams ?? 0m),
            DrawerProfit: items.Where(i => i.ProductId is null).Sum(i => i.ProfitPureGoldGrams ?? 0m),
```

ve `TargetVariance`'ı düzelt:

```csharp
    /// <summary>
    /// What the fiş's <b>labelled</b> lines made against what their labels planned:
    /// <c>(ItemProfit − DrawerProfit) − (Target − Cost)</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>Drawer lines are out of both terms, and that is what keeps the figure readable.</b>
    /// They carry no label, so they plan nothing; <c>Target − Cost</c> already excludes them because
    /// the fold reads a drawer line's cost in place of its absent target. Leaving them in the profit
    /// term alone made the two sides cover different lines, and a fiş that discounted a ring by 0,067
    /// while earning 0,153 on a payout read as 0,086 ahead of a price list it had missed.</para>
    ///
    /// <para><b>Signed the way every other figure in the app is signed</b> — negative is worse, and
    /// the screens colour it by that one rule.</para>
    /// </remarks>
    public decimal TargetVariance => SaleProfitMath.TargetVariance(Cost, Target, ItemProfit - DrawerProfit);
```

- [ ] **Step 4: Store it on the document**

`SaleDocument.cs`, `TenderProfitPureGold`'un hemen üstüne:

```csharp
    /// <summary>
    /// The part of <see cref="ItemProfitPureGold"/> that came off the drawer rather than the shelf.
    /// </summary>
    /// <remarks>
    /// <b>Stored rather than re-derived</b>, for the reason <see cref="CostPureGold"/> is: the profit
    /// report sums it in SQL to read the target variance over a period, and a per-line predicate
    /// written there would need the lines joined back in.
    /// </remarks>
    public decimal DrawerProfitPureGold { get; private set; }
```

`Create` içindeki atama bloğuna (`ItemProfitPureGold = profit.ItemProfit,`'in altına):

```csharp
            DrawerProfitPureGold = profit.DrawerProfit,
```

`SaleDocumentConfiguration.cs` içinde `ItemProfitPureGold`'un precision satırının yanına aynı precision'ı ver (mevcut satırı okuyup birebir eşle — büyük ihtimalle `HasPrecision(18, 3)`).

- [ ] **Step 5: Add the migration and update the database**

```powershell
dotnet ef migrations add AddDrawerProfitToSaleDocument --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api
```

Üretilen migration'ı aç ve **tek bir `AddColumn` olduğunu doğrula**, varsayılan `0m`. Başka bir tablo geliyorsa dur — model başka bir sebeple sürüklenmiş demektir.

- [ ] **Step 6: Run the tests**

```powershell
dotnet test src/backend/Tests
```

Expected: tamamı yeşil.

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "feat(sales): hedef sapması etiketi olmayan satırdan arınır

Kasadan çıkan satırın maliyeti kotasyon olmaktan çıkınca kârı hedef
sapmasına sızıyordu: yüzüğü 0,067 iskontolu satan bir fiş, aynı fişte
nakitten 0,153 kazandığı için fiyat listesini geçmiş görünüyordu.
DrawerProfit ayrımı taşır; ItemProfit, Cost ve Target anlamlarını korur.

Bedava geleni: Gün Sonu artık kârı AS / HG / kasa diye ayırabiliyor.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 5: Fiş komutu taşıma değerini okur

**Files:**
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs:605-635, 772-790`

**Interfaces:**
- Consumes: `VaultCarryingValues.ReadAsync` (Task 2) · `LineCosting.FromVault` (Task 3)

- [ ] **Step 1: Inject the reader**

Handler'ın primary constructor parametre listesine `VaultCarryingValues carryingValues` ekle (mevcut `VaultPosting vaultPosting`'in yanına).

- [ ] **Step 2: Read the carrying values once, before the lines are built**

`BuildItemsAsync`'in en başına — döngüden **önce**:

```csharp
        // Read once for the whole fiş, and this is correct rather than merely cheap: metal leaving
        // does not move the average (VaultPositionMath.Replay relieves at it and leaves it where it
        // was), so every outgoing line may be measured against the figure that stood when the fiş
        // opened, in any order. A fiş is one moment — its lines already share one sealed has rate,
        // and they share one average for the same reason.
        var drawerAssets = request
            .Items.Where(i => i.ProductId is null)
            .Select(i => i.Asset)
            .Where(a => a is { } asset && asset.IsValid())
            .Select(a => a!.Value)
            .Distinct()
            .ToList();

        var carrying = await carryingValues.ReadAsync(drawerAssets, cancellationToken);
```

`request.Items[].Asset`'in gerçek tipi `ValuableRef?` değilse (örneğin `ValuableRefDto`), yukarıdaki `Select`'i o tipe uyarla — dosyanın kendi `input.Asset is not { } asset` kalıbını taklit et.

- [ ] **Step 3: Cost the drawer line from the drawer**

Aynı dosyada, `var standard = await StandardValueAsync(asset, input.Quantity, ValuationSide.Sell, ...)` çağrısı **kalır** — `PriceLines`'ın sarı çizgisi ve satır altındaki "standart satış değeri" ondan geliyor. Yalnız `LineCosting` satırını değiştir:

```csharp
                    SaleDocumentItem.ForValuable(
                        asset,
                        input.Pricing,
                        pureGold,
                        // What the drawer paid, not what the board would have asked. The board stays
                        // as the yellow line in PriceLines below and as the figure printed under the
                        // row; it is a plan, and a plan is not a cost.
                        LineCosting.FromVault(
                            pureGoldRate,
                            carrying.TryGetValue(asset, out var unit) ? unit : null,
                            input.Quantity
                        ),
                        input.Description?.Trim()
                    ),
```

- [ ] **Step 4: Build and run the whole suite**

```powershell
dotnet build src/backend/Api
dotnet test src/backend/Tests
```

Expected: sıfır hata, tamamı yeşil.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs
git commit -m "feat(sales): fiş, kasadan çıkan satırın maliyetini kasadan sorar

Taşıma değeri fiş başına bir kez okunur. Doğru olmasının sebebi ucuz
olması değil: çıkan mal ortalamayı oynatmaz, o yüzden bütün çıkan
satırlar fişin açıldığı andaki ortalamaya göre ölçülebilir. Fiş tek
andır — satırları zaten tek has kurunu paylaşıyor.

Dükkânın satış listesi duruyor: PriceLines'ın sarı çizgisi ve satır
altındaki standart değer. Artık maliyet değil.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 6: Kasa Pozisyonu kâr göstermeyi bırakır

**Files:**
- Modify: `src/backend/Application/Vaults/Common/VaultPositionDtos.cs`
- Modify: `src/backend/Application/Vaults/GetVaultPosition/GetVaultPositionQuery.cs`

- [ ] **Step 1: Drop the realised figures from both DTOs**

`VaultPositionRowDto`'dan `decimal RealizedPureGold` parametresini ve `<param name="RealizedPureGold">` yorumunu sil.
`VaultPositionTotalsDto`'dan `decimal RealizedPureGold` parametresini sil.

`VaultPositionTotalsDto.UnrealizedPureGold`'un `<summary>`'sini yeniden yaz:

```csharp
    /// <summary>
    /// What the holding is worth today against what it was taken in at — <b>a valuation, not a gain.</b>
    /// </summary>
    /// <remarks>
    /// <para><b>The shop's earnings are not on this screen and must not be named here.</b> A fiş books
    /// what it earned, line by line, and the day's total is the sum of those; a second figure with the
    /// word kâr on it, computed a different way, is how a jeweler ends up with two answers to one
    /// question. This one says what is held and what it stands at.</para>
    ///
    /// <para><c>null</c> while any row below is unreadable — see
    /// <see cref="VaultPositionRowDto.UnrealizedPureGold"/>. A total assembled from rows that cannot
    /// be trusted is the same lie, only harder to trace.</para>
    /// </remarks>
```

- [ ] **Step 2: Fix the query that fills them**

`GetVaultPositionQuery.cs` içinde `RealizedPureGold`'u besleyen iki atamayı sil. Derleyici geri kalanı gösterecek; `VaultPosition.RealizedPureGold` **kalır** — `ResetCostBasis` onu okuyor.

- [ ] **Step 3: Build and test**

```powershell
dotnet build src/backend/Api
dotnet test src/backend/Tests
```

Expected: sıfır hata. `VaultPositionCompletenessTests` içinde `RealizedPureGold` bekleyen bir assert varsa, DTO yerine `VaultPosition`'ı doğrulayacak şekilde güncelle — kural silinmedi, ekrandan çıktı.

- [ ] **Step 4: Commit**

```bash
git add src/backend/Application/Vaults/
git commit -m "refactor(vaults): kasa pozisyonu ikinci bir kâr rakamı yayınlamaz

Kâr fişin işi. Kasanın işi ne var, kaça girdi, bugün ne eder.
VaultPosition.RealizedPureGold duruyor — giriş değeri sıfırlaması onu
okuyor; ekrandan çıkan, kâr diye adlandırılan ikinci cevaptı.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 7: Hurda alım kârı sıralaması

Muhammet Bey'in raporlama listesindeki *"Hurda alımlarından oluşan HAS kârı"* maddesinin karşılığı. Bugün yalnız toplam var.

**Files:**
- Modify: `src/backend/Application/Reports/Common/ProfitReportDtos.cs` (dosya adını `ProfitRankRowDto`'yu arayarak bul)
- Modify: `src/backend/Application/Reports/GetProfitReport/GetProfitReportQuery.cs`

**Interfaces:**
- Produces: `ProfitTenderRowDto(ValuableRefDto Asset, int Count, decimal Profit)` · `ProfitReportDto.ByTender`

- [ ] **Step 1: Add the DTO**

`ProfitRankRowDto`'nun yanına:

```csharp
/// <summary>What taking one kind of valuable in earned over the period.</summary>
/// <remarks>
/// <b>Its own shape rather than <see cref="ProfitRankRowDto"/>.</b> That one is keyed by an <c>int</c>
/// and a valuable has no integer identity — a 22K hurda is four columns. The label is left to the
/// client for the reason <c>ByStore</c> leaves its own: <c>ValuableNamer</c> is already there, and a
/// name resolved on the server is a second copy that goes stale.
/// </remarks>
public sealed record ProfitTenderRowDto(ValuableRefDto Asset, int Count, decimal Profit);
```

`ProfitReportDto`'ya `IReadOnlyList<ProfitTenderRowDto> ByTender` parametresini ekle (`ByStore`'un ardına).

- [ ] **Step 2: Add the grouping**

`GetProfitReportQuery.cs`, `ByStoreAsync`'in altına:

```csharp
    /// <remarks>
    /// Grouped on the four ledger columns rather than on <c>AssetKey</c>, so the client gets the same
    /// shape it names everything else by. Only lines that earned something are counted — a par-money
    /// tender settles the fiş and takes no position, and a list padded with rows of nought would bury
    /// the hurda that is the question being asked.
    /// </remarks>
    private static async Task<IReadOnlyList<ProfitTenderRowDto>> ByTenderAsync(
        IQueryable<SaleDocument> documents,
        CancellationToken cancellationToken
    )
    {
        var rows = await documents
            .SelectMany(d => d.Tenders)
            .Where(t => t.ProfitPureGoldGrams != null && t.ProfitPureGoldGrams != 0m)
            .GroupBy(t => new
            {
                t.Kind,
                t.Currency,
                t.Purity,
                t.GoldCoinId,
            })
            .Select(g => new
            {
                g.Key.Kind,
                g.Key.Currency,
                g.Key.Purity,
                g.Key.GoldCoinId,
                Count = g.Count(),
                Profit = g.Sum(t => t.ProfitPureGoldGrams ?? 0m),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new ProfitTenderRowDto(
                    ValuableRef.From(r.Kind, r.Currency, r.Purity, r.GoldCoinId).ToDto(),
                    r.Count,
                    r.Profit
                ))
                .OrderByDescending(r => r.Profit),
        ];
    }
```

`ValuableRef.ToDto()` yoksa, `ValuableRefDto`'nun mevcut kurucusunu kullan — `VaultPositionRowDto`'yu dolduran koddaki kalıbı taklit et.

Handler gövdesinde diğer `await ...Async(...)` çağrılarının yanına ekle ve `ProfitReportDto`'ya geçir.

- [ ] **Step 3: Build**

```powershell
dotnet build src/backend/Api
dotnet test src/backend/Tests
```

- [ ] **Step 4: Commit**

```bash
git add src/backend/Application/Reports/
git commit -m "feat(reports): hurda alım kârı hangi kıymetten geldiğini söyler

Muhammet Bey'in raporlama listesindeki madde: hurda alımlarından oluşan
HAS kârı. Toplamı vardı, kırılımı yoktu.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 8: Sözleşme kapısı — Orval

Hiçbir frontend dosyası yayınlanmamış bir sözleşmeye karşı yazılmasın.

- [ ] **Step 1: Start the backend (terminal 1, background)**

```powershell
cd src/backend/Api; dotnet run
```

`Now listening on: http://localhost:5122` çıkana kadar bekle.

- [ ] **Step 2: Regenerate (terminal 2)**

```powershell
cd src/angular; npm run api
```

- [ ] **Step 3: Stop the backend and inspect the diff**

Backend'i durdur (arka plan görevini kapat — çalışırken `dotnet build` MSB3021 verir).

```bash
git diff --stat src/angular/src/app/core/api/
```

Beklenen: `VaultPositionRowDto` / `VaultPositionTotalsDto` `realizedPureGold` kaybetti · `SaleDocumentDto` `drawerProfitPureGold` kazandı · `ProfitReportDto` `byTender` kazandı · `ProfitTenderRowDto` yeni. Başka bir şey değiştiyse **dur ve incele**.

- [ ] **Step 4: Commit**

```bash
git add src/angular/src/app/core/api/
git commit -m "chore(api): istemci yeniden üretildi — tek kâr modeli sözleşmesi

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 9: Fiş satırı merdiveni

Kasadan çıkan nakdin taşıma değeri var; veren taraftaki par para koruması kalkar. Alan taraf dokunulmaz — par para tahsilatı kâr üretmez, bu Muhammet Bey'in `NG = 0,0000` kuralı.

**Files:**
- Modify: `src/angular/src/app/features/pos/shared/movement-rows.ts:250-295`
- Test: `src/angular/src/app/features/pos/shared/movement-rows.spec.ts`

- [ ] **Step 1: Write the failing tests**

`movement-rows.spec.ts` içindeki `describe('the ladder on what the shop gave')` bloğunda, par-para testini şununla değiştir ve ikisini ekle:

```ts
  it('gives a par-money payout its ladder, because the drawer paid for that money too', () => {
    const rows = toMovementRows(
      saleWith({
        items: [
          item({
            asset: { assetKey: 'Cash:TRY', kind: 'Cash', currency: 'TRY' },
            lineTotal: 50_000,
            costPureGoldGrams: 6.99,
            realizedPureGoldGrams: 7.143,
            profitPureGoldGrams: 0.153,
          }),
        ],
      }),
      'out',
      context,
    );

    // Two rungs and no target: what the drawer held it at, and what it is worth going out. The old
    // guard returned none of them on the reasoning that money has no rate against itself — true of
    // its face value and false of its cost, which is in has and moves with nothing but the drawer.
    expect(rows[0].basis.map((b) => b.label)).toEqual(['Maliyet', 'Getirdiği']);
    expect(rows[0].profit).toBe(0.153);
  });

  it('uses the cost word on a drawer line, because it is now a cost', () => {
    const rows = toMovementRows(
      saleWith({
        items: [
          item({
            asset: { assetKey: 'GoldCoin:3', kind: 'GoldCoin', goldCoinId: 3 },
            lineTotal: 22_000,
            costPureGoldGrams: 3.1,
            realizedPureGoldGrams: 3.143,
            profitPureGoldGrams: 0.043,
          }),
        ],
      }),
      'out',
      context,
    );

    expect(rows[0].basis[0].label).toBe('Maliyet');
  });

  it('still shows a product line its target between the two', () => {
    const rows = toMovementRows(
      saleWith({
        items: [
          item({
            productId: 1,
            productCode: 'YZK-00001',
            lineTotal: 12_000,
            costPureGoldGrams: 1.37,
            targetPureGoldGrams: 1.781,
            realizedPureGoldGrams: 1.714,
            profitPureGoldGrams: 0.344,
          }),
        ],
      }),
      'out',
      context,
    );

    expect(rows[0].basis.map((b) => b.label)).toEqual(['Maliyet', 'Hedef', 'Getirdiği']);
  });
```

`saleWith` / `item` / `context` yardımcıları dosyada zaten var; adları farklıysa mevcut olanları kullan, yenisini kurma.

- [ ] **Step 2: Run to verify they fail**

```powershell
cd src/angular; npm test -- movement-rows
```

Expected: par-para testi FAIL (merdiven boş geliyor), etiket testi FAIL (`Standart satışın` geliyor).

- [ ] **Step 3: Rewrite `itemBasis`**

`movement-rows.ts` içindeki `itemBasis` fonksiyonunu **tamamen** şununla değiştir (par-para guard'ı ve iki dallı ilk basamak gider):

```ts
/**
 * How a sold line's earnings were arrived at, on one scale: what it cost, what its label asked, and
 * what it fetched. The profit printed beside the row is the third less the first.
 *
 * <p><b>One word on the first rung now, and it is the right one.</b> It used to be two: a barcoded
 * piece was measured against what it cost the shop, and anything off the drawer against the shop's
 * own <i>selling</i> board, which is a plan and not a cost. The drawer line is now measured against
 * what the drawer paid for it, so both rungs are costs and both may say so.</p>
 *
 * <p><b>Par money keeps its ladder.</b> It lost one on the reasoning that money has no rate against
 * itself — true of its face value, false of its cost. Fifty thousand lira taken in when has stood at
 * 7.153 is held at 6,990 has and is worth 7,143 going out today, and that difference is what the
 * shop made by holding money instead of metal. The receiving side is the one with nothing to say:
 * a par-money tender settles the fiş at face and takes no position.</p>
 *
 * <p>Empty when the line was never costed — a piece with no workmanship on file, a drawer the replay
 * cannot account for, or a fiş written while the rate feed was down. Nothing is invented to fill the
 * gap; the document says why elsewhere.</p>
 */
function itemBasis(item: SaleItemDto, context: MovementRowContext): MovementBasis[] {
  const { costPureGoldGrams: cost, realizedPureGoldGrams: realized } = item;
  if (cost === null || cost === undefined || realized === null || realized === undefined) return [];

  return [
    {
      label: context.t('sale.basis.cost'),
      value: has(cost, context),
      help: item.productId === null || item.productId === undefined
        ? 'sale.help.basisDrawerCost'
        : 'sale.help.basisCost',
    },
    // The target is the label's ambition, not a step in the subtraction — it sits between the two so
    // the reader can see at a glance which side of it the sale landed on. A drawer line has none.
    ...(item.targetPureGoldGrams !== null && item.targetPureGoldGrams !== undefined
      ? [
          {
            label: context.t('sale.basis.target'),
            value: has(item.targetPureGoldGrams, context),
            help: 'sale.help.basisTarget',
          },
        ]
      : []),
    {
      label: context.t('sale.basis.realized'),
      value: has(realized, context),
      help: 'sale.help.basisRealized',
    },
  ];
}
```

`isPricedAtPar` importu bu dosyada başka bir yerde kullanılmıyorsa import satırından çıkar — lint aksi hâlde uyarır.

- [ ] **Step 4: Run the tests**

```powershell
cd src/angular; npm test -- movement-rows
```

Expected: tamamı PASS.

- [ ] **Step 5: Commit**

```bash
git add src/angular/src/app/features/pos/shared/movement-rows.ts src/angular/src/app/features/pos/shared/movement-rows.spec.ts
git commit -m "feat(pos): kasadan çıkan nakit de merdivenini geri alır

Par paradan merdiveni 'kendi parasının kendine karşı kuru olmaz' diye
kaldırmıştım. Nominal değeri için doğru, maliyeti için yanlış: 7.153'ten
giren 50.000 lira 6,990 has'a duruyor ve bugün 7,143 ediyor. Fark,
metal yerine para tutmanın getirdiği.

İlk basamak artık tek kelime — ikisi de gerçekten maliyet.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 10: Kasa Pozisyonu ekranı baştan

**Files:**
- Rewrite: `src/angular/src/app/features/vaults/vault-position/vault-position.ts`
- Rewrite: `src/angular/src/app/features/vaults/vault-position/vault-position.html`

- [ ] **Step 1: Remove every trace of the second profit**

`vault-position.html`:
- Üst şeritteki **"Kesinleşen kâr"** kutusunu (94-101. satırlar civarı) **tamamen** sil. Şerit dörtten üçe iner — `grid-cols-2` mobilde kalır, `xl:grid-cols-4` → `xl:grid-cols-3`.
- Kart içindeki `@if (card.row.realizedPureGold !== 0)` bloğunu (187-194 civarı) **tamamen** sil.
- Rehber `<app-guide-drawer>`'ın bölüm listesinden `'realized'` ve `'twoProfits'` anahtarlarını çıkar (12-13. satırlar civarı).

`vault-position.ts`: `realized` ile ilgili bir yardımcı kalmadıysa dokunma; kalan `warnings`, `pending`, `unitCost` aynen çalışır.

- [ ] **Step 2: Rename what is left, in the template only**

Üst şeritteki üçüncü kutu `vaultPosition.totalUnrealized` anahtarını kullanmaya devam eder; metni Task 12'de değişir. Şablonda **hiçbir kâr rengi kalmasın**: `[class]="signTone(totals.unrealizedPureGold)"` durur — bu bir değer farkı ve işareti hâlâ anlamlı.

- [ ] **Step 3: Verify at 375 px**

```powershell
cd src/angular; npm start
```

375×667, karanlık tema. Kontrol et:
- Üst şeritte **üç** rakam var, "Kesinleşen kâr" yok
- Kartlarda "Kesinleşen kâr" satırı yok
- Rehberde "İki ayrı kâr var" bölümü yok
- `document.documentElement.scrollWidth === document.documentElement.clientWidth`

- [ ] **Step 4: Lint and test**

```powershell
cd src/angular; npm run lint; npm test
```

- [ ] **Step 5: Commit**

```bash
git add src/angular/src/app/features/vaults/vault-position/
git commit -m "feat(vaults): kasa pozisyonu üç şey söyler, kâr onlardan biri değil

Kasada ne var, kasaya kaça girdi, bugün ne eder. 'Kesinleşen kâr' şeritten
ve karttan kalktı; rehberdeki 'İki ayrı kâr var' bölümü de — o bölüm tam
olarak kaldırdığımız modeli öğretiyordu.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 11: Gün Sonu — üç kaynak ve hurda sıralaması

Muhammet Bey'in `AS` / kasa / `HG` ayrımı, elimizdeki rakamlarla.

**Files:**
- Modify: `src/angular/src/app/features/pos/day-summary/earnings-panel/earnings-panel.ts`
- Modify: `src/angular/src/app/features/pos/day-summary/earnings-panel/earnings-panel.html`

- [ ] **Step 1: Split the item tile into two**

`earnings-panel.ts` içinde `totals()`'ın yanına:

```ts
  /**
   * The shelf's own earnings — what a labelled piece made, with the drawer's gains taken out.
   *
   * <p>The two are different trades and a jeweler judges them apart: one is workmanship and
   * negotiation, the other is what the drawer's metal and money did while it sat there. Added
   * together they were one tile that could be high for either reason.</p>
   */
  protected readonly productProfit = computed(() => {
    const totals = this.totals();
    return totals === null ? null : totals.itemProfit - totals.drawerProfit;
  });
```

`earnings-panel.html` içinde `reports.profit.itemProfit` kutusunun **değerini** `productProfit()`'e bağla ve etiketini `reports.profit.productProfit` yap. Hemen ardına dördüncü bir kutu ekle:

```html
    <app-stat-card color="neutral">
      <span class="text-sm">
        {{ t('reports.profit.drawerProfit') }}<app-explain key="daySummary.help.drawerProfit" />
      </span>
      <span class="text-color mt-1 text-lg font-semibold tabular-nums">
        {{ totals.drawerProfit | fineGram: true }} {{ t('sale.hasShort') }}
      </span>
      <span class="mt-1 text-xs opacity-80">{{ t('reports.profit.drawerProfitHint') }}</span>
    </app-stat-card>
```

Şerit beş kutuya çıkar: `grid-cols-2` mobilde kalır (son kutu tek başına satırın yarısını kaplar — kabul), `xl:grid-cols-4` → `xl:grid-cols-5`.

- [ ] **Step 2: Add the tender ranking**

`earnings-panel.ts`:

```ts
  /** Which valuables taking metal in earned on, named the way the rest of the app names them. */
  protected readonly byTender = computed(() =>
    (this.report()?.byTender ?? []).map((row) => ({
      id: row.asset.assetKey,
      label: this.namer.label(row.asset),
      count: row.count,
      profit: row.profit,
    })),
  );
```

`ValuableNamer`'ı inject et (`private readonly namer = inject(ValuableNamer);`) ve `GoldCoinCatalog`'u da — `vault-position.ts`'teki yorumun aynı sebebi: katalog uçuşta olmazsa sarrafiye satırı "unknown" yazıp sonra değişir.

`earnings-panel.html` içindeki üç `<app-profit-rank-list>`'in yanına dördüncüsü:

```html
    <app-profit-rank-list
      [title]="t('reports.profit.byTender')"
      [rows]="byTender()"
      [emptyMessage]="t('reports.profit.noRows')"
    />
```

`ProfitRankList`'in `rows` girdisi `id: number` bekliyorsa, girdiyi `id: string | number` olacak şekilde genişlet — bileşen id'yi yalnız `track` için kullanıyor.

- [ ] **Step 3: Lint, test, and check at 375 px**

```powershell
cd src/angular; npm run lint; npm test; npm start
```

375×667'de beş kutunun ve dört sıralamanın sarmadığını doğrula.

- [ ] **Step 4: Commit**

```bash
git add src/angular/src/app/features/pos/day-summary/earnings-panel/
git commit -m "feat(pos): gün sonu kârı üç kaynağına ayrılır

Muhammet Bey'in üç harfi: raftan satılan (AS), kasadan çıkan, alınan
maldan kazanılan (HG). Tek kutuda toplanınca hangi sebeple yüksek
olduğu görünmüyordu. Hurda alım kârı artık hangi kıymetten geldiğini
de söylüyor — onun raporlama listesindeki madde.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 12: i18n — üç dil

**Files:**
- Modify: `src/angular/public/assets/i18n/tr-TR.json`
- Modify: `src/angular/public/assets/i18n/en-US.json`
- Modify: `src/angular/public/assets/i18n/de-DE.json`

**Constraint:** Dosyalar CRLF ve yalnız çoğunlukla sıralı. **`json.dumps` ile yeniden serileştirme yasak.** Satır satır düzenle; scratchpad'e bir Python betiği yaz ve yol vererek çalıştır (heredoc'lar bu projede parse hatası veriyor).

- [ ] **Step 1: Delete the keys that teach the removed model**

Üç dosyadan da sil:

```
vaultPosition.realized
vaultPosition.help.realized.title
vaultPosition.help.realized.body
vaultPosition.guide.realizedTitle
vaultPosition.guide.realizedBody
vaultPosition.guide.twoProfitsTitle
vaultPosition.guide.twoProfitsBody
sale.basis.standardSale
sale.help.basisStandardSale.title
sale.help.basisStandardSale.body
```

- [ ] **Step 2: Rewrite the bodies that referred to it**

`tr-TR` değerleri (EN/DE aynı anlamı taşıyacak şekilde):

```
vaultPosition.totalUnrealized     → "Bugüne göre"
vaultPosition.help.totalUnrealized.title → "Bugüne göre"
vaultPosition.help.totalUnrealized.body  → "Bugünkü karşılığı eksi toplam giriş değeri. İki ayrı şeyin toplamıdır: metalde alış milyeminden gelen pay (kur bunu oynatmaz), parada kur farkı (yalnızca kur oynatır). Bu bir kâr değil, bugünkü durumun tarifi — kazandığın, kıymet fişle kasadan çıktığı gün fişe yazılır."

vaultPosition.help.unrealized.body → "İçindeki has eksi giriş değeri. Hepsi senin alış milyeminden gelir: 22 ayarı 890'dan alıp içinde 916 varsa, her 20 gramda 0,520 has. Kur bu satırı oynatmaz — iki taraf da has cinsinden. Bu bir tavandır: hurdayı olduğu gibi içindeki has değerine satarsan tamamı senin kalır, eritmeye gönderirsen rafineri kendi payını bu rakamdan alır. Sattığın gün ne kazandığını fiş yazar."

vaultPosition.guide.unrealizedBody → "Bugün satsan giriş değerinin üstüne ne koyacağın. Kıymet hâlâ sende, para henüz cebinde değil — ve bu bir tavandır: hurdada bu pay rafineri masrafını ve ayar riskini karşılamak için ayrılmıştır. Parada bu satırın adı kur farkıdır ve kur değiştikçe oynar; madende oynamaz. Kazancın fişte yazar, burada değil."

vaultPosition.guide.dashBody → "Rakam yerine çizgi çıkıyorsa, o kıymetin giriş değeri kasadaki her gramı karşılamıyor demektir: ya sistemden önce kasada duran mal var, ya da bir hareket değeri kaydedilmeden yazılmış. Karttaki düğmeyle giriş değerini gir, çizgi kalkar. Fişten gelen mal için bir şey yapman gerekmez — maliyeti fişle birlikte gelir."

vaultPosition.guide.intro → "Kasandaki her kıymet için üç şey yazar. Ne kadar var, kasana hangi değerden girdi, bugün ne eder. Kazandığın burada değil — onu fişte ve Gün Sonu'nda görürsün."
```

- [ ] **Step 3: Add the new keys**

```
sale.help.basisDrawerCost.title → "Kasaya giriş değeri"
sale.help.basisDrawerCost.body  → "Bu kıymet kasana hangi değerden girdi — ödediğin, senin kendi alış milyeminden. Birden çok girişi varsa ağırlıklı ortalaması. Kârın, sattığında getirdiğinin bunun üstüne koyduğu kadardır. Nakitte de böyledir: 7.153'ten giren para 6,990 has'a durur, bugün 7.000'den 7,143 eder, aradaki fark metal yerine para tutmanın getirdiğidir."

reports.profit.productProfit     → "Ürün kârı"
reports.profit.drawerProfit      → "Kasa kârı"
reports.profit.drawerProfitHint  → "Kasadan çıkanın giriş değerinin üstüne koyduğu"
reports.profit.byTender          → "Hurda alım kârı"
daySummary.help.drawerProfit.title → "Kasa kârı"
daySummary.help.drawerProfit.body  → "Kasadan çıkan kıymetin, kasaya girdiği değerin üstüne koyduğu. İki yerden gelir: 890'dan aldığın hurdayı 916'dan sattığında aradaki milyem, ve nakdi girdiğinden başka bir kurda harcadığında aradaki kur farkı. Raftan satılan barkodlu ürün buraya girmez — onunki Ürün kârı."
```

- [ ] **Step 4: Verify all three files still parse and are the same size**

```powershell
cd src/angular
python -c "import json; [print(l, len(json.load(open(f'public/assets/i18n/{l}.json', encoding='utf-8')))) for l in ('tr-TR','en-US','de-DE')]"
npm run lint
npm test
```

Expected: üç dosya da **aynı anahtar sayısını** göstermeli. Farklıysa dur.

- [ ] **Step 5: Verify no raw keys reach a screen**

```powershell
cd src/angular; npm start
```

Fiş detayı, Gün Sonu ve Kasa Pozisyonu'nu üç dilde de aç. Ham anahtar (`sale.basis.` gibi bir metin) görünmemeli.

- [ ] **Step 6: Commit**

```bash
git add src/angular/public/assets/i18n/
git commit -m "i18n(pos): kaldırılan modelin sözcükleri de kalkar

'Kesinleşen kâr' ve 'İki ayrı kâr var' bölümü üç dilden de silindi —
ekranda görünmeyen bir kavramı canlı tutan anahtar, bir sonraki kişiye
onu geri koydurur. 'Standart satışın' gitti: kasadan çıkan satırın ilk
basamağı artık gerçekten maliyet.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 13: Uçtan uca doğrulama ve dokümanlar

- [ ] **Step 1: Run every gate**

```powershell
dotnet build src/backend/Api
dotnet test  src/backend/Tests
cd src/angular; npm run lint
cd src/angular; npm test
cd src/angular; npm run build
```

Hepsi yeşil olmadan devam etme. `qrcode` CommonJS uyarısı önceden var, yeni değil.

- [ ] **Step 2: Prove the change in a real browser, at 375×667**

Giriş bilgilerini `.claude/settings.local.json`'dan oku (`KUYUMSMART_TENANTADMIN_EMAIL`, `KUYUMSMART_SHARED_PASSWORD`). Sırayla:

1. **Hurda alım fişi kes** — nakit çıkışı olan. Nakit satırında merdiven var, `Maliyet` ve `Getirdiği` yazıyor, kâr **sıfır değil**.
2. **Fiş başlığındaki toplam kâr**, satırların kârlarının toplamına eşit — elle topla.
3. **Kasadaki 22K hurdayı listeden sat.** Gün Sonu **`+0,520`** civarı gösteriyor (bugünkü kod `0,000` gösteriyordu).
4. **Kasa Pozisyonu'nda "kâr" kelimesi hiç geçmiyor.** Şeritte üç rakam, kartta "Kesinleşen kâr" satırı yok.
5. **Gün Sonu'nda beş kutu:** toplam, ürün kârı, kasa kârı, hurda alım kârı, hedef sapması. Ürün kârı + kasa kârı + hurda alım kârı = toplam.
6. **Hurda alım kârı sıralaması** dolu ve toplamı kendi kutusuna eşit.
7. **`StoreStaff` hesabıyla** aynı ekranları aç — maliyet ve kâr hiçbir yerde görünmüyor, **ve API'den de gelmiyor** (endpoint'i tarayıcıdan oku, ekrana bakma).
8. Her adımda `document.documentElement.scrollWidth === document.documentElement.clientWidth`.

- [ ] **Step 3: Update the docs**

`update-reference` skill'ini çalıştır. Beklenen dokunuşlar — yalnız bugün **yanlış** olan satırlar:

- `docs/pos/VAULT-CASH-SYSTEM.md` — kasa pozisyonunun kâr yayınladığını söyleyen satırlar; taşıma değerinin fiş tarafından okunduğu kuralı ve dayanağı (çıkan mal ortalamayı oynatmaz)
- `docs/pos/POS-SALES-SYSTEM.md` — kasadan çıkan satırın maliyetinin kaynağı; `DrawerProfit`'in hedef sapmasından neden dışlandığı

Hiçbir satır yanlış değilse **hiçbir şey yazma ve öyle söyle** — olağan cevap odur.

- [ ] **Step 4: Commit**

```bash
git add -A
git commit -m "docs: tek kâr modelinden sonra kasa ve satış referansları

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

- [ ] **Step 5: Report, do not merge**

`develop`'a birleştirme ve push etme — kullanıcı istemedikçe. Rapor et: hangi rakamlar değişti, hangi testler eklendi, checkpoint'in yeri.

---

## Self-Review

**Spec kapsaması.** Spec'in her bölümü bir görevde: taşıma değeri okuyucusu → 1-2 · `LineCosting.FromVault` → 3 · `DrawerProfit` ve migration → 4 · fiş komutu → 5 · `VaultPositionDtos` → 6 · `ByTenderAsync` → 7 · Orval → 8 · `movement-rows` → 9 · `vault-position` → 10 · Gün Sonu → 11 · i18n → 12 · doğrulama ve dokümanlar → 13. Spec'teki kenar durumlar tabloları Task 1 (mühürsüz, uzlaşmayan, boş) ve Task 3 (`FromVault(null)`) testlerinde karşılığını buluyor.

**Yer tutucu taraması.** Yok. İki yerde koşullu talimat var ve ikisi de kararı veriyor: Task 2 Step 2 (`AssetKey` SQL'e çevrilmiyorsa dört sütun filtresi) ve Task 11 Step 2 (`ProfitRankList.rows.id` tipi). İkisi de "ne yapılacağını" söylüyor, "bak ve karar ver" demiyor.

**Tip tutarlılığı.** `CarryingUnitCost(VaultPosition, decimal) → decimal?` Task 1'de tanımlanıp Task 2'de çağrılıyor · `ReadAsync(IReadOnlyCollection<ValuableRef>, CancellationToken) → Task<IReadOnlyDictionary<ValuableRef, decimal>>` Task 2'de tanımlanıp Task 5'te çağrılıyor · `FromVault(decimal?, decimal?, decimal)` Task 3'te tanımlanıp Task 3 testlerinde ve Task 5'te çağrılıyor · `DrawerProfit` Task 4'te eklenip Task 11'de (`totals.drawerProfit`) okunuyor · `ProfitTenderRowDto(ValuableRefDto, int, decimal)` Task 7'de tanımlanıp Task 11'de (`row.asset`, `row.count`, `row.profit`) okunuyor.

**Bilerek kırmızı bırakılan tek test:** Task 3 Step 4'te `ADayOfOneSaleAndOnePurchase_...` — Task 4'ün kapısı ve orada düzeltiliyor. Başka hiçbir görev bir sonrakine kırmızı devretmiyor.
