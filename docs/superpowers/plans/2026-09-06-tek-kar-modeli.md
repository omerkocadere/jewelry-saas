# Tek Kâr Modeli — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kâr, kasa hareketinin kendi sütunu olsun — tek yazıcı damgalasın, herkes onu okusun — böylece uygulamada tek bir "kâr" kalsın ve o kâr Muhammet Bey'in modeliyle birebir örtüşsün.

**Architecture:** `VaultAssetPosition` defterin canlı cevabını (miktar + maliyet) tenant+kıymet başına bir satırda tutar. `VaultPosting` — kasanın zaten tek yazıcısı — her harekette bu satırı `VaultPositionMath.Apply` ile ilerletir ve hareketin düşülen maliyetini ve kârını damgalar. `Replay` aynı `Apply`'ın katlaması olur, o yüzden yeniden kurma canlıyı birebir bulur. Fiş, kasadan çıkan satırın maliyetini `VaultPosting`'in kendisinden sorar.

**Tech Stack:** .NET 10 / C# 14 · EF Core · MediatR · xUnit · Angular 22 · PrimeNG 22 · Tailwind v4 · Vitest · Orval

**Spec:** [`docs/superpowers/specs/2026-09-06-tek-kar-modeli-design.md`](../specs/2026-09-06-tek-kar-modeli-design.md)

## Global Constraints

- **Dal:** `feat/tek-kar-modeli`. **Dönüş noktası:** `checkpoint/kar-modeli-oncesi`. `develop`'a dokunma, merge etme, push etme.
- **Yama yok.** Bir dosyanın şekli yoluna çıkıyorsa baştan yaz.
- **Mobile-first, 375 px önce**; `scrollWidth === clientWidth`.
- **`src/angular/src/app/core/api/` elle düzenlenmez** — Orval `clean: true`.
- **Üç i18n dosyası birlikte**, CRLF, satır satır düzenlenir. `json.dumps` yasak.
- **Has üç ondalık**, `MidpointRounding.AwayFromZero`; yalnız kenarda yuvarla.
- **Precision:** ağırlık/miktar `(18,2)`, hesaplanmış has `(12,3)` — `.claude/rules/backend.md`.
- **Sözlük sabit:** `kâr · maliyet · getirdiği · hedef · kasaya giriş değeri`.
- Kapı: `dotnet build src/backend/Api` · `dotnet test src/backend/Tests` · `npm run lint` · `npm test` · `npm run build`.

---

### Task 1: `Apply` — tek adım fonksiyonu

`Replay` bugün gövdesinde döngü tutuyor. Canlı yolun da aynı kuralı uygulaması gerekiyor, ve iki kopya iki cevap demek. Adımı ayırıyoruz; `Replay` onun katlaması oluyor.

Aynı işte `VaultPosition.RealizedPureGold` düşüyor: kâr artık hareketin sütunu ve SQL'de toplanabiliyor, pozisyondaki biriktirici ölü ağırlık.

