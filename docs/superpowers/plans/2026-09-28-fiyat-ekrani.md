# Fiyat Ekranı (Faz 1) — Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kuyumcunun mağaza TV'sinde, POS'la aynı motordan gelen kendi alış/satış fiyatlarını canlı gösteren, telefondan eşleştirilen ve yönetilen bir fiyat ekranı.

**Architecture:** Ekran bir `PriceScreen` satırıdır; TV onu 6 haneli kodla eşleşir ve yalnızca `/api/PriceScreens/screen` yoluna giden ayrı bir çerez şemasıyla (`PriceScreen`) kimlik kazanır. Fiyatlar her iki taraf için `IValuationService.ValueAsync`'ten gelir, kiracı başına 3 sn önbelleklenir ve SSE ile 3 sn'lik döngüde, yalnızca değişince itilir. Döviz satırları kiracının yasal uyarı onayına bağlıdır; döviz alış/satış farkı motorun içindedir, yani kasa da aynı fiyatı kullanır.

**Tech Stack:** .NET 10 Minimal API, EF Core, MediatR, HybridCache (`ICacheService`), `TypedResults.ServerSentEvents`, cookie auth · Angular 22 (zoneless, signals, Signal Forms), PrimeNG 22, Tailwind v4, Orval.

**Spec:** GitHub issue [#242](https://github.com/Noktacode/KuyumSmart-Saas/issues/242) — Faz 1 kapsamı, kararlar ve kabul kriterleri orada. Bu plan onu uygular.

## Global Constraints

- Ürün dili: kullanıcıya görünen metinde **"mağaza"**, asla "dükkân".
- Commit mesajları **İngilizce**, conventional (`feat(price-screens): …`), sonunda `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- `DisplayCurrency` bu kod tabanında "fiyatın gösterildiği para birimi" demek. Yeni kavramın adı **`PriceScreen`**; "Display" kelimesi kullanılmaz.
- TV'ye giden yükte **yalnızca son fiyatlar** olur: milyem, marj, has gram, maliyet asla.
- Bir uç noktada **iki kimlik şeması asla birlikte listelenmez** (ASP.NET kimlikleri birleştirir → rol birleşmesi).
- Ekran uç noktaları asla **401 → /login** ya da **402 → /payment** yönlendirmesine düşmemeli (frontend interceptor'ları).
- Hata kodları `{Entity}.{Feature}.{ErrorType}`, `DeveloperMessage` İngilizce, her kod `AppTranslations.{tr,en,de}.json`'da (ErrorTranslationTests bunu zorlar).
- Yeni her i18n anahtarı 3 frontend dosyasında da (`tr-TR`, `en-US`, `de-DE`), düz (flat) anahtar, alfabetik.
- Kur penceresi: `MaxRateAgeMinutes` **20** (hafta sonu Harem 15 dk'da bir yazıyor; ölçüm issue'da).
- Mobil önce: yönetim ekranı 375×667'de tamamlanabilir olmalı. TV 1920×1080 ve 1080×1920.
- `src/angular/src/app/core/api/` elle düzenlenmez; backend sözleşmesi değişince `npm run api` ile yeniden üretilir (backend ayrı terminalde çalışırken).

## Review Focus

1. **Eşleşmemiş ya da kaldırılmış TV açılışta** — snapshot 401/404 döner; TV login'e değil eşleştirme koduna gitmeli, çerez temizlenmeli. → Task 7 (sign-out on NotFound), Task 12 (interceptor muafiyeti + state machine testi).
2. **Başka kiracının ekran id'si çereze yazılmış gibi bir istek** — kiracı filtresi `screen_id`'yi başka kiracıda bulamaz → 404. → Task 6 SQL testi `AScreenIsOnlyEverReadInItsOwnShop`.
3. **Kur beslemesi 20 dk'dan uzun susar** — motor null döner, satır "Fiyat için sorunuz" olur, TV çökmez. → Task 6 `Compose_KeepsAnUnquotedRow_Empty` + Task 12 row rendering.
4. **İnternet kopar, SSE sessizleşir** — 60 sn ping/board gelmezse bütün rakamlar gizlenir, bağlantı geri gelince kendiliğinden düzelir. → Task 12 `isStale` birim testi.
5. **Döviz onayı olmadan döviz satırı** — `VisibleAssets` içinde `CASH:USD` olsa bile onay yoksa satır çıkmaz. → Task 6 `Compose_HidesCurrencies_WithoutConsent`.

---

## Dosya haritası

**Backend — yeni**
| Dosya | Sorumluluk |
| --- | --- |
| `Domain/PriceScreens/PriceScreen.cs` | Varlık + `PriceScreenTheme` |
| `Domain/PriceScreens/PriceScreenErrors.cs` | Hata kodları |
| `Domain/PriceScreens/PriceScreenDefaults.cs` | Yeni ekranın varsayılan kalemleri |
| `Domain/Valuables/TenantCurrencyRate.cs` | Döviz alış/satış farkı satırı |
| `Infrastructure/Data/Configurations/PriceScreenConfiguration.cs`, `TenantCurrencyRateConfiguration.cs` | EF |
| `Application/PriceScreens/Common/IPriceScreenPairings.cs` | Eşleştirme sözleşmesi + kayıtlar |
| `Application/PriceScreens/Common/PriceScreenDtos.cs` | TV ve yönetim DTO'ları |
| `Application/PriceScreens/Common/PriceScreenSheet.cs` | Ekran ayarının önbellekli okuyucusu |
| `Application/PriceScreens/Common/PriceScreenQuotes.cs` | Kiracı başına 3 sn önbellekli iki taraflı fiyatlar |
| `Application/PriceScreens/GetScreen/{GetPriceScreenQuery,PriceScreenBoard}.cs` | TV'nin okuduğu tek sorgu + saf birleştirme |
| `Application/PriceScreens/{OpenPairing,CompletePairing,Pair,Update,Delete,Touch,GetScreens}/…` | Komut/sorgular |
| `Application/Tenants/UpdatePriceScreenCurrencies/…`, `Application/Tenants/Logo/…` | Döviz onayı, logo |
| `Application/Common/Interfaces/Storage/ITenantLogoStorage.cs` | Logo depolama sözleşmesi |
| `Application/Valuables/Common/PriceBoardCatalog.cs` | Panonun kalem listesi (POS ile ortak) |
| `Infrastructure/Services/PriceScreens/PriceScreenPairings.cs` | Bellek içi eşleştirme deposu |
| `Infrastructure/Services/Images/TenantLogoStorage.cs` | Logo: çöz → 512 px WebP → S3 |
| `Infrastructure/Authentication/PriceScreenAuthentication.cs` | Şema, çerez, principal |
| `Api/Endpoints/PriceScreens.cs`, `Api/Common/PriceScreenStream.cs` | Uç noktalar, SSE döngüsü |
| `Tests/PriceScreens/*`, `Tests/Valuables/CashRateTests.cs`, `Tests/TestSupport/{ManualTimeProvider,PassThroughCache}.cs` | Testler |
| `tools/load-tests/price-screen-streams.mjs` | Yük testi |

**Backend — değişen:** `ValuationService.cs` (nakit tarafı), `ValuationRates.cs`, `TenantRateSheet.cs`, `GetPriceBoardQuery.cs`, ValuationSettings DTO/Get/Save/Validator, `TenantSettings.cs` + DTO + Get sorgusu, `Settings.cs`, `SecurityExtensions.cs`, `RateLimit*`, `appsettings.json`, `ExchangeRateOptions.cs`, `ServerSentEventStream.cs` + iki çağıranı, `ClaimsPrincipalExtensions.cs`, `IApplicationDbContext`/`ApplicationDbContext`, `CacheTags.cs`, 3× `AppTranslations`.

**Frontend — yeni:** `features/price-screens/` → `tv/` (`tv-screen`, `tv-pairing`, `tv-board`, `screen-connection.ts`), `admin/` (`price-screen-list`, `price-screen-pair-dialog`, `price-screen-edit-dialog`), `price-screen-rows.ts` (+ spec).
**Frontend — değişen:** `app.routes.ts`, `admin.routes.ts`, `menu-items.ts`, `core/constants/api-endpoints.ts`, `core/auth/auth.interceptor.ts`, `valuation-settings.{ts,html}`, 3× i18n.

---

## Task 1: Kur penceresi 20 dakika

**Files:**
- Modify: `src/backend/Api/appsettings.json:35`, `src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateOptions.cs:50`
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md` (§ options tablosu ve "Per-environment" paragrafı)
- Test: `src/backend/Tests/ExchangeRates/ExchangeRateOptionsTests.cs`

- [ ] **Step 1: Failing test**

```csharp
using KuyumSmart.Infrastructure.Services.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

public class ExchangeRateOptionsTests
{
    /// <summary>Harem writes every 15 minutes at the weekend (measured 2026-08-29/30); a window of
    /// exactly 15 lapses for seconds before each write and the counter and the TV lose the price.</summary>
    [Fact]
    public void TheFreshnessWindow_OutlastsTheFeedsSlowestNormalCadence() =>
        Assert.True(new ExchangeRateOptions().MaxRateAgeMinutes >= 20);
}
```

- [ ] **Step 2:** `dotnet test src/backend/Tests --filter ExchangeRateOptionsTests` → FAIL (15).
- [ ] **Step 3:** `ExchangeRateOptions.MaxRateAgeMinutes` default → `20`; `appsettings.json` `"MaxRateAgeMinutes": 20`. Doc: tabloda 15 → 20, gerekçe cümlesi: *"20, not 15: at the weekend Harem writes every 15 minutes (gaps of 15.0–15.2 min measured 2026-08-29/30), so a 15-minute window lapsed for seconds before every write. A real outage still surfaces after 20."*
- [ ] **Step 4:** Test PASS.
- [ ] **Step 5:** Commit `fix(exchange-rates): the freshness window outlasts the weekend's 15-minute cadence`.

## Task 2: SSE akışları uygulama kapanırken biter

**Files:** Modify `src/backend/Api/Common/ServerSentEventStream.cs`, `src/backend/Api/Endpoints/Notifications.cs`, `src/backend/Api/Endpoints/InventoryStocks.cs`

- [ ] **Step 1:** `Stream<T>` imzasına `CancellationToken stopping` ekle (ct'den sonra değil, ct `[EnumeratorCancellation]` olduğu için ondan **önce**), gövdenin başında:

```csharp
// The request's own token ends the stream when the client leaves; ApplicationStopping ends it when
// the server does. Without the second, every open stream held a deploy or an app-pool recycle
// until IIS's shutdown limit (up to 90 s) ran out.
using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, stopping);
ct = linked.Token;
```

- [ ] **Step 2:** İki çağırana `IHostApplicationLifetime lifetime` parametresi ekle, `lifetime.ApplicationStopping` geçir.
- [ ] **Step 3:** `dotnet build src/backend/Api` → 0 hata. (Api test projesinden referans edilmediği için birim testi yok; Task 15'te elle doğrulanır: backend'i durdurunca açık akış anında kapanır.)
- [ ] **Step 4:** Commit `fix(sse): open streams end when the app stops, not at IIS's shutdown limit`.

## Task 3: Döviz alış/satış farkı motorun içinde

**Files:**
- Create: `Domain/Valuables/TenantCurrencyRate.cs`, `Infrastructure/Data/Configurations/TenantCurrencyRateConfiguration.cs`
- Modify: `IApplicationDbContext.cs`, `ApplicationDbContext.cs`, `Domain/Valuables/ValuationRates.cs`, `Application/Valuables/Common/TenantRateSheet.cs`, `Application/Valuables/Common/ValuationService.cs`
- Modify: `Application/ValuationSettings/Common/ValuationSettingsDtos.cs`, `GetSettings/GetValuationSettingsQuery.cs`, `SaveSettings/SaveValuationSettingsCommand.cs`, `SaveSettings/SaveValuationSettingsCommandValidator.cs`
- Modify: `Tests/TestSupport/StubExchangeRateService.cs`
- Test: `Tests/Valuables/CashRateTests.cs` (saf), `Tests/Valuables/CashValuationTests.cs` (SQL)
- Migration: `AddTenantCurrencyRates`

**Interfaces — Produces:**
- `ValuationRates.CashPayableRate(decimal bid, decimal ask, TenantCurrencyRate? rate, ValuationSide side) : decimal?`
- `TenantRateSheet.CurrenciesAsync(CancellationToken) : Task<IReadOnlyDictionary<SettlementUnit, TenantCurrencyRate>>`
- `CurrencyRateDto(SettlementUnit Currency, decimal BuyMargin, decimal SellMargin)`; `ValuationSettingsDto.CurrencyRates`; `SaveValuationSettingsCommand.CurrencyRates`

- [ ] **Step 1: Entity**

```csharp
namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The shop's own spread on a foreign note, in lira: how far under the market's bid it takes a dollar
/// in, and how far over the market's ask it hands one out.
/// </summary>
/// <remarks>No row means no spread of the shop's own — the market's bid and ask, and nothing else.</remarks>
public class TenantCurrencyRate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    /// <summary><see cref="SettlementUnit.USD"/> or <see cref="SettlementUnit.EUR"/> — the notes the feed quotes against lira.</summary>
    public SettlementUnit Currency { get; set; }
    public decimal BuyMargin { get; set; }
    public decimal SellMargin { get; set; }
}
```

Configuration: unique `(TenantId, Currency)`, `BuyMargin`/`SellMargin` `HasPrecision(18, 4)`. DbSet `TenantCurrencyRates` (interface + context, "Valuables" bloğuna).

- [ ] **Step 2: Failing pure test** `Tests/Valuables/CashRateTests.cs`

```csharp
public class CashRateTests
{
    private const decimal Bid = 41.10m, Ask = 41.30m;
    private static readonly TenantCurrencyRate Spread = new() { Currency = SettlementUnit.USD, BuyMargin = 0.20m, SellMargin = 0.15m };

    [Fact] public void TakingANoteIn_PaysTheBid_LessTheShopsMargin() =>
        Assert.Equal(40.90m, ValuationRates.CashPayableRate(Bid, Ask, Spread, ValuationSide.Buy));

    [Fact] public void HandingANoteOut_ChargesTheAsk_PlusTheShopsMargin() =>
        Assert.Equal(41.45m, ValuationRates.CashPayableRate(Bid, Ask, Spread, ValuationSide.Sell));

    [Fact] public void WithoutAShopRow_TheMarketsOwnSidesApply()
    {
        Assert.Equal(Bid, ValuationRates.CashPayableRate(Bid, Ask, null, ValuationSide.Buy));
        Assert.Equal(Ask, ValuationRates.CashPayableRate(Bid, Ask, null, ValuationSide.Sell));
    }

    [Fact] public void AMarginThatEatsTheWholeBid_QuotesNothing_RatherThanZero() =>
        Assert.Null(ValuationRates.CashPayableRate(0.10m, Ask, Spread, ValuationSide.Buy));
}
```

- [ ] **Step 3:** FAIL → implement in `ValuationRates`:

```csharp
/// <summary>The kur a foreign note changes hands at against lira, on the shop's side of the trade.</summary>
/// <remarks>
/// <para><b>Two market sides, not one.</b> Unlike scrap, whose spread is all the shop's, a note has a
/// market spread of its own: the shop takes a dollar in at the bid and hands one out at the ask. Its
/// margin goes on top of that side, never across the middle.</para>
/// <para><b>Null, never zero or negative:</b> a margin wider than the bid would pay the customer to hand
/// the note over.</para>
/// </remarks>
public static decimal? CashPayableRate(decimal bid, decimal ask, TenantCurrencyRate? rate, ValuationSide side)
{
    var kur = side == ValuationSide.Buy ? bid - (rate?.BuyMargin ?? 0m) : ask + (rate?.SellMargin ?? 0m);
    return kur > 0m ? kur : null;
}
```

- [ ] **Step 4:** PASS. `TenantRateSheet`'e `_currencies` + `CurrenciesAsync` (`LoadAsync(context.TenantCurrencyRates, r => r.Currency, ct)`).
- [ ] **Step 5:** `ValuationService.ValueAsync` → `ValuableKind.Cash => await ValueCashAsync(asset, quantity, side, currency, ct)`; `ValueCashAsync`'e `side` ve lira dalı:

```csharp
// A note against lira is the shop's own trade, on one side of the market with its own margin on top
// (ValuationRates.CashPayableRate). Every other cross is a conversion and stays at the ask.
if (currency == DisplayCurrency.TRY)
{
    var pair = RatePairs.ForCross(source.Value, DisplayCurrency.TRY).Code;
    var market = (await exchangeRates.GetPairSnapshotAsync(pair, cancellationToken)).ChosenRate;
    if (market is not { BuyingPrice: > 0m, SellingPrice: > 0m })
        return Result.Success(ValuationResult.Unquoted());

    var margin = (await rateSheet.CurrenciesAsync(cancellationToken)).GetValueOrDefault(unit);
    return Result.Success(
        ValuationRates.CashPayableRate(market.BuyingPrice, market.SellingPrice, margin, side) is { } kur
            ? ValuationMath.Cash(amount, kur)
            : ValuationResult.Unquoted()
    );
}
```

- [ ] **Step 6: SQL test** `CashValuationTests` (`[Collection(SqlServerCollection.Name)]`, `[RequiresDockerFact]`): `StubExchangeRateService`'e isteğe bağlı `IReadOnlyDictionary<CurrencyCode, (decimal Bid, decimal Ask)>? pairs` ctor parametresi ekle; `GetPairSnapshotAsync` onu `new PairSnapshot(code, [new ProviderReading(Provider.Harem, rate, RateVerdict.For(rate, null, 5))], Provider.Harem)` ile döndürsün (yoksa `PairSnapshot.Unavailable(code)`). Testler: (a) tenant 1'in USD satırı 0,20/0,15 → Buy 40,90, Sell 41,45; (b) tenant 2 aynı anda kendi satırını okur (sızıntı yok); (c) USD → EUR dönüşümü (`currency: EUR`) eski yolda kalır (`GetConversionRatesAsync` — stub'da bu çift için değer ver).
- [ ] **Step 7: Settings.** DTO `CurrencyRateDto`; `ValuationSettingsDto` sonuna `IReadOnlyList<CurrencyRateDto> CurrencyRates` (her zaman USD ve EUR, kayıt yoksa 0/0). Save komutuna `IReadOnlyList<CurrencyRateDto> CurrencyRates` (gönderilmeyen satıra dokunulmaz; 0/0 satırı siler, değilse upsert). Validator: liste `NotNull`, tekrar yok (`Valuation.DuplicateCurrencyRate`), `Currency` ∈ {USD, EUR} (`Valuation.CurrencyRateNotQuoted`), marjlar `>= 0`, `<= 1000`, `PrecisionScale(18,4,true)`. Yeni hata/mesaj anahtarları + `PropertyName.BuyMargin`/`SellMargin` 3 AppTranslations dosyasına.
- [ ] **Step 8:** Migration: `dotnet ef migrations add AddTenantCurrencyRates --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations`; oluşan dosyada yalnızca yeni tablo olduğunu kontrol et.
- [ ] **Step 9:** `dotnet test src/backend/Tests` → hepsi yeşil. Commit `feat(valuation): a foreign note is bought at the bid and sold at the ask, with the shop's own margin`.

## Task 4: Döviz gösterimi için yasal onay

**Files:** Modify `Domain/Tenants/TenantSettings.cs`, `TenantSettingsConfiguration.cs`, `Application/Tenants/Common/TenantSettingsDto.cs`, `GetSettings/GetTenantSettingsQuery.cs`; Create `Application/Tenants/UpdatePriceScreenCurrencies/UpdatePriceScreenCurrenciesCommand.cs` + `…Validator.cs`; Modify `Api/Endpoints/Settings.cs`; Test `Tests/PriceScreens/UpdatePriceScreenCurrenciesTests.cs`; Migration `PriceScreenCurrencyConsent`.

- [ ] **Step 1:** `TenantSettings`:

```csharp
/// <summary>Whether the shop's price screens show foreign notes. Off until an admin turns it on over
/// the legal notice (issue #242: a screen quoting FX counts as evidence of unlicensed trade).</summary>
public bool ShowCurrenciesOnPriceScreens { get; set; }
/// <summary>When, and by whom, the notice was last accepted. Kept when the switch goes off again.</summary>
public DateTimeOffset? PriceScreenCurrencyConsentAt { get; set; }
public int? PriceScreenCurrencyConsentBy { get; set; }
```

DTO'ya `bool ShowCurrenciesOnPriceScreens` (sona), SuperAdmin varsayılanı `false`, projeksiyona ekle.
- [ ] **Step 2: Failing validator test**

```csharp
public class UpdatePriceScreenCurrenciesTests
{
    private readonly UpdatePriceScreenCurrenciesCommandValidator _validator = new(new FakeLocalizer());

    [Fact] public void TurningCurrenciesOn_WithoutAcceptingTheNotice_IsRefused() =>
        _validator.TestValidate(new UpdatePriceScreenCurrenciesCommand(Show: true, AcceptLegalNotice: false))
            .ShouldHaveValidationErrorFor(x => x.AcceptLegalNotice);

    [Fact] public void TurningThemOff_NeedsNoNotice() =>
        _validator.TestValidate(new UpdatePriceScreenCurrenciesCommand(Show: false, AcceptLegalNotice: false))
            .ShouldNotHaveAnyValidationErrors();
}
```

- [ ] **Step 3:** Komut `(bool Show, bool AcceptLegalNotice) : ICommand, ITenantScoped, ICacheInvalidating` → tags `[CacheTags.TenantSettings, CacheTags.PriceScreens]`. Handler `UpdateSellerLatitudeCommandHandler` kalıbında; `Show` true ise `ConsentAt = timeProvider.GetUtcNow()`, `ConsentBy = currentUser.UserId`. Validator: `RuleFor(x => x.AcceptLegalNotice).Equal(true).When(x => x.Show).WithMessage(localizer["PriceScreen.Currencies.ConsentRequired"])`.
- [ ] **Step 4:** `Settings.cs`: `PUT price-screen-currencies` → `UpdatePriceScreenCurrencies`, `TenantAdminPolicy`, 204.
- [ ] **Step 5:** `CacheTags.PriceScreens = "price-screens"` ekle (Task 5 de kullanır).
- [ ] **Step 6:** Migration `PriceScreenCurrencyConsent`; testler yeşil; commit `feat(settings): foreign notes reach a price screen only over the admin's accepted legal notice`.

## Task 5: `PriceScreen` varlığı ve eşleştirme deposu

**Files:** Create `Domain/PriceScreens/{PriceScreen,PriceScreenErrors,PriceScreenDefaults}.cs`, `Infrastructure/Data/Configurations/PriceScreenConfiguration.cs`, `Application/PriceScreens/Common/IPriceScreenPairings.cs`, `Infrastructure/Services/PriceScreens/PriceScreenPairings.cs`, `Tests/TestSupport/ManualTimeProvider.cs`, `Tests/PriceScreens/PriceScreenPairingsTests.cs`; Modify DbContext ×2, `Infrastructure/DependencyInjection.cs` (singleton); Migration `AddPriceScreens`.

- [ ] **Step 1: Entity**

```csharp
namespace KuyumSmart.Domain.PriceScreens;

public enum PriceScreenTheme { Dark = 1, Light = 2 }

/// <summary>A TV in a shop, paired once from a phone, that shows the shop's own buy and sell prices.</summary>
public class PriceScreen : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int StoreId { get; set; }
    public virtual Store? Store { get; set; }
    public string Name { get; set; } = string.Empty;
    public PriceScreenTheme Theme { get; set; } = PriceScreenTheme.Dark;
    public string? Announcement { get; set; }
    /// <summary>The <see cref="ValuableRef.AssetKey"/>s the screen shows (<c>BAR:24</c>, <c>COIN:3</c>, <c>CASH:USD</c>).</summary>
    public List<string> VisibleAssets { get; set; } = [];
    public DateTimeOffset? LastSeenAt { get; set; }
}
```

Configuration: `Name` 100, `Announcement` 280, `VisibleAssets` JSON primitive collection (EF varsayılanı), `Store` FK `Restrict`, `(TenantId, StoreId)` index. Hard delete (kaldırılan ekranın saklanacak bir geçmişi yok).

`PriceScreenErrors`: `NotFound(int id)` (`PriceScreen.Get.NotFound`), `PairingCodeNotFound` (`PriceScreen.Pair.CodeNotFound`, NotFound), `PairingUnavailable` (`PriceScreen.Pair.Unavailable`, ServiceUnavailable), `UnknownAsset(string key)` (`PriceScreen.Update.UnknownAsset`, Validation), `SubscriptionInactive` (`PriceScreen.Subscription.Inactive`, Forbidden). 3 AppTranslations dosyasına.

`PriceScreenDefaults.VisibleAssets(IEnumerable<GoldCoin> activeCoins)` → `BAR:24`, `SCRAP:22`, `SCRAP:18`, `SCRAP:14`, aktif olan `CEYREK_YENI, YARIM_YENI, TAM_YENI, ATA_YENI, GREMSE_YENI, RESAT` sikkeleri, `SBAR:999`, `CASH:USD`, `CASH:EUR` (döviz satırları onay yoksa zaten görünmez).

- [ ] **Step 2: Pairing contract**

```csharp
namespace KuyumSmart.Application.PriceScreens.Common;

public sealed record PairingTicket(string Code, string Secret, DateTimeOffset ExpiresAt);
public sealed record PairedScreen(int TenantId, int StoreId, int ScreenId);
public enum PairingStatus { Unknown = 0, Pending = 1, Paired = 2 }
public sealed record PairingPoll(PairingStatus Status, PairedScreen? Screen);

/// <summary>Codes a TV shows while it waits for a phone to claim it. Memory, not the database: a code
/// lives ten minutes, and a restart that loses one costs the TV a fresh code, nothing more.</summary>
public interface IPriceScreenPairings
{
    /// <returns><c>null</c> when too many codes are already waiting.</returns>
    PairingTicket? Open();
    bool IsPending(string code);
    /// <summary>Hands a pending code to a screen. False if it expired or was claimed meanwhile.</summary>
    bool Claim(string code, PairedScreen screen);
    /// <summary>The TV's question. A <see cref="PairingStatus.Paired"/> answer is given once, then the code is gone.</summary>
    PairingPoll Poll(string code, string secret);
}
```

- [ ] **Step 3: Failing tests** (`ManualTimeProvider` = `TimeProvider` + `Advance(TimeSpan)`):
  - `Open_GivesASixDigitCode_AndASecret` (`^\d{6}$`, secret ≥ 43 karakter)
  - `Poll_BeforeAPhoneClaimsIt_IsPending`
  - `Poll_WithTheWrongSecret_IsUnknown` (kodu bilen biri TV'nin yerine çerez alamaz)
  - `Poll_AfterAClaim_IsPairedOnce_ThenUnknown`
  - `ACode_ExpiresAfterTenMinutes` (Advance 10 dk + 1 sn → `IsPending` false, `Claim` false)
  - `AClaimedCode_CannotBeClaimedAgain`
- [ ] **Step 4:** Implementation: `ConcurrentDictionary<string, Entry>`, `Entry(string SecretHash? → düz secret tut, FixedTimeEquals ile karşılaştır, DateTimeOffset ExpiresAt, PairedScreen? Screen)`, kod `RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture)` (çakışırsa yeniden), secret `Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))`, TTL 10 dk, `Open` önce süresi dolanları süpürür, 10 000 bekleyen üstünde `null`. `Claim` için `lock(entry)`. DI: `services.AddSingleton<IPriceScreenPairings, PriceScreenPairings>()`.
- [ ] **Step 5:** Migration `AddPriceScreens`; testler yeşil; commit `feat(price-screens): a screen entity and the ten-minute pairing codes a TV waits on`.

## Task 6: TV'nin okuduğu ekran sorgusu

**Files:** Create `Application/Valuables/Common/PriceBoardCatalog.cs`; Modify `GetPriceBoardQuery.cs` + `Tests/Valuables/PriceBoardTests.cs`; Create `Application/PriceScreens/Common/{PriceScreenDtos,PriceScreenSheet,PriceScreenQuotes}.cs`, `Application/PriceScreens/GetScreen/{GetPriceScreenQuery,PriceScreenBoard}.cs`, `Application/PriceScreens/Touch/TouchPriceScreenCommand.cs`; Modify `Application/DependencyInjection.cs` (scoped: `PriceBoardCatalog`, `PriceScreenSheet`, `PriceScreenQuotes`); Test `Tests/PriceScreens/{PriceScreenBoardTests,PriceScreenQuotesTests,PriceScreenSheetTests}.cs`, `Tests/TestSupport/PassThroughCache.cs`.

**Interfaces — Produces:**

```csharp
public sealed record PriceScreenRowDto(string AssetKey, ValuableKind Kind, Karat? Purity, SettlementUnit? Currency,
    string? CoinCode, decimal? Buy, decimal? Sell);
public sealed record PriceScreenDto(string TenantName, string StoreName, string? LogoUrl, PriceScreenTheme Theme,
    string? Announcement, DisplayCurrency QuoteCurrency, IReadOnlyList<PriceScreenRowDto> Rows,
    DateTimeOffset? PricesAsOf, DateTimeOffset ServerTime);
public sealed record GetPriceScreenQuery(int ScreenId) : IQuery<PriceScreenDto>, ITenantScoped;
public sealed record TouchPriceScreenCommand(int ScreenId) : ICommand, ITenantScoped;
internal sealed record PriceScreenConfig(int ScreenId, string TenantName, string StoreName, string? LogoKey,
    PriceScreenTheme Theme, string? Announcement, IReadOnlyList<string> VisibleAssets, bool ShowCurrencies,
    DisplayCurrency QuoteCurrency);
internal sealed record QuotedValuable(string AssetKey, ValuableKind Kind, Karat? Purity, SettlementUnit? Currency,
    int? GoldCoinId, string? CoinCode, decimal? Buy, decimal? Sell);
internal sealed record ScreenQuotes(IReadOnlyList<QuotedValuable> Rows, DateTimeOffset? AsOf);
```

- [ ] **Step 1: `PriceBoardCatalog`** — `GetPriceBoardQueryHandler.ValuablesAsync`'i taşı: `Task<IReadOnlyList<CatalogEntry>> AllAsync(ct)`, `CatalogEntry(ValuableRef Asset, string? CoinCode)`, sıra korunur (nakit, sikke `DisplayOrder`, külçe, hurda, gümüş; `FrozenSet` sırası garanti değil → `.Order()`). `GetPriceBoardQueryHandler(IValuationService, PriceBoardCatalog)`. `PriceBoardTests` yeni ctor'la yeşil kalmalı.
- [ ] **Step 2: Failing pure tests** `PriceScreenBoardTests` (`PriceScreenBoard.Compose(config, quotes, logoUrl, now)`):
  - `Compose_ShowsOnlyTheScreensChosenAssets_InCatalogOrder`
  - `Compose_HidesCurrencies_WithoutConsent` (VisibleAssets `CASH:USD` içerse bile)
  - `Compose_ShowsCurrencies_OnceConsented`
  - `Compose_NeverListsTheQuoteCurrencyAgainstItself` (`CASH:TRY` TRY ekranında yok)
  - `Compose_KeepsAnUnquotedRow_Empty` (Buy/Sell null → satır var, değerler null)
  - `TheScreenCarriesPricesNotTheirMaking` — `typeof(PriceScreenRowDto)` ve `PriceScreenDto` özellik adlarında `Fineness|Margin|PureGold|Cost` geçmez (yansıma).
- [ ] **Step 3: `PriceScreenBoard.Compose`** (saf, `internal static`): görünür küme `HashSet<string>(StringComparer.Ordinal)`; filtre sırası: görünür → nakit ise onay → nakit ve `Currency.ToDisplayCurrency() == QuoteCurrency` değil; `PriceScreenRowDto`'ya eşle; `ServerTime = now`, `PricesAsOf = quotes.AsOf`.
- [ ] **Step 4: `PriceScreenQuotes`** (`IValuationService`, `PriceBoardCatalog`, `IExchangeRateService`, `ICacheService`, `ICurrentUser`): `ForAsync(DisplayCurrency currency, ct)` → `cache.GetOrCreateAsync(CacheTags.ForTenant(tenantId, $"price-screen-quotes:{currency}"), factory, [CacheTags.All], TimeSpan.FromSeconds(3), ct)`. Factory her kalem için `ValueAsync(asset, 1m, Buy, …)` ve `(…, Sell, …)`; hata → `InvalidOperationException` değil `Result` taşımak için factory `ScreenQuotes` döndürür, bir `ValueAsync` hatası (kataloğdan kurulduğu için kusur) istisna olarak yükselir. `AsOf = (await exchangeRates.GetMetalRatesAsync(currency, ct)).Gold?.AsOf`. Test `PriceScreenQuotesTests.EveryAssetIsPricedOnBothSides_ForOneUnit` (`RecordingValuation` + `PassThroughCache`).
- [ ] **Step 5: `PriceScreenSheet`** (`IApplicationDbContext`, `ICacheService`, `ICurrentUser`): `ForAsync(int screenId, ct)` → `cache.GetOrCreateAsync(ForTenant(t, $"price-screen:{screenId}"), …, [All, ForTenant(t, PriceScreens), ForTenant(t, TenantSettings), ForTenant(t, Stores)], TimeSpan.FromMinutes(10), ct)`; tek sorgu: `context.PriceScreens.Where(s => s.Id == screenId).Select(s => new { … s.Store!.Name })`, tenant adı + `LogoImageKey` `context.Tenants`, ayarlar `context.TenantSettings` (`ShowCurrenciesOnPriceScreens`, `PreferredCurrency`). Yoksa `null`.
- [ ] **Step 6: `GetPriceScreenQueryHandler`** (`PriceScreenSheet`, `PriceScreenQuotes`, `ICloudFrontSigningService`, `ISubscriptionStatusService`, `ICurrentUser`, `TimeProvider`): abonelik `PaymentOnly` ve VIP değilse `PriceScreenErrors.SubscriptionInactive`; config null → `NotFound(screenId)`; `logoUrl = config.LogoKey is { } k ? signer.GetSignedUrl(k) : null`; `Compose`.
- [ ] **Step 7: SQL test** `PriceScreenSheetTests`: `AScreenIsOnlyEverReadInItsOwnShop` — tenant 1'in ekranı, `FakeCurrentUser.OnTenant(2)` ile okununca `null`.
- [ ] **Step 8: Touch:** `ExecuteUpdateAsync(s => s.SetProperty(x => x.LastSeenAt, timeProvider.GetUtcNow()))`.
- [ ] **Step 9:** Testler yeşil; commit `feat(price-screens): the screen query — both sides from the counter's engine, cached per shop`.

## Task 7: Ekran kimliği, uç noktalar ve SSE döngüsü

**Files:** Create `Infrastructure/Authentication/PriceScreenAuthentication.cs`; Modify `ClaimsPrincipalExtensions.cs` (`ScreenIdClaimType = "screen_id"`, `GetPriceScreenId()`), `Infrastructure/Authentication/AuthenticationServiceExtensions.cs` (şema kaydı), `Api/Extensions/SecurityExtensions.cs` (`PriceScreenPolicy`), `Api/Common/RateLimitPolicies.cs` + `RateLimitingOptions.cs` + `RateLimitingExtensions.cs` + `appsettings.json` (`PriceScreenPairing` 30/dk IP); Create `Application/PriceScreens/{OpenPairing,CompletePairing}/…`, `Api/Endpoints/PriceScreens.cs`, `Api/Common/PriceScreenStream.cs`.

- [ ] **Step 1: Şema**

```csharp
public static class PriceScreenAuthentication
{
    public const string Scheme = "PriceScreen";
    /// <summary>The cookie travels only to the screen's own routes — a browser that also holds a staff
    /// session never sends both to the same endpoint, so ASP.NET never has two identities to merge.</summary>
    public const string CookiePath = "/api/PriceScreens/screen";

    public static ClaimsPrincipal CreatePrincipal(PairedScreen screen) =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, screen.TenantId.ToString(CultureInfo.InvariantCulture)),
                new Claim(ClaimsPrincipalExtensions.StoreIdClaimType, screen.StoreId.ToString(CultureInfo.InvariantCulture)),
                new Claim(ClaimsPrincipalExtensions.ScreenIdClaimType, screen.ScreenId.ToString(CultureInfo.InvariantCulture)),
            ],
            Scheme));

    public static AuthenticationBuilder AddPriceScreenCookie(this AuthenticationBuilder builder, IHostEnvironment environment) =>
        builder.AddCookie(Scheme, options =>
        {
            options.Cookie.Name = ".KuyumSmart.Screen";
            options.Cookie.Path = CookiePath;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = environment.IsDevelopment() ? SameSiteMode.None : SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            // Chrome caps a cookie at 400 days; sliding renews it on every connect, so a TV that is on
            // at all is never logged out by time — only by an admin removing it.
            options.ExpireTimeSpan = TimeSpan.FromDays(400);
            options.SlidingExpiration = true;
            options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
            options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
        });
}
```

Kayıt: `services.AddAuthentication().AddPriceScreenCookie(environment)` (varsayılan şemayı değiştirmez; Identity'nin `BearerAndApplication`'ı varsayılan kalır).
Policy: `.AddPolicy(PriceScreenPolicy, p => p.AddAuthenticationSchemes(PriceScreenAuthentication.Scheme).RequireAuthenticatedUser().RequireClaim(ClaimsPrincipalExtensions.ScreenIdClaimType))` — **tek şema**.

- [ ] **Step 2: Komutlar.** `OpenPriceScreenPairingCommand : ICommand<PairingTicketDto>` (`pairings.Open()` null → `PairingUnavailable`); `CompletePriceScreenPairingCommand(string Code, string Secret) : ICommand<PairingOutcomeDto>` → `Unknown` → `PairingCodeNotFound`, `Pending` → `new(false, null)`, `Paired` → `new(true, screen)`. `PairingOutcomeDto(bool Paired, PairedScreen? Screen)` — `Screen` OpenAPI'ye çıkmasın diye `[JsonIgnore]`. Validator: `Code` `^\d{6}$`, `Secret` NotEmpty ≤ 64.
- [ ] **Step 3: Uç noktalar** (`PriceScreens.cs`, `public sealed class PriceScreens : IEndpointGroup`):

| Yol | Yetki | Handler |
| --- | --- | --- |
| `POST screen/pairing` | anonim + `PriceScreenPairing` | `OpenPriceScreenPairing` → 200 `PairingTicketDto` |
| `POST screen/pairing/complete` | anonim + `PriceScreenPairing` | `CompletePriceScreenPairing` → 200 `{ paired }`; `paired` ise `HttpContext.SignInAsync(Scheme, CreatePrincipal(screen), new() { IsPersistent = true })` |
| `GET screen` | `PriceScreenPolicy` | `GetPriceScreen` → 200 `PriceScreenDto`; `NotFound` ise önce `SignOutAsync(Scheme)` |
| `GET screen/stream` | `PriceScreenPolicy` | `StreamPriceScreen` → SSE |
| `GET ""` | TenantAdmin | `GetPriceScreens` (Task 8) |
| `POST ""` | TenantAdmin | `PairPriceScreen` (Task 8) |
| `PUT {id:int}` / `DELETE {id:int}` | TenantAdmin | Task 8 |

- [ ] **Step 4: Akış döngüsü** `PriceScreenStream.Run(PriceScreenDto first, int screenId, IServiceScopeFactory scopes, TimeProvider time, JsonSerializerOptions json, ILogger logger, CancellationToken stopping, [EnumeratorCancellation] CancellationToken ct)`:
  - `using var linked = CreateLinkedTokenSource(ct, stopping)`.
  - İlk olay `board` (`first`); `lastPayload = Fingerprint(first)` (JSON of `first with { ServerTime = default }`).
  - Döngü: `await WaitAsync(3 s)` (iptalde `false` → `yield break`); `await using var scope = scopes.CreateAsyncScope()`; `sender.Send(new GetPriceScreenQuery(screenId))`; hata → `yield return new SseItem<string>(error.Code, "screen-closed")`, `yield break`; parmak izi değiştiyse `board`, değilse 30 sn'dir bir şey gönderilmediyse `ping` (veri: `time.GetUtcNow()` ISO); 5 dk'da bir `TouchPriceScreenCommand`.
  - `LoggerMessage` açılış/kapanış (Debug), `ServerSentEventStream` ile aynı biçim.
  - Olay adları `SseEventTypes`'a: `Board = "board"`, `ScreenClosed = "screen-closed"`.
- [ ] **Step 5:** `dotnet build` + tüm testler; `dotnet run` ile elle: `curl -i -X POST https://…/api/PriceScreens/screen/pairing` → kod; `GET /api/PriceScreens/screen` çerezsiz → **401**; Task 8'den sonra uçtan uca.
- [ ] **Step 6:** Commit `feat(price-screens): a TV pairs by code, earns its own cookie and streams its board`.

## Task 8: Yönetim uç noktaları ve logo

**Files:** Create `Application/PriceScreens/{Pair,Update,Delete,GetScreens}/…` (+ validator'lar), `Application/Common/Interfaces/Storage/ITenantLogoStorage.cs`, `Infrastructure/Services/Images/TenantLogoStorage.cs`, `Application/Tenants/Logo/{UploadTenantLogoCommand,RemoveTenantLogoCommand}.cs`; Modify `Api/Endpoints/PriceScreens.cs`, `Api/Endpoints/Settings.cs`; Test `Tests/PriceScreens/PairPriceScreenTests.cs` (SQL), `UpdatePriceScreenValidatorTests.cs`.

- [ ] **Step 1: Pair** `PairPriceScreenCommand(string Code, int StoreId, string Name) : ICommand<int>, ITenantScoped, ICacheInvalidating[PriceScreens]`: `pairings.IsPending` değilse `PairingCodeNotFound`; mağaza kiracıda yoksa `StoreErrors.NotFound`; ekranı `PriceScreenDefaults.VisibleAssets(aktif sikkeler)` ile kaydet; `Claim` başarısızsa ekranı sil ve `PairingCodeNotFound`. Validator: kod `^\d{6}$`, ad 1–100, `StoreId > 0`. SQL testleri: `APhoneClaimsAPendingCode_AndTheTvLearnsItsScreen` (Poll → Paired, ScreenId eşleşir), `AnUnknownCode_CreatesNoScreen`, `AnotherShopsStore_IsRefused`.
- [ ] **Step 2: Update** `UpdatePriceScreenCommand(int Id, string Name, int StoreId, PriceScreenTheme Theme, string? Announcement, IReadOnlyList<string> VisibleAssets)`; validator: ad 1–100, duyuru ≤ 280, `VisibleAssets` ≤ 60 ve her anahtar `PriceBoardCatalog`'da (`MustAsync` → `PriceScreen.Update.UnknownAsset`), tekrar yok. **Delete** `DeletePriceScreenCommand(int Id)`; ikisi de `ICacheInvalidating[PriceScreens]`.
- [ ] **Step 3: List** `GetPriceScreensQuery : IQuery<PriceScreenListDto>, ITenantScoped` → `PriceScreenListDto(IReadOnlyList<PriceScreenSummaryDto> Screens, IReadOnlyList<PriceScreenAssetDto> Assets, string? LogoUrl)`; `PriceScreenSummaryDto(int Id, string Name, int StoreId, string StoreName, PriceScreenTheme Theme, string? Announcement, IReadOnlyList<string> VisibleAssets, DateTimeOffset? LastSeenAt)`; `PriceScreenAssetDto(string AssetKey, ValuableKind Kind, Karat? Purity, SettlementUnit? Currency, string? CoinCode)` katalog sırasıyla (`CASH:TRY` hariç).
- [ ] **Step 4: Logo.** `ITenantLogoStorage { Task<Result<string>> SaveAsync(int tenantId, Stream content, CancellationToken ct); Task DeleteAsync(string key, CancellationToken ct); }`. Uygulama: `ImageDecoder.LoadNormalizedAsync` (saydamlık korunur) → `WebpEncoding.EncodeResizedAsync(image, 512, WebpEncoding.SourceQuality)` → `IObjectStorage.PutAsync($"{aws.S3.ImageKeyPrefix}/{tenantId}/branding/logo-{Guid.CreateVersion7():N}.webp", …, "image/webp")`; hata → `ImageErrors.ProcessingFailed`. `UploadTenantLogoCommand(Stream Content) : ICommand<string>, ITenantScoped, ICacheInvalidating[PriceScreens]` → kaydet, `Tenant.LogoImageKey`'i değiştir, eskisini sil (best-effort), imzalı URL döndür. `RemoveTenantLogoCommand`. `Settings.cs`: `PUT logo` (`IFormFile file`, `.DisableAntiforgery()`), `DELETE logo`, ikisi TenantAdmin.
- [ ] **Step 5:** Tüm testler; commit `feat(price-screens): admins pair, edit and remove screens, and give them the shop's logo`.

## Task 9: Yük testi betiği

**Files:** Create `tools/load-tests/price-screen-streams.mjs`, `tools/load-tests/README.md`

- [ ] **Step 1:** Node 22 betiği (bağımlılıksız): `--base` (vars. `http://localhost:5122`), `--count 300`, `--minutes 30`, `--ramp-seconds 120`. Akış: `POST /api/Users/login` (`KUYUMSMART_TENANTADMIN_EMAIL` / `KUYUMSMART_SHARED_PASSWORD`, çerez yakala) → `GET /api/Stores` ilk mağaza → `POST /api/PriceScreens/screen/pairing` → `POST /api/PriceScreens` `{ code, storeId, name: 'load-test' }` → `POST …/pairing/complete` → `.KuyumSmart.Screen` çerezi → `count` akışı `fetch` + `ReadableStream` ile ramp ederek aç; her akış olay sayar; dakikada bir `açık / board / ping / hata` yazar; sonunda `DELETE /api/PriceScreens/{id}`.
- [ ] **Step 2:** README: nasıl koşulur, ölçüm: `dotnet-counters monitor -n KuyumSmart.Api --counters System.Runtime,Microsoft.AspNetCore.Hosting` (CPU, bellek, eşzamanlı istek) ve veritabanı: `sys.dm_exec_query_stats` üzerinden `PriceScreens` / `TenantScrapRates` sorgularının 5 dk'lık `execution_count` farkı, 1 akışla ve 300 akışla. Beklenen: fark ekran sayısıyla büyümez.
- [ ] **Step 3:** Commit `test(price-screens): a load script for 300 concurrent screen streams`.

## Task 10: API client'ı yeniden üret + değerleme ekranında döviz kartı

**Files:** Generated `src/angular/src/app/core/api/**`; Modify `features/admin/valuation-settings/valuation-settings.{ts,html,spec.ts}`, 3× i18n.

- [ ] **Step 1:** Terminal 1 `cd src/backend/Api && dotnet run` ("Now listening on: http://localhost:5122"), Terminal 2 `cd src/angular && npm run api`. `git status src/angular/src/app/core/api` yeni `price-screens/`, değişen `settings`, `valuation-settings` modellerini göstermeli.
- [ ] **Step 2:** `save()` varsayılanına `currencyRates: []` ekle. Yeni `CurrencySection { currencyRates }` + `currencySheet = sectionBuffer(...)` + `currencyForm` (`applyEach` → `min(0)`, `max(1000)`, `requiredWhenTouched`); sağ sütuna, has fiyatı kartının altına "Döviz alış/satış farkı" kartı: satır başına para birimi adı, alış farkı ve satış farkı `p-inputnumber` (`minFractionDigits: 2, maxFractionDigits: 4`), altında önizleme "Piyasa alış − fark / piyasa satış + fark" (canlı kur `getExchangeRateStatus` zaten ekranda yoksa göstermeyin; önizleme isteğe bağlı değil → **sadece metin ipucu**).
- [ ] **Step 3:** i18n: `valuationSettings.currencies`, `.currenciesHint`, `.buyMargin`, `.sellMargin` (tr/en/de).
- [ ] **Step 4:** Spec: kaydetme çağrısı yalnızca `currencyRates` bölümünü taşır, diğerleri `[]`. `npm test -- --include valuation-settings` yeşil; `npm run lint`; commit `feat(valuation-settings): the shop sets its own spread on dollars and euros`.

## Task 11: TV satır mantığı (saf) + interceptor muafiyeti

**Files:** Create `features/price-screens/price-screen-rows.ts` + `.spec.ts`; Modify `core/constants/api-endpoints.ts`, `core/auth/auth.interceptor.ts`

- [ ] **Step 1: Failing spec** (`vitest`):

```ts
describe('groupRows', () => {
  it('puts bars and scrap under gold, coins, silver and notes in their own groups, in catalog order', …);
  it('drops an empty group', …);
});
describe('isStale', () => {
  it('is fresh within 60 s of the last message', () => expect(isStale(1_000, 60_000)).toBe(false));
  it('is stale after 60 s of silence', () => expect(isStale(0, 60_001)).toBe(true));
  it('is stale before anything arrived', () => expect(isStale(null, 5)).toBe(true));
});
describe('priceMoves', () => {
  it('marks a cell up, down or unchanged against the previous board', …);
});
describe('rowLabelKey', () => {
  it('names a coin by its code, a bar and scrap by karat, a note by currency', …);
});
```

- [ ] **Step 2:** Implement: `type ScreenGroup = 'gold' | 'coins' | 'silver' | 'currency'`; `groupRows(rows)`; `isStale(lastMessageAt: number | null, now: number, limitMs = 60_000)`; `priceMoves(prev, next): Map<string, { buy: -1|0|1; sell: -1|0|1 }>`; `rowLabel(row, t)` → coin `goldCoin.{code}`, `GoldBar` `priceScreen.row.goldBar` (`{{karat}}`), `ScrapGold` `priceScreen.row.scrapGold`, `SilverBar` `priceScreen.row.silver`, `Cash` `settlementUnit.{currency}`; `karatNumber('22K') → '22'`.
- [ ] **Step 3:** `api-endpoints.ts`: `export function isPriceScreenEndpoint(url: string): boolean { return (safeParseUrl(url)?.pathname ?? '').startsWith('/api/PriceScreens/screen'); }` — interceptor koşuluna `&& !isPriceScreenEndpoint(req.url)` + yorum: *"A 401 there means this TV is not paired, not that a session expired — logging out would send a TV with no user to /login."*
- [ ] **Step 4:** Spec yeşil; commit `feat(price-screens): the TV's row logic, and a 401 from a screen route no longer logs anyone out`.

## Task 12: TV sayfası (`/tv`)

**Files:** Create `features/price-screens/tv/{tv-screen.ts,tv-screen.html,tv-screen.css,screen-connection.ts,screen-connection.spec.ts,tv-pairing.ts,tv-pairing.html,tv-board.ts,tv-board.html}`; Modify `app.routes.ts`, 3× i18n.

**Davranış sözleşmesi (`ScreenConnection`, bileşene provide edilen servis):**

```ts
export type ScreenState =
  | { kind: 'loading' }
  | { kind: 'pairing' }
  | { kind: 'inactive' }                       // abonelik PaymentOnly
  | { kind: 'live'; board: PriceScreenDto };

// start(): GET screen (suppressErrors('all'))
//   200 → live + openStream()
//   401 | 404 → pairing
//   403 (PriceScreen.Subscription.Inactive) → inactive, 5 dk sonra tekrar
//   0/5xx → loading kalır, backoff 5→30 s ile tekrar
// openStream(): openSseStream('/api/PriceScreens/screen/stream')
//   'board' → board, lastMessageAt = Date.now(), clockOffset = serverTime - Date.now()
//   'ping'  → lastMessageAt = Date.now()
//   'screen-closed' → close, start()   (sunucu çerezi sildi → pairing)
//   'error' → close, backoff ile start()
// now: 1 sn'lik sinyal; stale = isStale(lastMessageAt, now)
```

- [ ] **Step 1: Spec** `screen-connection.spec.ts` — `PriceScreensService` stub + sahte `EventSource`: 401 → `pairing`; 200 → `live`; `screen-closed` → `start()` tekrar çağrılır; 61 sn sessizlik → `stale()` true (fake timers).
- [ ] **Step 2: `TvPairing`** — `openPriceScreenPairing()` → kod `123 456` biçiminde çok büyük (`text-[12vw]` yatayda), 4 sn'de bir `completePriceScreenPairing({ code, secret })`; `paired` → `paired` output; 404 veya süre dolunca yeni kod. Talimat: "Telefonunuzda KuyumSmart → Yönetim → Fiyat Ekranları → Ekran ekle"; `app-language-select` (TV tarayıcısı başka dildeyse).
- [ ] **Step 3: `TvBoard`** — input `board`, `stale`, `moves`, `clock`. Düzen: üst şerit (logo `<img>` yoksa mağaza adı, tarih-saat `clock()`), gövde CSS grid `grid-template-columns: repeat(auto-fit, minmax(28rem, 1fr))` (1920 yatayda 2 sütun, 1080 dikeyde 1), her grup bir kart: başlık + Alış/Satış sütunları; rakamlar `tabular-nums`, `clamp(1.75rem, 3.2vw, 4rem)`; değer `null` ya da `stale` → hücrede **"Fiyat için sorunuz"**; hareket `▲` yeşil / `▼` kırmızı, 1,5 sn `animate` (sınıf `text-accent-success`/`text-accent-error`). Alt şerit: duyuru (varsa, CSS `marquee` animasyonu, `prefers-reduced-motion` ile durur) + `● Canlı · 14:32:05` ya da `Bağlantı yok · son güncelleme 14:30`.
- [ ] **Step 4: `TvScreen`** — `@switch (conn.state().kind)`; tema: `live` iken `document.documentElement.classList.toggle('dark', board.theme === 'Dark')`, bileşen yok olunca önceki hale döndür (ThemeManager'ın `localStorage`'ına yazmadan). Screen Wake Lock: `live` iken `navigator.wakeLock?.request('screen')`, `visibilitychange` ile yeniden al, `DestroyRef`'te bırak. Gece 04:00'te `location.reload()` (bir sonraki 04:00'e `setTimeout`). İmleç 3 sn hareketsizlikte gizlenir.
- [ ] **Step 5:** Route (`landing` gibi, guard yok, `'**'`'dan önce): `{ path: 'tv', loadComponent: () => import('./features/price-screens/tv/tv-screen').then((m) => m.TvScreen), title: 'tv' }`.
- [ ] **Step 6:** i18n `routes.tv`, `priceScreen.*` (buy, sell, live, lastUpdate, offline, askForPrice, group.gold/coins/silver/currency, row.goldBar/scrapGold/silver, pair.title/step1/step2/expires/newCode, inactive).
- [ ] **Step 7:** `npm test`, `npm run lint`; commit `feat(price-screens): the TV page — pairing code, live board, and an honest offline state`.

## Task 13: Yönetim ekranı (`/admin/price-screens`)

**Files:** Create `features/price-screens/admin/{price-screen-list.ts,html}`, `{price-screen-pair-dialog.ts,html}`, `{price-screen-edit-dialog.ts,html}`; Modify `features/admin/admin.routes.ts`, `core/layout/menu-items.ts`, 3× i18n.

- [ ] **Step 1: Liste** (customer-tags kalıbı, mobil önce `<ul>`): `rxResource` → `getPriceScreens(suppressErrors())`; `app-page-header` + "Ekran ekle" (success); bilgi paneli: `{{ origin }}/tv` adresi kopyalanabilir; satır: ad, mağaza, durum rozeti (`lastSeenAt` son 2 dk → "Çevrimiçi", değilse "Son görülme 5 dk önce" / "Hiç bağlanmadı"), düzenle/sil (`ConfirmDialogHelper.confirmDelete`). Durum her 30 sn `reloadWhile` ile tazelenir.
- [ ] **Step 2: Marka kartı:** logo önizleme + `<input type="file" accept="image/png,image/jpeg,image/webp">` (gizli, `pButton` ile tetiklenir) → `uploadTenantLogo({ file })` → yenile; "Kaldır".
- [ ] **Step 3: Döviz kartı:** `p-toggleswitch` `[ngModel]="lookup.tenantSettings()?.showCurrenciesOnPriceScreens"` + `(ngModelChange)`: açmak `ConfirmDialogHelper.confirmAction(() => settings.updatePriceScreenCurrencies({ show: true, acceptLegalNotice: true }), { header, message: yasal uyarı metni, acceptLabel: 'Okudum, sorumluluk bende', severity: 'warn' })`; kapatmak onaysız; başarıda `lookup.patchTenantSettings({ showCurrenciesOnPriceScreens })`; hata/iptalde anahtar geri döner.
- [ ] **Step 4: Eşleştirme diyaloğu:** 6 haneli kod (`inputmode="numeric"`, `pattern`), mağaza `p-select` (`lookup.stores()`; tek mağaza varsa önceden seçili), ad (varsayılan "Vitrin TV"). `submitToApi` → `pairPriceScreen`; başarı → toast "Ekran bağlandı", liste yenile.
- [ ] **Step 5: Düzenleme diyaloğu:** ad, mağaza, tema (Koyu/Açık `p-selectbutton`), duyuru (`p-textarea`, sayaç 280), kalemler: `assets` gruplu onay kutuları (`priceScreen.group.*` başlıkları, `rowLabel` ile TV'deki adıyla). Döviz grubu onay yoksa soluk + "Döviz kapalı" ipucu.
- [ ] **Step 6:** Route `{ path: 'price-screens', loadComponent: () => import('@features/price-screens/admin/price-screen-list').then((m) => m.PriceScreenList), title: 'priceScreens' }`; menü (`admin-price-screens`, `pi pi-desktop`, `valuation`'dan sonra); i18n `routes.priceScreens`, `nav.priceScreens`, `nav.desc.priceScreens`, `priceScreens.*`.
- [ ] **Step 7:** `npm run lint`, `npm run build`; commit `feat(price-screens): the admin screen — pair, name, theme, items, logo and the currency switch`.

## Task 14: Dokümanlar

**Files:** Modify `docs/KUYUMSMART-CONTEXT.md:60` (gerçek kapsam: ons/XAU ve 8 ayar vaadi çıkar, "Yakında"daki coin fiyatları maddesi düşer), `docs/pos/VALUABLES-AND-VALUATION.md` (nakit artık tarafa göre), `docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md` (pencere 20 notu); Create `docs/price-screens/PRICE-SCREENS.md` (`update-reference` skill ile).

- [ ] **Step 1:** `update-reference` skill'ini çalıştır.
- [ ] **Step 2:** Commit `docs(price-screens): the reference, and the context file stops promising what the feed never quoted`.

## Task 15: Doğrulama (bitti demeden önce)

- [ ] `dotnet build src/backend/Api` → 0 hata · `dotnet test src/backend/Tests` → hepsi yeşil (sayı raporlanır).
- [ ] `cd src/angular; npm run lint` → yeni uyarı yok · `npm run build` → başarılı.
- [ ] Tarayıcı (Playwright, gerçek `KuyumSmartTest` verisi): TenantAdmin ile `/admin/price-screens` 375×667'de → ikinci sekmede `/tv` 1920×1080 → kodu gir → ≤ 5 sn'de fiyatlar; 1080×1920 dikey; tema değişikliği ≤ 3 sn'de TV'ye; duyuru; kaldır → TV kod ekranına; TV sekmesini yeniden yükle → eşleşme kalıcı.
- [ ] POS'ta aynı an: bir sikkenin Satış fiyatı TV'dekiyle birebir (ekran görüntüsü).
- [ ] Döviz: onaysız kapalı; onayla açık; USD alış ≠ satış.
- [ ] Güvenlik (API'den, ekran değil): ekran çereziyle `GET /api/Stores` → 401; `StoreStaff` ile `GET /api/PriceScreens` → 403; TV yanıtında `fineness|margin|pureGold` yok (JSON'da ara).
- [ ] Backend'i durdur → açık TV akışı anında kapanır (Task 2); TV 60 sn sonra "Fiyat için sorunuz".
- [ ] Yük testi (Task 9) 300 akış 30 dk; sonuçlar PR açıklamasına.
