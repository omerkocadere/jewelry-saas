# Besleme kesikken satış durmaz — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Besleme has gram kurunu tazelik penceresi içinde veremediğinde, kuyumcu kuru elle girer ve satış / tahsilat / kasa girişi tamamlanır — rakamın insan eliyle girildiği kalıcı olarak kaydedilerek.

**Architecture:** Kuru tek bir istek-kapsamlı sınıf çözer (`PureGoldRates`); fiş ile kasa hareketleri ondan okuduğu için ayrışamaz. Besleme konuşabildiği sürece tek yetkili odur ve gönderilen rakam yok sayılır; sustuğunda gönderilen kullanılır ve `PureGoldRateSource.Entered` damgası basılır. Ekran tarafında üç ekranın paylaştığı tek bileşen, besleme taze iken gösterge, sustuğunda zorunlu giriş alanı olur.

**Tech Stack:** .NET 10 / C# 14, EF Core, MediatR, FluentValidation, xUnit · Angular 22 (standalone, zoneless, signals, Signal Forms), PrimeNG 22, Tailwind v4, Orval, Vitest

**Spec:** [docs/superpowers/specs/2026-09-08-besleme-kesikken-satis-design.md](../specs/2026-09-08-besleme-kesikken-satis-design.md)

## Global Constraints

- **Yama yok.** Dokunulan dosya gerekiyorsa baştan yazılır; mevcut şekil yolu tıkıyorsa şekil değişir.
  Bir şeyin etrafından dolaşmak — bozuk bir dosyaya hizadan yazmak, parametre listesini uzatmak —
  yamadır ve reddedilir.
- **Kod içindeki her yorum ve docblock İNGİLİZCE yazılır.** Repo geneli böyle. Alan terimleri (`fiş`, `kâr`, `has`, `milyem`, `₺`) İngilizce cümlenin içinde aynen kullanılır — çevrilmezler.
- **Commit mesajları da İNGİLİZCE.** Konu satırı ve gövde. Alan terimleri aynı kuralla İngilizce cümlenin içinde kalır.
- **Mobile-first, 375 px önce.** Her ekran `375×667` tarayıcıda doğrulanır; `scrollWidth === clientWidth`.
- **Angular 22 / PrimeNG 22.** `changeDetection: OnPush` **yazılmaz** — v22'de varsayılan.
- **i18n altı dosya, hiçbiri opsiyonel değil:** `Api/Resources/Localization/AppTranslations.{tr,en,de}.json` ve `angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`.
- **`core/api/` elle düzenlenmez.** Sözleşme değişince Orval yeniden üretilir (iki terminal).
- **Sözlük:** kur → `İşlem kuru`. Bir kavrama ikinci isim vermek hata sayılır.
- **`ITenantScoped` komutun üstünde durur, handler'ın değil.**
- Doğrulama çıtası: `dotnet build src/backend/Api` sıfır hata · `dotnet test src/backend/Tests` yeşil · `cd src/angular; npm run lint` yeni uyarı yok · `npm run build` başarılı.

---

## File Structure

**Yeni**

| Dosya | Sorumluluk |
| --- | --- |
| `src/backend/Domain/ExchangeRates/PureGoldRateSource.cs` | Bir kurun nereden geldiği. İki tablo da bunu saklar. |
| `src/backend/Application/Vaults/Common/PureGoldRates.cs` | Bir yazının mühürleneceği kurun **tek** sahibi. |
| `src/backend/Tests/Vaults/PureGoldRatesTests.cs` | Besleme–bildirim önceliği. |
| `src/backend/Tests/TestSupport/StubExchangeRateService.cs` | Elle yazılmış çift; repoda mock kütüphanesi yok. |
| `src/angular/src/app/shared/valuables/pure-gold-rate/pure-gold-rate.{ts,html}` | Gösterge ↔ giriş alanı. Üç ekranın ortak parçası. |
| `src/angular/src/app/shared/valuables/pure-gold-rate/pure-gold-rate.spec.ts` | Hangi hâle geçtiği ve sapma uyarısı. |

**Değişen**

| Dosya | Değişiklik |
| --- | --- |
| `Domain/Sales/SaleDocument.cs` | `PureGoldRateSource?` kolonu |
| `Domain/Vaults/VaultMovement.cs` | `PureGoldRateSource?` kolonu, `Stamp` onu yazar |
| `Domain/Vaults/MovementBasis.cs` | `MovementSeal` kaynağı taşır |
| `Infrastructure/Data/Configurations/{SaleDocument,VaultMovement}Configuration.cs` | kolon eşlemesi |
| `Application/Vaults/Common/VaultPosting.cs` | kuru `PureGoldRates`'ten alır |
| `Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs` | kur listesi alanı + bildirim |
| `Application/Vaults/RecordMovement/RecordVaultMovementCommand{,Validator}.cs` | tek kur alanı |
| `Application/CurrentAccounts/PostEntry/PostCurrentAccountEntryCommand{,Validator}.cs` | tek kur alanı |
| `Application/Common/Interfaces/Services/IExchangeRateService.cs` | son bilinen kur okuması |
| `Infrastructure/Services/ExchangeRates/ExchangeRateService.cs` | aynı okumanın gerçeklemesi |
| `Application/ExchangeRates/GetMetalGramRate/GetMetalGramRateQuery.cs` | DTO son bilineni de döner |
| `Application/DependencyInjection.cs` | `PureGoldRates` scoped |
| `features/pos/pos-screen/pos-screen.{ts,html}` | alt şeritte bileşen |
| `features/customers/.../collection dialog` | bileşen |
| `features/vaults/vault-movement-dialog/vault-movement-dialog.{ts,html}` | bileşen |

---

### Task 1: Kurun kaynağı saklanır

**Files:**
- Create: `src/backend/Domain/ExchangeRates/PureGoldRateSource.cs`
- Modify: `src/backend/Domain/Sales/SaleDocument.cs`, `src/backend/Domain/Vaults/VaultMovement.cs:70`
- Modify: `src/backend/Infrastructure/Data/Configurations/SaleDocumentConfiguration.cs:44`, `src/backend/Infrastructure/Data/Configurations/VaultMovementConfiguration.cs:20`