**Files:**
- Modify: `src/backend/Domain/Vaults/VaultPositionMath.cs`
- Test: `src/backend/Tests/Vaults/VaultPositionApplyTests.cs` (create)
- Test: `src/backend/Tests/Vaults/VaultPositionMathTests.cs` (realized assert'leri düşer)

**Interfaces:**
- Produces: `PositionStep(VaultPosition Position, decimal? RelievedPureGold)` · `VaultPositionMath.Apply(VaultPosition, PositionEntry) → PositionStep` · `VaultPosition(decimal Quantity, decimal PureGoldCost, int UnsealedMovementCount)`

- [ ] **Step 1: Write the failing test**

`src/backend/Tests/Vaults/VaultPositionApplyTests.cs`:

```csharp
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// One movement applied to a position — the step both the live drawer and the replay take.
/// </summary>
/// <remarks>
/// <b>The guarantee this file exists for is <see cref="ReplayIsTheFoldOfApply"/>.</b> The drawer
/// maintains its position as each movement is written; the replay rebuilds it from the ledger. If
/// those were two implementations of one rule they would eventually disagree, and the disagreement
/// would be a cost basis nobody could explain. They are one function and its fold.
/// </remarks>
public class VaultPositionApplyTests
{
    private static int _nextId;

    private static PositionEntry Entry(
        decimal quantity,
        decimal? costBasis,
        decimal? value,
        VaultMovementType type
    ) =>
        new(
            ++_nextId,
            DateTimeOffset.UnixEpoch.AddMinutes(_nextId),
            type,
            VaultSourceKind.Manual,
            null,
            quantity,
            costBasis,
            value
        );

    private static PositionEntry In(decimal quantity, decimal? cost) =>
        Entry(quantity, cost, cost, VaultMovementType.SaleTender);

    private static PositionEntry Out(decimal quantity, decimal? fetched) =>
        Entry(-quantity, null, fetched, VaultMovementType.SaleItemOut);

    [Fact]
    public void ReplayIsTheFoldOfApply()
    {
        PositionEntry[] entries = [In(20m, 17.800m), In(10m, 9.500m), Out(15m, 16m), In(5m, 4.600m)];

        var folded = entries.Aggregate(
            VaultPosition.Empty,
            (position, entry) => VaultPositionMath.Apply(position, entry).Position
        );

        Assert.Equal(VaultPositionMath.Replay(VaultPosition.Empty, entries), folded);
    }

    [Fact]
    public void AnOutgoingMovementRelievesAtTheAverageAndReportsIt()
    {
        // 30 g held at 0,910. Fifteen leave, so 13,650 has leaves with them — and the drawer must be
        // told the figure, because the movement stamps it and a reversal puts it back.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, 9.500m)]);

        var step = VaultPositionMath.Apply(held, Out(15m, 16m));

        Assert.Equal(13.650m, step.RelievedPureGold);
        Assert.Equal(15m, step.Position.Quantity);
        Assert.Equal(13.650m, step.Position.PureGoldCost);

        // Selling half the gold does not change what the other half cost.
        Assert.Equal(0.91m, VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 15m));
    }

    [Fact]
    public void AReversalPutsBackExactlyWhatWasRelieved()
    {
        // The reason CancelledSources could be deleted. The reversal carries the original's relieved
        // cost, so quantity and cost land exactly where they were and the average never drifts.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m), In(10m, 9.500m)]);

        var sold = VaultPositionMath.Apply(held, Out(15m, 16m));

        var undone = VaultPositionMath.Apply(
            sold.Position,
            Entry(15m, sold.RelievedPureGold, 16m, VaultMovementType.Reversal)
        );

        Assert.Equal(held, undone.Position);
    }

    [Fact]
    public void ATransferMovesNothing()
    {
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        var moved = VaultPositionMath.Apply(held, Entry(-20m, null, 18m, VaultMovementType.TransferOut));
        var arrived = VaultPositionMath.Apply(moved.Position, Entry(20m, 18m, 18m, VaultMovementType.TransferIn));

        // Carrying gold from the depo to the counter is not trade, either way.
        Assert.Equal(held, moved.Position);
        Assert.Equal(held, arrived.Position);
        Assert.Null(moved.RelievedPureGold);
    }

    [Fact]
    public void AnOutgoingMovementWithNoRate_KeepsThePositionWhole()
    {
        // A count shortage written during a feed outage. What left is unknown in money; what it was
        // held at is not, because the average is already in has. The position stays trustworthy — the
        // alternative left every future sale of this valuable uncosted.
        var held = VaultPositionMath.Replay(VaultPosition.Empty, [In(20m, 17.800m)]);

        var step = VaultPositionMath.Apply(held, Out(5m, fetched: null));

        Assert.Equal(4.450m, step.RelievedPureGold);
        Assert.Equal(0, step.Position.UnsealedMovementCount);
        Assert.Equal(0.89m, VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 15m));
    }

    [Fact]
    public void AnIncomingMovementWithNoSeal_MarksThePositionIncomplete()
    {
        // The other direction has no such answer: metal arrived and nothing recorded what it cost.
        var step = VaultPositionMath.Apply(VaultPosition.Empty, In(10m, cost: null));

        Assert.Equal(1, step.Position.UnsealedMovementCount);
        Assert.Null(step.RelievedPureGold);
        Assert.Null(VaultPositionMath.CarryingUnitCost(step.Position, ledgerQuantity: 10m));
    }
}
```

- [ ] **Step 2: Run to verify it fails**

```powershell
dotnet test src/backend/Tests --filter FullyQualifiedName~VaultPositionApplyTests
```

Expected: derleme hatası — `Apply` ve `PositionStep` yok.

- [ ] **Step 3: Extract the step**

`VaultPositionMath.cs`:

1. `VaultPosition` record struct'ından `RealizedPureGold` parametresini **sil** ve `<param>` yorumunu kaldır. Yerine kalan üçlü: `Quantity`, `PureGoldCost`, `UnsealedMovementCount`.
2. `PositionStep` record struct'ını `PositionEntry`'nin yanına ekle:

```csharp
/// <summary>A position after one movement, and what that movement took out of it.</summary>
/// <param name="RelievedPureGold">
/// What an outgoing movement was relieved at, in grams of fine gold — the figure the drawer gave up.
/// <c>null</c> on anything coming in, and on a transfer, which relieves nothing.
///
/// <para><b>Returned rather than re-derived by the caller.</b> The movement stamps it and a reversal
/// puts it back verbatim; a caller multiplying the average out again would round separately and the
/// two would drift a milligram at a time.</para>
/// </param>
public readonly record struct PositionStep(VaultPosition Position, decimal? RelievedPureGold);
```

3. `Replay`'in gövdesindeki döngüyü `Apply`'a taşı ve `Replay`'i katlama yap:

```csharp
    public static VaultPosition Replay(VaultPosition opening, IEnumerable<PositionEntry> entries) =>
        entries
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .Aggregate(opening, (position, entry) => Apply(position, entry).Position);

    /// <summary>
    /// Applies one movement to a position: the single step the drawer takes as it writes, and the
    /// replay takes as it rebuilds.
    /// </summary>
    /// <remarks>
    /// <para><b>One function, two callers, and that is the whole guarantee.</b> <c>VaultPosting</c>
    /// advances the live row with it; <see cref="Replay"/> folds it over the ledger. Two
    /// implementations of this rule would eventually disagree, and the disagreement would be a cost
    /// basis nobody could explain.</para>
    ///
    /// <para><b>Coming in</b> the movement brings its own cost — which is not always what was paid;
    /// see <c>VaultMovement.CostBasisPureGold</c>. Nothing to relieve, and a movement that carries no
    /// figure leaves the position incomplete, because what it cost is genuinely unknown.</para>
    ///
    /// <para><b>Going out</b> nothing acquires a cost by leaving: it is relieved at the average the
    /// drawer already holds, and the average itself does not move — selling half your gold does not
    /// change what the rest cost. <b>No rate is needed for this half</b>, because the average is
    /// already in has: an outgoing movement written during a feed outage still knows what it took, and
    /// only what it fetched is unknown. Counting it as unsealed — which is what this used to do —
    /// left every later sale of that valuable uncosted over a figure the drawer had all along.</para>
    ///
    /// <para><b>A transfer between the shop's own drawers is not trade.</b> It changes where metal
    /// sits, not what the shop owns or what it paid, and counting it would let a jeweler book a profit
    /// by carrying gold from the depo to the counter. This is why the position is held per tenant
    /// rather than per drawer; see <see cref="VaultCostBasis"/>.</para>
    /// </remarks>
    public static PositionStep Apply(VaultPosition position, PositionEntry entry)
    {
        if (entry.MovementType is VaultMovementType.TransferIn or VaultMovementType.TransferOut)
            return new PositionStep(position, null);

        if (entry.Quantity >= 0m)
        {
            return new PositionStep(
                entry.CostBasisPureGold is { } basis
                    ? position with
                    {
                        Quantity = position.Quantity + entry.Quantity,
                        PureGoldCost = position.PureGoldCost + basis,
                    }
                    : position with
                    {
                        Quantity = position.Quantity + entry.Quantity,
                        UnsealedMovementCount = position.UnsealedMovementCount + 1,
                    },
                null
            );
        }

        var leaving = -entry.Quantity;
        var relieved = position.UnitCostPureGold * leaving;

        return new PositionStep(
            position with
            {
                Quantity = position.Quantity - leaving,
                PureGoldCost = position.PureGoldCost - relieved,
            },
            relieved
        );
    }
```

4. `CancelledSources` ve `Skips` metotlarını **sil**. Transfer kuralı `Apply`'a taşındı; iptal kuralı artık gerekmiyor — ters kayıt düşülen maliyeti taşıyor.

   `Replay`'in `<remarks>`'ine iptalin neden burada olmadığını yaz:

```
/// <para><b>A cancelled document is not filtered here any more, and does not need to be.</b> The
/// trick existed because a reversal put metal back with no record of the average it had left at, so
/// the drawer balanced while the average drifted once per voided fiş. A reversal now carries the
/// original's relieved cost on its seal and puts back exactly what was taken.</para>
```

5. `VaultPositionMathTests.cs` içindeki `RealizedPureGold` assert'lerini sil; iptal senaryosunu test eden varsa `AReversalPutsBackExactlyWhatWasRelieved` onun yerini alıyor — eskisini sil ve gerekçesini commit'e yaz.

- [ ] **Step 4: Run both test classes**

```powershell
dotnet test src/backend/Tests --filter "FullyQualifiedName~VaultPosition"
```

Expected: `VaultPositionApplyTests` 6/6, `VaultCarryingValueTests` 6/6, `VaultPositionMathTests` yeşil.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Domain/Vaults/VaultPositionMath.cs src/backend/Tests/Vaults/
git commit -m "refactor(vaults): replay, tek adım fonksiyonunun katlaması olur

Canlı kasa ile replay aynı kuralı uygulamak zorunda; iki kopya iki cevap
demek. Apply ayrıldı, Replay onun katlaması oldu — birbirini bulmaları
artık yapısal zorunluluk.

CancelledSources silindi. Var olma sebebi ters kaydın hangi ortalamadan
düşüldüğünü bilmemesiydi; mühür artık onu taşıyor.

Kuru olmayan çıkan hareket pozisyonu bozmuyor: ortalama zaten has
cinsinden, ne düşüldüğü biliniyor. Eskiden mühürsüz sayılıyordu ve o
kıymetin bütün gelecek satırlarını maliyetsiz bırakıyordu.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 2: `VaultAssetPosition` — defterin canlı satırı

**Files:**
- Create: `src/backend/Domain/Vaults/VaultAssetPosition.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/VaultAssetPositionConfiguration.cs`
- Modify: `src/backend/Application/Common/Interfaces/IApplicationDbContext.cs`
- Modify: `src/backend/Domain/Vaults/VaultMovement.cs` (+`RealizedProfitPureGold`)
- Modify: `src/backend/Infrastructure/Data/Configurations/VaultMovementConfiguration.cs`
- Migration: `AddVaultAssetPositionAndMovementProfit`

**Interfaces:**
- Produces: `VaultAssetPosition.Open(ValuableRef)` · `.Snapshot` → `VaultPosition` · `.Set(VaultPosition)` · `VaultMovement.RealizedProfitPureGold`

- [ ] **Step 1: Write the entity**

`VaultAssetPosition.cs` — spec §1'deki docblock'u birebir kullan. Alanlar `private set`, `ValuableRef Asset => ValuableRef.From(...)` EF-ignored, ve iki yüz:

```csharp
    /// <summary>This row as the arithmetic sees it.</summary>
    public VaultPosition Snapshot => new(Quantity, PureGoldCost, UnsealedMovementCount);

    /// <summary>Takes the result of <c>VaultPositionMath.Apply</c> back.</summary>
    /// <remarks>
    /// The only writer. A setter per field would let a caller advance the quantity and forget the
    /// cost, which is the one inconsistency this row exists to prevent.
    /// </remarks>
    public void Set(VaultPosition position)
    {
        Quantity = position.Quantity;
        PureGoldCost = position.PureGoldCost;
        UnsealedMovementCount = position.UnsealedMovementCount;
    }

    public static VaultAssetPosition Open(ValuableRef asset) { … }   // VaultBalance.Open kalıbı
```

- [ ] **Step 2: Configure it**

`VaultAssetPositionConfiguration.cs` — `VaultBalanceConfiguration`'ı örnek al:
`Quantity` `HasPrecision(18, 2)`, `PureGoldCost` `HasPrecision(12, 3)`,
`HasIndex(p => new { p.TenantId, p.Kind, p.Currency, p.Purity, p.GoldCoinId }).IsUnique()`.
`Asset` ve `Snapshot` → `Ignore`. **Tek başına `HasIndex(TenantId)` ekleme** — `ApplicationDbContext` zaten yapıyor.

`IApplicationDbContext`'e `DbSet<VaultAssetPosition> VaultAssetPositions { get; }` ekle (ve `ApplicationDbContext`'e karşılığı).