**Interfaces:**
- Produces: `PureGoldRateSource` (enum, `Feed = 1`, `Entered = 2`); `SaleDocument.PureGoldRateSource` ve `VaultMovement.PureGoldRateSource` (`PureGoldRateSource?`, private set)

- [ ] **Step 1: Enum**

```csharp
namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>Bir kaydın mühürlendiği has gram kurunun nereden geldiği.</summary>
/// <remarks>
/// <para><b>Sonradan hesaplanamaz.</b> Besleme geri gelir, satırlar birikir, ve "o an tazesi var
/// mıydı" sorusu geriye dönük cevapsız kalır. Yazılmazsa kaybolur.</para>
///
/// <para><c>bool</c> değil enum: iptal kaydı orijinalin mührünü taşır, kaynağını da taşımak
/// zorundadır — ve üçüncü bir kaynak çıktığı gün iki değerli bir alan yalan söylemeye başlar.</para>
/// </remarks>
public enum PureGoldRateSource
{
    /// <summary>Besleme verdi, tazelik penceresi içinde.</summary>
    Feed = 1,

    /// <summary>Besleme susmuştu; tezgâhtaki insan yazdı. Kim yazdığı satırın kendi aktör alanında.</summary>
    Entered = 2,
}
```

- [ ] **Step 2: `VaultMovement`'a kolon** — `VaultMovement.cs:70` civarındaki `PureGoldRate`'in hemen altına

```csharp
    /// <summary>
    /// <see cref="PureGoldRate"/> nereden geldi. Kur null ise bu da null.
    /// </summary>
    /// <remarks>
    /// Elle girilmiş bir kur beslemeden gelenle karıştırılamasın diye. Bu satırın kâr rakamları
    /// yazılmış bir sayıya dayanıyorsa okuyan bunu bilmelidir.
    /// </remarks>
    public PureGoldRateSource? PureGoldRateSource { get; private set; }
```

- [ ] **Step 3: `SaleDocument`'a kolon** — `PureGoldRate` özelliğinin hemen altına, aynı docblock ile (`fiş` diyerek)

- [ ] **Step 4: Konfigürasyon** — her iki dosyada ilgili `HasPrecision` satırının altına

```csharp
        // Enum, int olarak. Varsayılan yok: eski satırlarda kur da yok, kaynağı da.
        builder.Property(m => m.PureGoldRateSource).HasConversion<int>();
```

`SaleDocumentConfiguration` için aynı satır, `d =>` ile.

- [ ] **Step 5: Migration**

```bash
dotnet ef migrations add AddPureGoldRateSource --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
```

Üretilen dosyayı aç ve **iki `AddColumn` dışında bir şey içermediğini doğrula.** Fazlası varsa modelde istenmeyen bir sürüklenme var — devam etme.

- [ ] **Step 6: Derle ve uygula**

```bash
dotnet build src/backend/Api
dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api
```
Beklenen: sıfır hata, migration uygulanır.

- [ ] **Step 7: Commit**

```bash
git add src/backend/Domain src/backend/Infrastructure
git commit -m "feat(vaults,sales): bir kurun nereden geldiği kaydedilir"
```

---

### Task 2: Kurun tek sahibi

**Files:**
- Create: `src/backend/Application/Vaults/Common/PureGoldRates.cs`
- Create: `src/backend/Tests/TestSupport/StubExchangeRateService.cs`
- Create: `src/backend/Tests/Vaults/PureGoldRatesTests.cs`
- Modify: `src/backend/Application/DependencyInjection.cs:42`

**Interfaces:**
- Consumes: `PureGoldRateSource` (Task 1)
- Produces: `PureGoldRates.Declare(DisplayCurrency, decimal)`, `PureGoldRates.ForAsync(DisplayCurrency, CancellationToken) → ResolvedPureGoldRate?`, `readonly record struct ResolvedPureGoldRate(decimal Price, PureGoldRateSource Source)`

- [ ] **Step 1: Testteki çift** — `Tests/TestSupport/StubExchangeRateService.cs`

```csharp
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Has gram kurunu söyleyen, geri kalanına dokunulduğunda patlayan çift.
/// </summary>
/// <remarks>
/// Repoda mock kütüphanesi yok ve olmasın: elle yazılmış bir çift, hangi metodun gerçekten
/// çağrıldığını sessizce gizlemez. Kullanılmayanlar <see cref="NotSupportedException"/> atar, çünkü
/// bir gün biri onlardan birine dayanırsa test kırılarak söylemelidir.
/// </remarks>
internal sealed class StubExchangeRateService(decimal? gramRate) : IExchangeRateService
{
    public Task<MetalRate?> GetMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(gramRate is { } price ? new MetalRate(price, Provider.Harem) : null);

    public Task<PairSnapshot> GetPairSnapshotAsync(CurrencyCode symbol, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<MetalRatesResult> GetMetalRatesAsync(DisplayCurrency currency, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetConversionRatesAsync(
        DisplayCurrency target,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<Quote?> GetQuoteAsync(CurrencyCode symbol, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
```

> `Provider.Harem` yerine `Provider` enum'unda gerçekten bulunan ilk değeri kullan — `Domain/ExchangeRates/` altındaki enum'a bak. Task 8 bu sınıfa bir metot daha ekleyecek.

- [ ] **Step 2: Başarısız testler** — `Tests/Vaults/PureGoldRatesTests.cs`

```csharp
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// <b>Besleme konuşabildiği sürece tek yetkili odur.</b> İnsan rakamı yalnızca onun sessizliğinde
/// geçerlidir, ve o zaman damgalıdır.
/// </summary>
public class PureGoldRatesTests
{
    private static PureGoldRates Rates(decimal? feed) => new(new StubExchangeRateService(feed));

    [Fact]
    public async Task FeedWins_EvenWhenSomebodyTyped()
    {
        var rates = Rates(feed: 7_050m);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        var resolved = await rates.ForAsync(DisplayCurrency.TRY, default);

        // Canlı beslemeyi elle girilen bir sayının ezmesi, bu tasarımın kapatmayı reddettiği kapı.
        Assert.Equal(7_050m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Feed, resolved.Value.Source);
    }

    [Fact]
    public async Task InTheFeedsSilence_TheTypedFigureStands()
    {
        var rates = Rates(feed: null);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        var resolved = await rates.ForAsync(DisplayCurrency.TRY, default);

        Assert.Equal(7_100m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Entered, resolved.Value.Source);
    }

    [Fact]
    public async Task NeitherOne_IsNoAnswerAtAll()
    {
        var resolved = await Rates(feed: null).ForAsync(DisplayCurrency.TRY, default);

        Assert.Null(resolved);
    }

    /// <summary>
    /// Kur para birimine bağlı: ₺ fiş içindeki dolar tahsilatı doların has kurunu ister. Lira için
    /// yazılan rakam dolar satırını kurtarmaz.
    /// </summary>
    [Fact]
    public async Task ADeclarationBelongsToOneCurrency()
    {
        var rates = Rates(feed: null);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        Assert.Null(await rates.ForAsync(DisplayCurrency.USD, default));
    }

    [Fact]
    public async Task TheFeedIsAskedOncePerCurrency()
    {
        var stub = new CountingExchangeRateService(7_000m);
        var rates = new PureGoldRates(stub);

        await rates.ForAsync(DisplayCurrency.TRY, default);
        await rates.ForAsync(DisplayCurrency.TRY, default);

        // Bir fiş aynı para biriminde on satır taşır; on tur atmasın.
        Assert.Equal(1, stub.Calls);
    }

    private sealed class CountingExchangeRateService(decimal? gramRate) : StubExchangeRateService(gramRate)
    {
        public int Calls { get; private set; }

        public new Task<MetalRate?> GetMetalGramRateAsync(
            SettlementUnit metalUnit,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        )
        {
            Calls++;
            return base.GetMetalGramRateAsync(metalUnit, currency, cancellationToken);
        }
    }
}
```

> `StubExchangeRateService`'i `sealed` yapma ve `GetMetalGramRateAsync`'i `virtual` işaretle ki `CountingExchangeRateService` `override` edebilsin — `new` gizleme arayüz üzerinden çağrıldığında çalışmaz. Step 1'deki dosyayı buna göre düzelt.

- [ ] **Step 3: Testleri çalıştır, başarısız olduklarını gör**

```bash
dotnet test src/backend/Tests --filter "FullyQualifiedName~PureGoldRates"
```
Beklenen: derleme hatası — `PureGoldRates` yok.

- [ ] **Step 4: Sınıfı yaz**

```csharp
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>Bir yazının mühürleneceği has gram kuru, ve nereden geldiği.</summary>
public readonly record struct ResolvedPureGoldRate(decimal Price, PureGoldRateSource Source);

/// <summary>
/// Bir yazının mühürleneceği kurun <b>tek</b> sahibi.
/// </summary>
/// <remarks>
/// <para><b>Neden tek.</b> Fiş kendi okumasını yapıyordu, kasa kendi okumasını. Pratikte aynı anlık
/// görüntüye düşüyorlardı ama garanti yoktu — ve "bir soruya iki cevap" bu modülün tekrar tekrar
/// ürettiği hata. Tek okuma varsa iki rakam ayrışamaz.</para>
///
/// <para><b>Besleme konuşabildiği sürece tek yetkili odur.</b> Bildirilen rakam yalnızca onun
/// sessizliğinde kullanılır. Tersi, tezgâhtaki birinin kendi kurunu canlı beslemenin üstüne
/// yazabilmesi olurdu — ve kâr bu rakamdan hesaplanıyor.</para>
///
/// <para>İstek başına yaşar (scoped): bildirim de, önbellek de bir işleme aittir.</para>
/// </remarks>
internal sealed class PureGoldRates(IExchangeRateService exchangeRates)
{
    private readonly Dictionary<DisplayCurrency, decimal> _declared = [];
    private readonly Dictionary<DisplayCurrency, decimal?> _feed = [];

    /// <summary>
    /// Beslemenin sessizliğinde kullanılacak rakamı bildirir. İşlemin sahibi handler, yazmaya
    /// başlamadan önce çağırır.
    /// </summary>
    /// <remarks>
    /// Para birimi başına, çünkü kur para birimine bağlıdır: ₺ fiş içindeki dolar tahsilatı doların
    /// has kurunu ister ve o başka bir rakamdır.
    /// </remarks>
    public void Declare(DisplayCurrency currency, decimal rate) => _declared[currency] = rate;

    /// <summary>
    /// Bu yazının mühürleneceği kur, ya da <c>null</c> — ne besleme ne insan cevap verebiliyorsa.
    /// </summary>
    public async Task<ResolvedPureGoldRate?> ForAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        if (!_feed.TryGetValue(currency, out var fed))
        {
            fed = (
                await exchangeRates.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, currency, cancellationToken)
            )?.Price;

            // Null de önbelleklenir: bir an önce cevap veremeyen besleme, aynı işlem içinde fikir
            // değiştirmiş olmaz.
            _feed[currency] = fed;
        }

        if (fed is { } price and > 0m)
            return new ResolvedPureGoldRate(price, PureGoldRateSource.Feed);

        return _declared.TryGetValue(currency, out var declared) && declared > 0m
            ? new ResolvedPureGoldRate(declared, PureGoldRateSource.Entered)
            : null;
    }
}
```

- [ ] **Step 5: DI kaydı** — `Application/DependencyInjection.cs`, `VaultPosting` satırının hemen üstüne

```csharp
        // VaultPosting ve fiş handler'ı aynı örneği paylaşsın diye scoped: ikisi de aynı işlemin
        // kurunu okur, ve ayrı örnekler ayrı cevaplar demektir.
        services.AddScoped<Vaults.Common.PureGoldRates>();
```

- [ ] **Step 6: Testler geçsin**

```bash
dotnet test src/backend/Tests --filter "FullyQualifiedName~PureGoldRates"
```
Beklenen: 5 test geçer.

- [ ] **Step 7: Commit**

```bash
git add src/backend/Application src/backend/Tests
git commit -m "feat(vaults): bir yazının kuru tek yerde karara bağlanır"
```

---

### Task 3: Mühür kaynağı taşır