- [ ] **Step 3: Add the movement's profit column**

`VaultMovement.cs`, `CostBasisPureGold`'un hemen altına:

```csharp
    /// <summary>
    /// What this movement earned the shop, in grams of fine gold. Signed: negative is a loss.
    /// </summary>
    /// <remarks>
    /// <para><b><c>CostBasisPureGold − PureGoldValue</c> coming in, and the reverse going out.</b> One
    /// rule, both directions: the shop earns by giving up less than it took, whichever way the metal
    /// moved. Taking hurda in under the shop's own milyem earns the gap; paying cash out that came in
    /// when gold was dearer earns what the rate did while the shop held it.</para>
    ///
    /// <para><b>Stored rather than subtracted on read</b>, for the reason
    /// <c>SaleDocumentItem.ProfitPureGoldGrams</c> is: the reports sum it in SQL, and a subtraction
    /// written there would round in the database while every figure beside it rounded in C#.</para>
    ///
    /// <para><c>null</c> when the movement could not be valued — a feed outage on the way out leaves
    /// what it was relieved at known and what it fetched unknown. Never zero for unknown: zero is a
    /// real answer and means the shop broke even.</para>
    /// </remarks>
    public decimal? RealizedProfitPureGold { get; private set; }
```

`CostBasisPureGold`'un `<remarks>`'ini güncelle — artık iki yönde de anlamlı:

```
/// What the drawer gave up for this, in grams of fine gold. <b>Meaningful both ways:</b> coming in it
/// is what the valuable cost, going out it is what was relieved from the drawer's average. Historical
/// outgoing rows carry the movement's own value here, which under this rule reads as "relieved exactly
/// what it fetched" — a profit of nothing, which is what the app reported at the time.
```

`Stamp`'i ikiye ayır: mevcut `Stamp(MovementSeal)` gireni damgalar; çıkan için `Relieve(decimal? relieved)` gelir (Task 3).

`VaultMovementConfiguration.cs`: `RealizedProfitPureGold` → `HasPrecision(12, 3)`.

- [ ] **Step 4: Migration**

```powershell
dotnet ef migrations add AddVaultAssetPositionAndMovementProfit --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
```

Üretileni aç: **bir `CreateTable` + bir `AddColumn` + bir unique index** olmalı. Başka bir tablo geliyorsa dur.

```powershell
dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api
```

- [ ] **Step 5: Build and commit**

```powershell
dotnet build src/backend/Api
```

```bash
git add -A
git commit -m "feat(vaults): defterin canlı cevabı bir satıra kavuşur

VaultBalance miktarı en baştan canlı tutuyor ve replay ona karşı
doğrulanıyor. Maliyetin böyle bir satırı yoktu — o yüzden pozisyon
ekranı, maliyet sıfırlaması ve fiş üç ayrı cevap üretiyordu.

VaultCostBasis bir insanın elle beyan ettiğidir ve append-only kalır;
bu satır defterin şu an söylediğidir ve her harekette üzerine yazılır.
İkisi birbirinin yerine geçemez.

Hareket kendi kârını da taşıyor artık. Eski çıkan satırlarda
CostBasisPureGold zaten değere eşitti — yeni yorumda 'düşülen =
getirdiği, kâr sıfır' okunuyor, uygulamanın bugüne kadar söylediğinin
aynısı. Veri migration'ı gerekmedi.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 3: Mühür düşülen maliyeti ve kârı taşır

**Files:**
- Modify: `src/backend/Domain/Vaults/MovementBasis.cs`
- Modify: `src/backend/Domain/Vaults/VaultMovement.cs`

**Interfaces:**
- Produces: `MovementSeal(decimal? PureGoldRate, decimal? CostBasisPureGold, decimal? RealizedProfitPureGold)` · `VaultMovement.Relieve(decimal? relieved)`

- [ ] **Step 1: Widen the seal**

`MovementSeal`'e `decimal? RealizedProfitPureGold` ekle, `<param>` yorumuyla:

```
/// <param name="RealizedProfitPureGold">
/// What the movement earned. Carried only by <see cref="MovementBasis.CarriedFrom"/>: a current
/// movement works its own out, an undoing one must book the exact negative of what it undoes or the
/// cancelled fiş leaves a profit behind it.
/// </param>
```

`MovementBasis.CarriedFrom` orijinalin üçünü de kopyalar; `<remarks>`'ine iptalin neden artık
`Replay`'de filtrelenmediğini yaz — bu mühür onun yerine geçiyor.

- [ ] **Step 2: Teach the movement to be relieved**

`VaultMovement.Stamp` içindeki `CostBasisPureGold = seal.CostBasisPureGold ?? PureGoldValue;` satırını **giren hareketler için** bırak; taşınan mühür varsa kârı da al:

```csharp
    /// <summary>
    /// Records what the drawer gave up for this movement on the way out, and what it therefore earned.
    /// </summary>
    /// <param name="relieved">
    /// What <c>VaultPositionMath.Apply</c> took out of the position for it. <c>null</c> when the drawer
    /// could not say — the movement then reports no basis and no profit rather than a guess.
    /// </param>
    /// <remarks>
    /// Separate from <see cref="Stamp"/> because the two halves know different things at different
    /// moments: the rate is known before the position is touched, the relieved cost only after. Folding
    /// them into one call would mean passing a figure that does not exist yet.
    /// </remarks>
    public void Relieve(decimal? relieved)
    {
        CostBasisPureGold = relieved;
        RealizedProfitPureGold =
            PureGoldValue is { } value && relieved is { } cost ? Round(value - cost) : null;
    }