**Files:**
- Modify: `src/backend/Domain/Vaults/MovementBasis.cs`, `src/backend/Domain/Vaults/VaultMovement.cs` (`Stamp`)
- Modify: `src/backend/Tests/Vaults/CashPricesItselfTests.cs`

**Interfaces:**
- Consumes: `PureGoldRateSource` (Task 1)
- Produces: `MovementSeal(decimal? PureGoldRate, decimal? CostBasisPureGold, decimal? RealizedProfitPureGold = null, PureGoldRateSource? RateSource = null)`

- [ ] **Step 1: Başarısız test** — `CashPricesItselfTests.cs` sonuna

```csharp
    /// <summary>
    /// Mühür kurun kendisini taşıdığı gibi nereden geldiğini de taşır — yoksa elle girilmiş bir kur,
    /// beslemeden gelenden ayırt edilemez.
    /// </summary>
    [Fact]
    public void ASealCarriesWhereItsRateCameFrom()
    {
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.Cash(SettlementUnit.TRY),
            5_000m,
            VaultMovementType.Deposit,
            Bare
        );

        movement.Stamp(new MovementSeal(7_000m, null, null, PureGoldRateSource.Entered));

        Assert.Equal(PureGoldRateSource.Entered, movement.PureGoldRateSource);
    }

    /// <summary>Mühürlenemeyen hareket kaynak da taşımaz: olmayan bir kurun nereden gelmediği yazılmaz.</summary>
    [Fact]
    public void AnUnsealedMovementCarriesNoSourceEither()
    {
        var movement = VaultMovement.Create(
            VaultId,
            ValuableRef.ScrapGold(Karat.Karat22),
            20m,
            VaultMovementType.Deposit,
            Bare
        );

        movement.Stamp(new MovementSeal(7_000m, null, null, PureGoldRateSource.Feed));

        Assert.Null(movement.PureGoldRateSource);
    }
```

- [ ] **Step 2: Çalıştır, başarısız olduğunu gör**

```bash
dotnet test src/backend/Tests --filter "FullyQualifiedName~CashPricesItself"
```
Beklenen: derleme hatası — `MovementSeal` dört parametre almıyor.

- [ ] **Step 3: `MovementSeal`'e alan ekle** — `MovementBasis.cs`

```csharp
/// <param name="RateSource">
/// <paramref name="PureGoldRate"/> nereden geldi. Kur yoksa anlamsız, ve <c>Stamp</c> zaten hiçbir
/// şey yazmaz.
/// </param>
public readonly record struct MovementSeal(
    decimal? PureGoldRate,
    decimal? CostBasisPureGold,
    decimal? RealizedProfitPureGold = null,
    PureGoldRateSource? RateSource = null
);
```

Aynı dosyada `CarriedFrom` orijinalin kaynağını da kopyalar:

```csharp
    public static MovementBasis CarriedFrom(VaultMovement original) =>
        new()
        {
            Carried = new MovementSeal(
                original.PureGoldRate,
                original.CostBasisPureGold,
                original.RealizedProfitPureGold is { } earned ? -earned : null,
                original.PureGoldRateSource
            ),
        };
```

- [ ] **Step 4: `Stamp` kaynağı yazsın** — `VaultMovement.Stamp` içinde `PureGoldRate = rate;` satırının hemen altına

```csharp
        PureGoldRateSource = seal.RateSource;
```

- [ ] **Step 5: Testler geçsin**