```

Giren tarafta `Stamp`'in sonuna kârı ekle:

```csharp
        RealizedProfitPureGold = seal.RealizedProfitPureGold
            ?? (CostBasisPureGold is { } basis && PureGoldValue is { } value ? Round(basis - value) : null);
```

`Round`, `VaultMovement.InPureGold`'un kullandığı üç ondalıklı yuvarlamanın aynısı — dosyada zaten
varsa onu kullan, yoksa `ValuationMath.RoundFineGrams`.

- [ ] **Step 3: Build**

```powershell
dotnet build src/backend/Api
```

- [ ] **Step 4: Commit**

```bash
git add src/backend/Domain/Vaults/
git commit -m "feat(vaults): mühür düşülen maliyeti ve kârı da taşır

Ters kayıt artık orijinalin hangi ortalamadan düşüldüğünü biliyor.
İptal edilen fiş miktarı, maliyeti ve kârı birebir geri koyuyor;
ortalama kaymıyor. Replay'deki iptal filtresinin yerine geçen şey bu.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 4: `VaultPosting` pozisyonu yürütür

**Files:**
- Modify: `src/backend/Application/Vaults/Common/VaultPosting.cs`

**Interfaces:**
- Consumes: `VaultPositionMath.Apply` · `VaultAssetPosition.Snapshot/Set/Open` · `VaultMovement.Relieve`
- Produces: `VaultPosting.CarryingUnitCostAsync(ValuableRef, CancellationToken) → Task<decimal?>`

- [ ] **Step 1: Hold the position for the unit of work**

`_rates` sözlüğünün yanına:

```csharp
    /// <summary>
    /// The tenant-level positions this unit of work has touched, so a fiş reads and advances the same
    /// row rather than two copies of it.
    /// </summary>
    /// <remarks>
    /// The same reason <c>VaultBalances.Local</c> is consulted before the database below: one fiş can
    /// carry two lira lines, and a second lookup would return a fresh untracked row for a position this
    /// unit of work has already advanced.
    /// </remarks>
    private readonly Dictionary<ValuableRef, VaultAssetPosition> _positions = [];
```