```bash
dotnet test src/backend/Tests
```
Beklenen: tamamı yeşil (mevcut testler `MovementSeal`'i üç parametreyle kuruyor; dördüncü opsiyonel olduğu için derlenirler).

- [ ] **Step 6: Commit**

```bash
git add src/backend/Domain src/backend/Tests
git commit -m "feat(vaults): mühür kurun kaynağını da taşır"
```

---

### Task 4: `VaultPosting` kuru tek sahipten alır

**Files:**
- Modify: `src/backend/Application/Vaults/Common/VaultPosting.cs`

**Interfaces:**
- Consumes: `PureGoldRates.ForAsync` (Task 2), `MovementSeal.RateSource` (Task 3)

- [ ] **Step 1: Bağımlılığı değiştir** — sınıf başlığı

```csharp
internal sealed class VaultPosting(IApplicationDbContext context, PureGoldRates rates)
```

`IExchangeRateService` import'u ve `_rates` sözlüğü **silinir** — önbellek artık `PureGoldRates`'in içinde ve orada tek kopya.

- [ ] **Step 2: `RateForAsync`'i sil, `SealAsync`'i yeniden yaz**

```csharp
    /// <summary>
    /// Bugünün mührü: has gram kuru, nereden geldiği, ve hareketin has cinsinden maliyeti.
    /// </summary>
    /// <remarks>
    /// Kur <see cref="PureGoldRates"/>'ten gelir — fişin okuduğu yerin aynısı, ki fiş ile onun
    /// yazdığı kasa hareketleri farklı rakam taşıyamasın. Sterlinle fiyatlanmış bir hareket hâlâ
    /// mühür almaz: fiyatlama motorunun o çift için karşılığı yok ve uydurulmuş bir kur, doldurduğu
    /// boşluktan kötüdür.
    /// </remarks>
    private async Task<MovementSeal> SealAsync(
        VaultMovement movement,
        decimal? standardAmount,
        CancellationToken cancellationToken
    )
    {
        if (movement.ValuationCurrency?.ToDisplayCurrency() is not { } currency)
            return default;

        if (await rates.ForAsync(currency, cancellationToken) is not { } resolved)
            return default;

        return new MovementSeal(
            resolved.Price,
            standardAmount is { } standard ? VaultMovement.InPureGold(standard, resolved.Price) : null,
            RateSource: resolved.Source
        );
    }
```

- [ ] **Step 3: Derle**

```bash
dotnet build src/backend/Api
```
Beklenen: sıfır hata. Hata varsa `IExchangeRateService`'e başka bir yerden dayanılıyordur — o çağrıyı da `rates` üzerinden geçir, ikinci bir okuma bırakma.

- [ ] **Step 4: Tüm testler**

```bash
dotnet test src/backend/Tests
```
Beklenen: yeşil.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application
git commit -m "refactor(vaults): kasa kuru tek sahipten okur"
```

---

### Task 5: Fiş kuru taşır ve bildirir

**Files:**
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs:36` (record), `:165-172` (çözümleme)
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommandValidator.cs`

**Interfaces:**
- Consumes: `PureGoldRates` (Task 2)
- Produces: `PureGoldRateInput(DisplayCurrency Currency, decimal Rate)`; `CompleteSaleDocumentCommand.PureGoldRates` (`IReadOnlyList<PureGoldRateInput>?`)

- [ ] **Step 1: Girdi tipi ve komut alanı** — `CompleteSaleDocumentCommand.cs`, komut record'unun hemen üstüne

```csharp
/// <summary>Tezgâhtaki insanın yazdığı has gram kuru, bir para birimi için.</summary>
/// <remarks>
/// Liste, çünkü bir fiş birden çok para birimi taşıyabilir: ₺ yazılmış bir fişin içindeki dolar
/// tahsilatı doların has kurunu ister ve o başka bir rakamdır. Besleme konuşabiliyorsa hepsi yok
/// sayılır — bu alan yalnızca sessizlikte okunur.
/// </remarks>
public sealed record PureGoldRateInput(DisplayCurrency Currency, decimal Rate);
```

Komut record'una son parametre olarak:

```csharp
    /// <summary>
    /// Besleme susmuşsa tezgâhın yazdığı kur(lar). Besleme konuşabiliyorsa yok sayılır.
    /// </summary>
    IReadOnlyList<PureGoldRateInput>? PureGoldRates = null
```

- [ ] **Step 2: Bildir ve tek sahipten oku** — `:165-172` arasındaki blok tamamen değişir

```csharp
        // Tezgâhın yazdığı rakam(lar) önce bildirilir; hangisinin geçerli olduğuna PureGoldRates karar
        // verir. Besleme konuşabiliyorsa bunlar okunmaz bile.
        foreach (var entered in request.PureGoldRates ?? [])
            rates.Declare(entered.Currency, entered.Rate);

        // Kurun yokluğu burada ölümcül değil: bir kâr sütunu boş kalabilir. Ölümcül olan, kasaya
        // maliyeti bilinmeyen bir şeyin girmesi — onu VaultPosting reddeder.
        var resolved = await rates.ForAsync(request.Currency, cancellationToken);
        var pureGoldRate = resolved?.Price;
```

Handler'ın yapıcısına `PureGoldRates rates` eklenir; `IExchangeRateService` yalnızca başka bir yerde kullanılıyorsa kalır.

`SaleDocument.Complete` çağrısına `resolved?.Source` geçir ve `SaleDocument` onu `PureGoldRateSource = ...` olarak yazsın (Task 1'de eklenen kolon).

- [ ] **Step 3: Validator kuralı** — `CompleteSaleDocumentCommandValidator.cs`

```csharp
        // Sıfır kur, kur değildir: bölen olarak kullanılıyor ve sıfırla mühürlenen bir fiş her
        // rakamını kaybeder. Yokluğu geçerli — besleme konuşuyorsa bu alan hiç doldurulmaz.
        RuleForEach(x => x.PureGoldRates)
            .Must(entered => entered.Rate > 0m)
            .When(x => x.PureGoldRates is not null)
            .WithName(localizer["PropertyName.Rate"]);
```

`PropertyName.Rate` anahtarı üç backend dosyasında yoksa ekle: `tr` `"Kur"`, `en` `"Rate"`, `de` `"Kurs"`.

- [ ] **Step 4: Derle ve testler**

```bash
dotnet build src/backend/Api && dotnet test src/backend/Tests
```
Beklenen: sıfır hata, testler yeşil.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application src/backend/Api/Resources
git commit -m "feat(pos): fiş, beslemenin sessizliğinde kuru taşır"
```

---

### Task 6: Kasa girişi ve cari tahsilat kuru taşır

**Files:**
- Modify: `src/backend/Application/Vaults/RecordMovement/RecordVaultMovementCommand.cs`, `.../RecordVaultMovementCommandValidator.cs`
- Modify: `src/backend/Application/CurrentAccounts/PostEntry/PostCurrentAccountEntryCommand.cs:41-50`, ilgili validator

**Interfaces:**
- Consumes: `PureGoldRates` (Task 2)
- Produces: her iki komutta `decimal? PureGoldRate`

- [ ] **Step 1: İki komuda alan** — her ikisinin record'una son parametre

```csharp
    /// <summary>
    /// The has gram rate the counter typed, for a write happening while the feed cannot answer.
    /// Ignored entirely whenever the feed can.
    /// </summary>
    /// <remarks>
    /// One figure rather than the fiş's list: these two operations each move exactly one currency,
    /// so there is nothing to disambiguate.
    /// </remarks>
    decimal? PureGoldRate = null
```

- [ ] **Step 2: İki handler'da bildir** — `vaultPosting.ApplyAsync` çağrısından **önce**

```csharp
        // Before anything reaches the drawer: VaultPosting resolves through this same scoped
        // instance, so a rate declared here reaches the movement it writes. Declared after, it
        // would silently do nothing.
        if (request.PureGoldRate is { } entered)
            rates.Declare(currency, entered);
```

`RecordVaultMovementCommandHandler` için `currency` tenant'ın görüntü para birimidir; `PostCurrentAccountEntryCommandHandler` için `request.Unit.ToDisplayCurrency()`. Her iki handler'ın yapıcısına `PureGoldRates rates` eklenir.

- [ ] **Step 3: İki validator kuralı** — her ikisine

```csharp
        // Zero is not a rate, and below zero is not a number anybody typed on purpose.
        RuleFor(x => x.PureGoldRate)
            .GreaterThan(0)
            .When(x => x.PureGoldRate is not null)
            .WithName(localizer["PropertyName.Rate"]);
```

- [ ] **Step 4: Derle ve testler**

```bash
dotnet build src/backend/Api && dotnet test src/backend/Tests
```

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application
git commit -m "feat(vaults,cari): elle giriş ve tahsilat da kuru taşır"
```

---

### Task 7: Ekran son bilinen kuru ve tazeliğini okuyabilsin

**Files:**
- Modify: `src/backend/Application/Common/Interfaces/Services/IExchangeRateService.cs`
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateService.cs`
- Modify: `src/backend/Application/ExchangeRates/GetMetalGramRate/GetMetalGramRateQuery.cs`
- Modify: `src/backend/Tests/TestSupport/StubExchangeRateService.cs`

**Interfaces:**
- Produces: `IExchangeRateService.GetLastKnownMetalGramRateAsync(SettlementUnit, DisplayCurrency, CancellationToken) → LastKnownMetalRate?`; `LastKnownMetalRate(decimal Price, DateTimeOffset AsOf)`; `MetalGramRateDto(decimal? GramRate, string? Provider, decimal? LastKnown, DateTimeOffset? LastKnownAsOf)`

- [ ] **Step 1: Arayüze okuma ekle** — `IExchangeRateService.cs`

```csharp
    /// <summary>
    /// This pair's <b>newest</b> reading, whatever its age — or null if one was never written.
    /// </summary>
    /// <remarks>
    /// <para><b>To show, never to price.</b> <see cref="GetMetalGramRateAsync"/> refuses a row outside
    /// the freshness window, and it is right to: sealing quietly at a stale rate is the fault this
    /// module closed. But that left the screen unable to tell "no rate" from "a rate, but stale", so
    /// when the feed went silent it had nothing to offer the jeweler but an empty box.</para>
    ///
    /// <para>What comes back here is a suggestion the write path never reads. The screen shows it
    /// beside its age and a person confirms it. That confirmation — a stale figure a human accepted
    /// versus one used behind their back — is this method's whole reason to exist.</para>
    /// </remarks>
    Task<LastKnownMetalRate?> GetLastKnownMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    );
```

`Application/Common/Models/RateResults.cs` içine:

```csharp
/// <summary>A pair's newest reading, and the moment it was read.</summary>
public sealed record LastKnownMetalRate(decimal Price, DateTimeOffset AsOf);
```

- [ ] **Step 2: Gerçekleme** — `ExchangeRateService.cs`

Mevcut `GetMetalGramRateAsync`'in yaptığı sembol eşlemesini aynen kullan, ama satırı `RateStore` anlık görüntüsünden değil doğrudan tablodan, **penceresiz** oku:

```csharp
    public async Task<LastKnownMetalRate?> GetLastKnownMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        if (!metalUnit.IsMetal() || CodeFor(metalUnit, currency) is not { } code)
            return null;

        var row = await dbContext
            .ExchangeRates.AsNoTracking()
            .Where(r => r.CurrencyCode == code && r.BuyingPrice > 0m)
            .OrderByDescending(r => r.RateDate)
            .Select(r => new { r.BuyingPrice, r.RateDate })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null ? null : new LastKnownMetalRate(row.BuyingPrice, row.RateDate);
    }
```

`CodeFor` mevcut `GetMetalGramRateAsync` içindeki sembol seçimini adlandırılmış bir yardımcıya çıkararak elde edilir — **iki yerde iki eşleme bırakma**, o tam olarak bu dosyanın docblock'unun uyardığı hata.

- [ ] **Step 3: DTO ve handler** — `GetMetalGramRateQuery.cs`

```csharp
/// <param name="GramRate">
/// The rate usable right now. <c>null</c> means the feed has gone silent — the write path cannot use
/// one either, and this is exactly the state where the screen must open its input.
/// </param>
/// <param name="LastKnown">
/// The newest reading, whatever its age. A suggestion only: no price is ever computed from it.
/// </param>
/// <param name="LastKnownAsOf">When that reading was taken. The screen prints its age beside it.</param>
public sealed record MetalGramRateDto(
    decimal? GramRate,
    string? Provider,
    decimal? LastKnown,
    DateTimeOffset? LastKnownAsOf
);
```

Handler:

```csharp
        var rate = await exchangeRates.GetMetalGramRateAsync(request.Unit, request.Currency, cancellationToken);
        var lastKnown = await exchangeRates.GetLastKnownMetalGramRateAsync(
            request.Unit,
            request.Currency,
            cancellationToken
        );

        return Result.Success(
            new MetalGramRateDto(rate?.Price, rate?.Source.ToString(), lastKnown?.Price, lastKnown?.AsOf)
        );
```

> **Spec'ten sapma, bilerek:** spec `IsFresh` adında ayrı bir alan öneriyordu. Gerek yok — `GramRate is not null` tam olarak onu söylüyor, ve bir alanın iki anlama gelmesi yerine iki alan iki şey söylüyor.

- [ ] **Step 4: Çifti güncelle** — `StubExchangeRateService`'e yeni metodun gerçeklemesi (ctor'a `DateTimeOffset? asOf = null` alarak; null ise `null` döner)