- [ ] **Step 2: Add the read face**

```csharp
    /// <summary>
    /// What one unit of <paramref name="asset"/> is held at, in grams of fine gold.
    /// </summary>
    /// <returns>
    /// <c>null</c> when the drawer cannot account for the whole holding — a movement arrived with no
    /// figure on it, or the position disagrees with the balances. The caller leaves its line uncosted;
    /// zero would report the metal as acquired for free.
    /// </returns>
    /// <remarks>
    /// <b>Asked of the writer, deliberately.</b> The figure a fiş measures a payout against and the
    /// figure the movement is relieved at must be the same one, and here they are the same read: this
    /// caches the row for the unit of work and <see cref="ApplyAsync"/> advances that same row.
    /// </remarks>
    public async Task<decimal?> CarryingUnitCostAsync(ValuableRef asset, CancellationToken cancellationToken)
    {
        var position = await PositionAsync(asset, cancellationToken);
        var held = await LedgerQuantityAsync(asset, cancellationToken);

        return VaultPositionMath.CarryingUnitCost(position.Snapshot, held);
    }
```

`LedgerQuantityAsync` bu kiracının bütün kasalarındaki miktarı toplar (`VaultBalances`, dört sütuna
göre) — `VaultPositionRowDto.IsComplete`'in mutabakat şartının aynısı.

- [ ] **Step 3: Advance the position as each movement is written**

`ApplyAsync` içinde, `context.VaultMovements.Add(movement);` satırından **önce**:

```csharp
        // The drawer's cost, advanced by the same function the replay folds. A transfer falls through
        // untouched — Apply decides that, not this, so the rule lives in one place.
        var position = await PositionAsync(asset, cancellationToken);
        var step = VaultPositionMath.Apply(position.Snapshot, movement.ToPositionEntry());
        position.Set(step.Position);

        // Only the outgoing half learns something here: what it was relieved at, and therefore what it
        // earned. A carried seal already holds both and must not be overwritten.
        if (movement.Quantity < 0m && basis.Carried is null)
            movement.Relieve(step.RelievedPureGold);
```

`VaultMovement.ToPositionEntry()` küçük bir dönüştürücü olarak `VaultMovement`'a eklenir —
`VaultPositionReader` da onu kullanır, iki kopya olmasın. Hareketin `Id`'si henüz 0 olduğu için
`Apply` sırayı kullanmaz; sıra çağıranın çağırma sırasıdır ve bu doğrudur.

- [ ] **Step 4: Build and run every test**

```powershell
dotnet build src/backend/Api
dotnet test src/backend/Tests
```

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/Vaults/Common/VaultPosting.cs src/backend/Domain/Vaults/VaultMovement.cs
git commit -m "feat(vaults): tek yazıcı maliyeti de yürütür

Kasanın tek yazıcısı artık pozisyonu da ilerletiyor ve çıkan hareketin
düşülen maliyetini damgalıyor. Fişin okuduğu taşıma değeri ile hareketin
uygulandığı değer aynı okuma — ayrı iki hesap değil.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 5: Mevcut kasaları tohumla

**Files:**
- Create: `src/backend/Application/Vaults/SeedPositions/SeedVaultPositionsCommand.cs`
- Create: endpoint `POST /api/Vaults/positions/seed` (`Api/Endpoints/Vaults.cs`, `TenantAdminPolicy`)

- [ ] **Step 1: Write the command**

`VaultPositionReader.ReadAsync` ile her kıymetin pozisyonunu hesapla, `VaultAssetPositions`'a yaz
(varsa üzerine). **Idempotent** — iki kez çalıştırmak aynı sonucu verir. Migration'a gömme: bir veri
işini şema migration'ına gömmek onu geri alınamaz yapar.

Docblock'a yaz: bu komut ayrıca **mutabakat aracıdır** — canlı satır defterle tutmuyorsa yeniden
kurar.

- [ ] **Step 2: Run it against the test database**

Backend'i başlat, `TenantAdmin` ile çağır, sonra doğrula:

```powershell
sqlcmd -S <server> -d KuyumSmartTest -U <user> -P <pw> -C -Q "SELECT Kind, Purity, Quantity, PureGoldCost FROM VaultAssetPositions"
```

22K için `20,00 / 17,800`, 24K için `10,00 / 9,850`, TL için `32000,00 / 4,571` beklenir — bugünkü
Kasa Pozisyonu ekranındaki rakamların aynısı.

- [ ] **Step 3: Commit**