- [ ] **Step 5: Derle ve testler**

```bash
dotnet build src/backend/Api && dotnet test src/backend/Tests
```

- [ ] **Step 6: Commit**

```bash
git add src/backend
git commit -m "feat(exchange-rates): ekran son bilinen kuru ve tazeliğini okuyabilir"
```

---

### Task 8: İstemciyi yeniden üret

**Files:**
- Modify: `src/angular/src/app/core/api/**` (üretilir, elle dokunulmaz)

- [ ] **Step 1: İki terminal**

Terminal 1 — `Now listening on: http://localhost:5122` yazana kadar bekle:
```bash
cd src/backend/Api && dotnet run
```
Terminal 2 — ancak backend dinlemeye başladıktan sonra:
```bash
cd src/angular && npm run api
```

- [ ] **Step 2: Sözleşmenin geldiğini doğrula**

```bash
grep -rn "lastKnown\|pureGoldRate" src/angular/src/app/core/api/models/ | head
```
Beklenen: `metalGramRateDto.ts` içinde `lastKnown` ve `lastKnownAsOf`; komut modellerinde `pureGoldRate`.

- [ ] **Step 3: Commit**

```bash
git add src/angular/src/app/core/api
git commit -m "chore(api): regenerate the client"
```

---

### Task 9: `app-pure-gold-rate`

**Files:**
- Create: `src/angular/src/app/shared/valuables/pure-gold-rate/pure-gold-rate.ts`, `.../pure-gold-rate.html`, `.../pure-gold-rate.spec.ts`
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