```bash
git add -A
git commit -m "feat(vaults): mevcut kasaları canlı pozisyona tohumlar

Idempotent ve ayrıca mutabakat aracı: canlı satır defterle tutmuyorsa
replay'den yeniden kurar. Migration'a gömülmedi — veri işini şemaya
gömmek onu geri alınamaz yapar.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 6: Okuyanlar canlı satıra döner

**Files:**
- Modify: `src/backend/Application/Vaults/GetVaultPosition/GetVaultPositionQuery.cs`
- Modify: `src/backend/Application/Vaults/ResetCostBasis/ResetVaultCostBasisCommand.cs`
- Modify: `src/backend/Application/Vaults/Common/VaultPositionDtos.cs`

- [ ] **Step 1: Drop the realised figures from the DTOs**

`VaultPositionRowDto` ve `VaultPositionTotalsDto`'dan `RealizedPureGold` çıkar.
`UnrealizedPureGold`'un `<summary>`'sini yeniden yaz — **bir değerleme, kazanç değil**:

```
/// <para><b>The shop's earnings are not on this screen and must not be named here.</b> A movement
/// books what it earned and the day's total is the sum of those; a second figure with the word kâr on
/// it, computed a different way, is how a jeweler ends up with two answers to one question.</para>
```

- [ ] **Step 2: Read the live row**

`GetVaultPositionQuery` `VaultAssetPositions` + `VaultBalances`'ı okur; `ReconcilesWithLedger` artık
**canlı satır ile defter toplamının** karşılaştırması olur. `VaultPositionReader` bu sorgudan çıkar.

`ResetVaultCostBasisCommand` tek satır okur (`previous = position.PureGoldCost`), çıpayı yazar, satırı
yeni değere çeker.

- [ ] **Step 3: Build and test**

```powershell
dotnet build src/backend/Api; dotnet test src/backend/Tests
```

- [ ] **Step 4: Commit**

```bash
git add src/backend/Application/Vaults/
git commit -m "refactor(vaults): pozisyon ekranı ve sıfırlama canlı satırı okur

Replay sıcak yoldan çıktı; yeniden kurma ve mutabakat aracı oldu.
Kasa Pozisyonu ikinci bir kâr rakamı yayınlamıyor — kâr hareketin işi.

Co-Authored-By: Claude Opus 5 (1M context) <noreply@anthropic.com>"
```

---

### Task 7: Fişin maliyeti kasadan gelir

**Files:**
- Modify: `src/backend/Domain/Sales/SaleProfit.cs`
- Modify: `src/backend/Domain/Sales/SaleDocument.cs` + `SaleDocumentConfiguration.cs`
- Migration: `AddDrawerProfitToSaleDocument`
- Test: `src/backend/Tests/Sales/SaleProfitTests.cs`

`LineCosting.FromStandard` → `FromVault(pureGoldRate, unitCarryingCost, quantity)`;
`SaleProfitTotals.DrawerProfit` (ürün olmayan satırların kârı) ve
`TargetVariance = (ItemProfit − DrawerProfit) − (Target − Cost)`;
`SaleDocument.DrawerProfitPureGold` `(12,3)`.

Test değişiklikleri **spec'teki listeyle birebir**. Muhammet Bey'in senaryolarını pinleyen üç test
(`AllCashFis_...`, `HowItWasPaidDoesNotMoveWhatTheSaleEarned`, `ScrapTakenBelowTheShopsOwnMilyem_...`)
**değişmez ve yeşil kalır** — biri kırmızıysa dur.

- [ ] **Step 1:** Testleri yaz (spec §Testler), kırmızı olduğunu gör
- [ ] **Step 2:** `FromVault` + `DrawerProfit` + `TargetVariance`
- [ ] **Step 3:** `SaleDocument` sütunu + migration + `database update`
- [ ] **Step 4:** `dotnet test src/backend/Tests` yeşil
- [ ] **Step 5:** Commit

---

### Task 8: Fiş komutu bağlanır

**Files:**
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs`

Kasadan çıkan satır için `vaultPosting.CarryingUnitCostAsync(asset, ct)` → `LineCosting.FromVault`.
`StandardValueAsync(..., Sell, ...)` **kalır** — `PriceLines`'ın sarı çizgisi ve satır altındaki
standart değer.

- [ ] **Step 1:** Satırı bağla
- [ ] **Step 2:** `dotnet build` + `dotnet test` yeşil
- [ ] **Step 3:** Commit

---

### Task 9: Hurda alım kârı sıralaması

`GetProfitReportQuery.ByTenderAsync` + `ProfitTenderRowDto(ValuableRefDto Asset, int Count, decimal Profit)` — spec §10.

- [ ] **Step 1:** DTO + gruplama · **Step 2:** build/test · **Step 3:** commit

---

### Task 10: Orval

- [ ] **Step 1:** Terminal 1 `cd src/backend/Api; dotnet run`, dinlemeye başlamasını bekle
- [ ] **Step 2:** Terminal 2 `cd src/angular; npm run api`
- [ ] **Step 3:** Backend'i durdur (çalışırken `dotnet build` MSB3021 verir), `git diff --stat src/angular/src/app/core/api/` ile beklenenleri doğrula: `realizedPureGold` gitti · `drawerProfitPureGold`, `realizedProfitPureGold`, `byTender` geldi
- [ ] **Step 4:** Commit