**Interfaces:**
- Consumes: `MetalGramRateDto` (Task 8)
- Produces: `<app-pure-gold-rate [currency]="…" [(rate)]="…" />` — `rate` besleme taze iken beslemenin rakamı, sustuğunda kullanıcının yazdığı; `null` iken kaydetme engellenmeli

- [ ] **Step 1: i18n anahtarları** — üç dosyaya, mevcut bir `sale.*` satırının yanına, alfabetik sırayı bozmadan yerinde ekle

| Anahtar | tr-TR | en-US | de-DE |
| --- | --- | --- | --- |
| `rate.transaction` | `İşlem kuru` | `Transaction rate` | `Transaktionskurs` |
| `rate.perGram` | `has gram` | `per fine gram` | `je Feingramm` |
| `rate.feedDown` | `Kur beslemesi yok` | `No rate feed` | `Kein Kursfeed` |
| `rate.enterIt` | `İşlem kuru (has gram)` | `Transaction rate (fine gram)` | `Transaktionskurs (Feingramm)` |
| `rate.lastKnown` | `Son bilinen: {{rate}} · {{at}}` | `Last known: {{rate}} · {{at}}` | `Zuletzt bekannt: {{rate}} · {{at}}` |
| `rate.farFromLastKnown` | `Son bilinen kurdan %{{percent}} sapıyor. Emin misin?` | `{{percent}}% away from the last known rate. Are you sure?` | `{{percent}} % vom zuletzt bekannten Kurs entfernt. Sicher?` |
| `rate.noneAtAll` | `Bu para birimi için hiç kur kaydı yok. Rakamı sen yazmalısın.` | `No rate has ever been recorded for this currency. You must enter it.` | `Für diese Währung wurde nie ein Kurs erfasst. Bitte selbst eingeben.` |

- [ ] **Step 2: Başarısız test** — `pure-gold-rate.spec.ts`

```ts
import { describe, expect, it } from 'vitest';
import { deviationPercent, needsEntry } from './pure-gold-rate';

describe('pure gold rate', () => {
  it('is a display while the feed can answer', () => {
    expect(needsEntry({ gramRate: 7000, provider: 'Harem', lastKnown: 7000, lastKnownAsOf: null })).toBe(false);
  });

  it('becomes an input the moment the feed goes silent', () => {
    expect(needsEntry({ gramRate: null, provider: null, lastKnown: 7000, lastKnownAsOf: null })).toBe(true);
  });

  it('still asks when nothing was ever recorded', () => {
    expect(needsEntry({ gramRate: null, provider: null, lastKnown: null, lastKnownAsOf: null })).toBe(true);
  });

  it('measures how far a typed figure is from the last known one', () => {
    expect(deviationPercent(7000, 7350)).toBe(5);
    expect(deviationPercent(7000, 70000)).toBe(900);
  });

  // The warning fires above a threshold; there must be no such thing as dividing by zero here.
  it('has nothing to compare against when nothing is known', () => {
    expect(deviationPercent(null, 7000)).toBeNull();
    expect(deviationPercent(0, 7000)).toBeNull();
  });
});
```

- [ ] **Step 3: Çalıştır, başarısız olduğunu gör**

```bash
cd src/angular && npx vitest run src/app/shared/valuables/pure-gold-rate
```
Beklenen: modül bulunamadı.

- [ ] **Step 4: Bileşeni yaz**

`pure-gold-rate.ts` — saf yardımcılar dışa aktarılır (test onları çağırır), bileşen `rxResource` ile `getMetalGramRate` okur, `valueOr` ile güvenli okur, `model<number | null>` ile kuru dışarı verir. `changeDetection` **yazma**. `host: { class: 'flex flex-col gap-1' }`.

```ts
export const DEVIATION_WARNING_PERCENT = 10;

/** Beslemenin cevap veremediği her hâl — hiç kayıt olmaması dâhil — insanın yazması gereken hâldir. */
export function needsEntry(dto: MetalGramRateDto | null): boolean {
  return dto === null || dto.gramRate === null;
}

/** Yazılan rakamın son bilinenden yüzde kaç saptığı; karşılaştıracak bir şey yoksa null. */
export function deviationPercent(lastKnown: number | null, entered: number): number | null {
  if (lastKnown === null || lastKnown <= 0) return null;
  return Math.round((Math.abs(entered - lastKnown) / lastKnown) * 100);
}
```

`pure-gold-rate.html` — iki hâl, 375 px önce:

```html
@if (needsInput()) {
  <p-message severity="warn" class="w-full">{{ t('rate.feedDown') }}</p-message>

  <p-floatlabel variant="on">
    <p-inputnumber
      [locale]="locale"
      inputId="pureGoldRate"
      [(ngModel)]="rate"
      mode="currency"
      [currency]="currency()"
      currencyDisplay="narrowSymbol"
      [minFractionDigits]="2"
      [maxFractionDigits]="2"
      [min]="0"
      fluid
    />
    <label for="pureGoldRate">{{ t('rate.enterIt') }}</label>
  </p-floatlabel>

  @if (lastKnown(); as known) {
    <p class="text-muted-color text-sm">
      {{ t('rate.lastKnown', { rate: known.rate, at: known.at }) }}
    </p>
  } @else {
    <p class="text-muted-color text-sm">{{ t('rate.noneAtAll') }}</p>
  }

  @if (deviation(); as percent) {
    <p class="text-accent-error text-sm">{{ t('rate.farFromLastKnown', { percent }) }}</p>
  }
} @else {
  <div class="flex items-center justify-between gap-3">
    <span class="text-muted-color text-sm">{{ t('rate.transaction') }}</span>
    <span class="text-sm tabular-nums">
      {{ rate() | settlement: currency() }} <span class="text-muted-color">{{ t('rate.perGram') }}</span>
    </span>
  </div>
}
```

- [ ] **Step 5: Testler geçsin**

```bash
cd src/angular && npx vitest run src/app/shared/valuables/pure-gold-rate
```
Beklenen: 5 test geçer.

- [ ] **Step 6: Commit**

```bash
git add src/angular
git commit -m "feat(shared): the transaction rate asks when the feed is silent, shows when it is not"
```

---

### Task 10: Üç ekran bileşeni kullanır