---

### Task 11: Ekranlar

**Files:**
- `features/pos/shared/movement-rows.ts` + `.spec.ts` — veren taraftaki par para koruması kalkar, ilk basamak tek kelime (`Maliyet`)
- `features/vaults/vault-position/` — kâr satırları çıkar, rehberdeki `realized` ve `twoProfits` bölümleri silinir
- `features/vaults/vault-movements/` — her satırda **maliyet / değer / kâr** (eski sistemin üçlüsü)
- `features/pos/day-summary/earnings-panel/` — ürün / kasa / hurda üç kutu + hurda sıralaması

Hepsi Angular 22 signals + PrimeNG 22, **375 px önce**.

- [ ] **Step 1:** `movement-rows` testleri kırmızı → yeşil, commit
- [ ] **Step 2:** `vault-position` baştan, 375 px doğrula, commit
- [ ] **Step 3:** `vault-movements` üçlü gösterim, 375 px doğrula, commit
- [ ] **Step 4:** `earnings-panel` üç kaynak + sıralama, 375 px doğrula, commit

---

### Task 12: i18n — üç dil

**Silinen:** `vaultPosition.realized`, `vaultPosition.help.realized.*`, `vaultPosition.guide.realizedTitle/Body`, `vaultPosition.guide.twoProfitsTitle/Body`, `sale.basis.standardSale`, `sale.help.basisStandardSale.*`

**Yeniden yazılan:** `vaultPosition.help.totalUnrealized.body`, `vaultPosition.help.unrealized.body`, `vaultPosition.guide.unrealizedBody`, `vaultPosition.guide.dashBody`, `vaultPosition.guide.intro` — hiçbiri "Kesinleşen kâr"a atıf yapmayacak

**Eklenen:** `sale.help.basisDrawerCost.*`, `reports.profit.productProfit`, `reports.profit.drawerProfit`, `reports.profit.drawerProfitHint`, `reports.profit.byTender`, `daySummary.help.drawerProfit.*`, `vaultMovements.cost`, `vaultMovements.value`, `vaultMovements.profit`

- [ ] **Step 1:** Scratchpad'e Python betiği yaz, yol vererek çalıştır (heredoc bu projede parse hatası veriyor)
- [ ] **Step 2:** Üç dosyanın **aynı anahtar sayısını** verdiğini doğrula
- [ ] **Step 3:** `npm run lint; npm test`, üç dilde ham anahtar taraması
- [ ] **Step 4:** Commit

---

### Task 13: Uçtan uca doğrulama ve dokümanlar

- [ ] **Step 1:** Bütün kapılar — `dotnet build` · `dotnet test` · `npm run lint` · `npm test` · `npm run build`
- [ ] **Step 2:** 375×667 tarayıcı doğrulaması — spec §Doğrulama'daki 9 madde. **7. madde kritik:** bir fişi iptal et, kasa pozisyonu iptalden önceki rakama **birebir** dönsün.
- [ ] **Step 3:** `update-reference` skill'i — `docs/pos/VAULT-CASH-SYSTEM.md` (canlı pozisyon, tek yazıcı, iptal kuralı) ve `docs/pos/POS-SALES-SYSTEM.md` (kasadan çıkan satırın maliyeti, `DrawerProfit`). Hiçbir satır yanlış değilse **hiçbir şey yazma ve öyle söyle**
- [ ] **Step 4:** Commit; **merge etme, push etme** — rapor et

---

## Self-Review

**Spec kapsaması.** §1 → Task 2 · §2 → Task 1 · §3 → Task 2 · §4 → Task 4 · §5 → Task 1+3 · §6 → Task 1 · §7 → Task 7+8 · §8 → Task 6 · §9 → Task 6+11 · §10 → Task 9 · §11 → Task 5. Kenar durumlar Task 1 (mühürsüz giren, kursuz çıkan, transfer, ters kayıt) ve Task 7 (`FromVault(null)`) testlerinde.

**Yer tutucu taraması.** Yok. Task 2 Step 1-2 ve Task 5-6 gövde kodu yerine dosya/kalıp adresliyor — hepsi repoda okunacak somut örnekler (`VaultBalance.Open`, `VaultBalanceConfiguration`, `VaultPositionReader.ReadAsync`), "uygun bir şey yaz" değil.

**Tip tutarlılığı.** `PositionStep(VaultPosition, decimal?)` Task 1'de tanımlanıp Task 4'te kullanılıyor · `VaultPosition` üç alana iner (Task 1) ve `VaultAssetPosition.Snapshot/Set` onu taşır (Task 2) · `MovementSeal` üç alan olur (Task 3) ve `MovementBasis.CarriedFrom` doldurur · `CarryingUnitCostAsync` Task 4'te tanımlanıp Task 8'de çağrılıyor · `DrawerProfit` Task 7'de eklenip Task 11'de okunuyor.

**Kırmızı devretmek yok.** Her görev kendi testleriyle yeşil biter.