**Files:**
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.{ts,html}`
- Modify: `src/angular/src/app/features/vaults/vault-movement-dialog/vault-movement-dialog.{ts,html}`
- Modify: cari tahsilat penceresi (`grep -rn "postEntry\|PostCurrentAccountEntry" src/angular/src/app/features/customers` ile bul)

**Interfaces:**
- Consumes: `<app-pure-gold-rate>` (Task 9), komut alanları (Task 5, 6)

- [ ] **Step 1: POS alt şeridi** — `Kalan` satırının hemen altına

```html
<app-pure-gold-rate [currency]="currency()" [(rate)]="pureGoldRate" />
```

`pos-screen.ts`: `protected readonly pureGoldRate = signal<number | null>(null);` ve tamamlama komutuna

```ts
  pureGoldRates: this.pureGoldRate() === null ? null : [{ currency: this.currency(), rate: this.pureGoldRate()! }],
```

- [ ] **Step 2: `Fişi tamamla` kur boşken pasif**

```ts
  /** Kuru olmayan fiş mühürlenemez; düğmeyi kapatmak alışverişi kapatmak değil, tek rakamı istemek. */
  protected readonly canComplete = computed(() => this.pureGoldRate() !== null && …);
```

- [ ] **Step 3: `vault-movement-dialog`** — `Gram giriş değeri` bloğunun altına, `@if (needsValue())` içinde

```html
<app-pure-gold-rate [currency]="currency()" [(rate)]="pureGoldRate" />
```
Komuta `pureGoldRate: this.pureGoldRate()` eklenir.

- [ ] **Step 4: Cari tahsilat penceresi** — tutar alanının altına aynı bileşen, komuta aynı alan

- [ ] **Step 5: Lint ve build**

```bash
cd src/angular && npm run lint && npm run build
```
Beklenen: yeni uyarı yok, build başarılı.

- [ ] **Step 6: Commit**

```bash
git add src/angular
git commit -m "feat(pos,vaults,cari): all three counters show the rate, and ask for it in silence"
```

---

### Task 11: 375 px'te gerçek tarayıcıda doğrula

**Files:** yok — doğrulama

- [ ] **Step 1: Beslemeyi bilerek sustur**

`src/backend/Api/appsettings.Development.json` içinde `MaxRateAgeMinutes` değerini `1` yap, backend'i yeniden başlat. **Değeri geri almayı unutma** (`14400`).

- [ ] **Step 2: Tarayıcı, 375×667**

1. `/sales` → alt şeritte `Kur beslemesi yok` + giriş alanı, `Son bilinen: ₺7.000,00 · 31.08 23:55`
2. Alan boşken `Fişi tamamla` pasif
3. `70000` yaz → `%900 sapıyor` uyarısı çıkar ama **düğme açık kalır**
4. `7100` yaz → fiş tamamlanır
5. Fiş ekranı `İşlem kuru ₺7.100,00` ve **kur elle girildi** ibaresi gösterir
6. `Kasam → Hareket Ekle` → hurda girişinde aynı alan
7. Müşteri kartı → tahsilat → aynı alan
8. Her adımda `document.documentElement.scrollWidth === clientWidth`

- [ ] **Step 3: Ayarı geri al ve normal akışı doğrula**

`MaxRateAgeMinutes: 14400`, yeniden başlat. Aynı üç ekranda alan **görünmez**, yerinde tek satır `İşlem kuru · ₺7.000,00 has gram` yazar.

- [ ] **Step 4: Tam doğrulama**

```bash
dotnet build src/backend/Api
dotnet test src/backend/Tests
cd src/angular && npm run lint && npm run build && npm test
```

- [ ] **Step 5: `update-reference` skill'ini çalıştır**

`docs/pos/VAULT-CASH-SYSTEM.md` ve `docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md` bu değişiklikten sonra yanlış bir şey söylüyor mu, ve kod hiçbir dokümanın söylemediği bir kural mı taşıyor — skill'in kendi ölçütüyle karar ver. Hiçbiri yanlış değilse **hiçbir şey yazma ve öyle söyle.**

- [ ] **Step 6: Commit**

```bash
git add -A
git commit -m "docs(pos): trade during a feed outage"
```

---

## Self-Review

**Spec kapsamı.** Spec'in her bölümünün karşılığı var: *1 · tek sahip* → Task 2, 4 · *1b · okuma tarafı* → Task 7 · *2 · kaynak kaydedilir* → Task 1, 3 · *3 · üç ekran tek bileşen* → Task 9, 10 · *uç durumlar* → Task 2 (besleme kazanır), Task 5-6 (kur ≤ 0), Task 3 (iptal kaynağı taşır), Task 9 (sapma uyarır, engellemez) · *testler* → Task 2, 3, 9, 11.

**Bilerek yapılan bir sapma:** spec `PureGoldRateDto(Rate, AsOf, IsFresh)` öneriyordu; plan `MetalGramRateDto`'yu `(GramRate, Provider, LastKnown, LastKnownAsOf)` olarak genişletiyor. Sebep: mevcut endpoint ve DTO **zaten var** (`GET /api/ExchangeRates/gram-rate`), ve `GramRate is not null` `IsFresh`'in söylediğini zaten söylüyor. Bir alanın iki anlama gelmesi yerine iki alan iki şey söylüyor. Task 7 Step 3'te de yazılı.

**Tip tutarlılığı.** `PureGoldRateSource` (Task 1) → `MovementSeal.RateSource` (Task 3) → `ResolvedPureGoldRate.Source` (Task 2) → `SaleDocument.PureGoldRateSource` / `VaultMovement.PureGoldRateSource` (Task 1). Komut alanı fişte `IReadOnlyList<PureGoldRateInput>? PureGoldRates` (Task 5), diğer ikisinde `decimal? PureGoldRate` (Task 6) — **bilerek farklı**, çünkü yalnızca fiş çok para birimli olabilir; Task 5 ve 6 bunu ikisi de yazıyor.

**Kapsanmayan, ve iddia edilmiyor.** Üç ekrandan üç komuta giden uçtan uca yol birim testiyle kapanmıyor: `src/backend/Tests` içinde handler test altyapısı yok. Azaltıcı önlemler kuru tek bir sınıfın çözmesi ve Task 11'in tarayıcı adımı.
