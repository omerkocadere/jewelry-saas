# Sepet kuru kilidi: uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fiş, fiyatının söylendiği kurdan ve piyasadan kapansın: sepetin tek bir kur kilidi olsun, mağaza kuru
yalnız stoku saysın.

**Architecture:** Sunucu, sepet ilk fiyatlandığında okunan kur kopyasını (`RateSnapshot`) bir kimlik altında
10 dakika saklar (`RateLocks`, süreç belleği). Kilit kimliği taşıyan her istek bir MediatR davranışıyla o kopyaya
sabitlenir; handler'lar değişmez, çünkü kuru hepsi `IExchangeRateService` üzerinden okur. `Valuer` iki tablo
verir: fiş için piyasa kuru, stok için mağaza kuru. Kasa, kilidi sepetle birlikte tutar; süre dolunca kur
dokunuşla yenilenir, fiyat sepette kendiliğinden değişmez.

**Tech Stack:** .NET 10 / C# 14 (Minimal API, MediatR, EF Core, xUnit, Testcontainers, `ManualTimeProvider`) ·
Angular 22 zoneless (signals, rxResource, PrimeNG 22, Tailwind v4, Transloco, Vitest) · Orval.

**Spec:** `docs/superpowers/specs/2026-10-03-sepet-kuru-kilidi-design.md`

## Global Constraints

- Dal `feat/sale-invoicing`, çalışma ağacı repo kökü. Yeni dal ya da worktree açılmaz. Push yok.
- Çalışma ağacında kullanıcının commit'lenmemiş işi var:
  `src/angular/src/app/features/products/product-form-dialog/product-form-dialog.{html,ts}`. Dokunma, commit'e
  alma, stash'leme. Commit adımları yalnız adı yazılı yolları `git add` eder; `git add -A` ve `git add .` yok.
- Kullanıcının backend'i 5122'de çalışıyor ve `src/backend/*/bin`'i kilitliyor; durdurulmaz. Derleme ve test
  her zaman `--artifacts-path src/backend/Tests/bin/alt` ile. 5123'teki ikinci örnek o klasörü kilitlerken
  `src/backend/Tests/bin/alt2`'ye derlenir.
- `<scratch>` repo dışında geçici bir klasördür (oturumun scratchpad'i); ön yüz derlemesi ve geçici betikler
  oraya yazılır. `--artifacts-path` ise repo içinde kalmalıdır: testler repo kökünü test ikililerinden yukarı
  yürüyerek bulur.
- İkinci backend örneği açılırken `ASPNETCORE_ENVIRONMENT=Development` şart; yoksa Production'da **prod
  veritabanına** bağlanır. Logda `Hosting environment: Development` görülmeden istek atılmaz.
- `src/angular/src/app/core/api/` elle düzenlenmez; Görev 6 yeniden üretir.
- Docker Desktop açık olmalı. Atlanan test geçmiş sayılmaz: beklenen 0 skipped (canlı PayFlex kimliği isteyen
  7 `PayFlexTestEnvironmentTests` hariç).
- Commit mesajları İngilizce ve repo üslubunda; sonu `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Kilit süresi 10 dakika: `ExchangeRateOptions.RateLockMinutes` (`ExchangeRate:RateLockMinutes`). Mağaza ayarı
  değil.
- Kur istemciden kabul edilmez; istemci yalnız `rateLockId` taşır.
- Kasa yalnız `RateLock.Expired` kodunu "kur eskidi" sayar. Kilit açmanın başka her hatası (askıdaki
  abonelikte 403, ağ hatası) genel hata bildirimine kalır ve sepete satır eklenmez.
- Geriye uyumluluk yazılmaz: `CompleteSaleDocumentCommand.RateLockId` zorunlu, kilitsiz fiş yok.
- Fiyat sepette kendiliğinden değişmez. Kur yenileme dokunuşla olur; saat yalnız ekran durumunu çevirir, istek
  atmaz.
- Ürün metninde "mağaza", asla "dükkân". Metinler üç dilde: backend
  `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json`, frontend
  `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`.
- Mobil önce: kasadaki her yeni durum 375×667'de doğrulanır.
- Tek sunucu varsayımı: kilitler süreç belleğinde.
- Doğrulama çıtası: `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt` hatasız;
  `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt` yeşil; `cd src/angular` içinde
  `npm run lint` yeni uyarı yok, `npx ng test --watch=false` yeşil, `npx ng build --output-path <scratch>/ngbuild`
  başarılı (`wwwroot`'a yazılmaz: çalışan uygulama oradan servis ediyor).

## Görev sırası

B1 → B2 → B3 → B4 → B5 → 6 → F0 → F1 → F2 → F3 → F4 → F5 → 13 → 14. B görevleri backend, F görevleri
ön yüz; 6 API istemcisini üretir, 13 dokümanlar, 14 bütünün doğrulanması. Sıra bağlayıcıdır: her görev
bir öncekinin bıraktığı koda göre yazıldı.

## Review Focus

- **Sunucu yeniden başlar, açık sepetin kilidi artık yok:** Tamamla `RateLock.Expired` alır; kasa "Kur eskidi"
  durumuna geçer, sepet aynen kalır, satıcı tek dokunuşla devam eder. → Görev B4'teki bilinmeyen kimlik testi ve
  Görev F1'deki "is stale when the server refuses its lock, with every line where it was" testi; bağlantının
  kendisi Görev 14 Senaryo B'de.
- **Kilit, Tamamla isteği yoldayken dolar:** istemcinin sayacı henüz dolmamıştır, sunucu reddeder; fiş
  yazılmaz, çift fiş oluşmaz, aynı yenileme akışı açılır. → Görev B5'teki
  `AFisWhoseLockIsUnknownOrHasExpired_IsRefused_AndNothingIsWritten` ve Görev F4'teki "is not sealed on a fresh
  lock once its own has lapsed" testi.
- **Boş sepette iki ürün art arda okutulur:** tek kilit açılır, iki satır aynı kurdan fiyatlanır. → Görev F1'deki
  "puts two pricing actions that overlap on one lock" testi.
- **Satıcı boş sepette diyaloğu açıp kapatır, dakikalar sonra ürün okutur:** eski kilit kullanılmaz, yeni kilit
  açılır. → Görev F1'deki "opens a new one for every pricing action while the basket stays empty" testi.
- **Mağaza günün has fiyatını girmiş:** fiş yine piyasadan mühürlenir, etiket fiyatından satış zarar onayı
  sormaz; Kasa kartı mağaza kurundan sayar. → Görev B1'deki testler.

---

## Dosya haritası (backend)

> Satır numaraları `feat/sale-invoicing` dalının `77d9f6bf` commit'ine göredir. Önceki bir görev dosyayı
> kaydırmışsa "eski" bloğu metniyle eşleştir.
>
> Komutlar (kullanıcının 5122'deki backend'i `bin/`'i kilitlediği için her zaman ayrı artifacts yolu):
> build `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt`, test
> `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "…"`.
> Docker Desktop açık olmalı; `[RequiresDockerFact]` testleri Docker yokken **atlanır** ve atlanan test geçmiş
> sayılmaz: her test adımının çıktısında `Skipped: 0` aranır.
>
> Commit adımları yalnız sayılan yolları ekler. `src/angular/src/app/features/products/product-form-dialog/*`
> kullanıcının kendi değişikliğidir; hiçbir commit'e girmez (`git add -A` / `git add .` yok).

| Dosya | Sorumluluk | Durum |
| --- | --- | --- |
| `src/backend/Application/Valuables/Common/Valuer.cs` | İki tablo: belge (yalnız piyasa) ve stok (mağaza kuru piyasanın üstünde); çarpanlar bir kez | değişir (B1) |
| `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs` | Fiş belge tablosundan mühürlenir (B1); `RateLockId` zorunlu, `IRateLocked` (B5) | değişir (B1, B5) |
| `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommandValidator.cs` | `RateLockId` boş olamaz | değişir (B5) |
| `src/backend/Application/Valuables/GetCounterRate/GetCounterRateQuery.cs` | Kasa kuru piyasadan (`FineGramRates`) (B1); `RateLockId` taşır (B5) | değişir (B1, B5) |
| `src/backend/Application/Assets/GetAssets/GetAssetsQuery.cs` | Stok tablosunu okur | değişir (B1) |
| `src/backend/Application/Vaults/Common/VaultSummaryMapper.cs` | Stok tablosunu okur (Kasa kartı; `GetMyVaultsQuery`, `GetVaultSummaryQuery`) | değişir (B1) |
| `src/backend/Application/VaultTransfers/Common/VaultTransferMapper.cs` | Stok tablosunu okur (`GetVaultTransfersQuery`, `GetVaultTransferQuery`) | değişir (B1) |
| `src/backend/Application/Valuables/Common/FineGramRates.cs` | Yalan söyleyen yorumlar | değişir (B1, yalnız yorum) |
| `src/backend/Application/Products/Common/ProductPriceGuard.cs` | Yalan söyleyen yorum | değişir (B1, yalnız yorum) |
| `src/backend/Domain/Valuables/TenantFineRate.cs` | Yalan söyleyen yorum | değişir (B1, yalnız yorum) |
| `src/backend/Domain/Valuables/ValuationBoard.cs` | `FineRate.Source` yorumu | değişir (B1, yalnız yorum) |
| `src/backend/Domain/ExchangeRates/PureGoldRateSource.cs` | `Shop` artık fişe yazılmaz | değişir (B1, yalnız yorum) |
| `src/backend/Api/Endpoints/Valuations.cs` | `GetCounterRate` açıklaması (B1); `RateLockId` taşıyan uçlar, `POST rate-locks` (B5) | değişir (B1, B5) |
| `src/backend/Application/Common/Models/RateResults.cs` | `RateLock(Guid Id, DateTimeOffset ExpiresAt)` | değişir (B2) |
| `src/backend/Infrastructure/Services/ExchangeRates/RateLocks.cs` | Süreç belleğindeki kilit tablosu (singleton) | yeni (B2) |
| `src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateOptions.cs` | `RateLockMinutes` (varsayılan 10, 1–60) | değişir (B2) |
| `src/backend/Api/appsettings.json` | `ExchangeRate:RateLockMinutes` | değişir (B2) |
| `src/backend/Infrastructure/DependencyInjection.cs` | `RateLocks` singleton kaydı | değişir (B2) |
| `src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md` | Ayar tablosu, kaynak listesi (B2); kilit paragrafı (B3) | değişir (B2, B3) |
| `src/backend/Application/Common/Interfaces/Services/IExchangeRateService.cs` | `OpenLockAsync`, `TryPin` | değişir (B3) |
| `src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateService.cs` | İstek kopyası `RateSnapshot` olarak tutulur; kilit açma ve sabitleme | değişir (B3) |
| `src/backend/Application/Common/Interfaces/Messaging/IRateLocked.cs` | İsteğin üzerindeki işaret | yeni (B4) |
| `src/backend/Application/Common/Behaviours/RateLockBehaviour.cs` | Kimlik doluysa sabitle; olmuyorsa `RateLock.Expired` | yeni (B4) |
| `src/backend/Domain/ExchangeRates/RateLockErrors.cs` | `RateLock.Expired` (409) | yeni (B4) |
| `src/backend/Application/DependencyInjection.cs` | Pipeline'a `RateLockBehaviour` | değişir (B4) |
| `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json` | `RateLock.Expired` (B4); `PropertyName.RateLockId` (B5) | değişir (B4, B5) |
| `src/backend/Application/Valuables/OpenRateLock/OpenRateLockCommand.cs` | `OpenRateLockCommand`, `RateLockDto`, handler | yeni (B5) |
| `src/backend/Application/Products/ScanProduct/ScanProductQuery.cs` | `RateLockId` taşır | değişir (B5) |
| `src/backend/Application/Products/GetById/GetProductByIdQuery.cs` | `RateLockId` taşır | değişir (B5) |
| `src/backend/Application/Valuables/ValueValuable/ValueValuableQuery.cs` | `RateLockId` taşır | değişir (B5) |
| `src/backend/Application/Valuables/GetPriceBoard/GetPriceBoardQuery.cs` | `RateLockId` taşır | değişir (B5) |
| `src/backend/Api/Endpoints/Products.cs` | `rateLockId` sorgu parametresi (scan, by id) | değişir (B5) |
| `src/backend/Api/Endpoints/Sales.cs` | `CompleteSale` açıklaması ve 409 yorumu | değişir (B5) |
| `src/backend/Tests/Sales/CompleteSaleRateTests.cs` | Fişin mühür kuru: piyasa (B1), kilit (B5) | yeni (B1), değişir (B5) |
| `src/backend/Tests/Valuables/ValuerTests.cs` | İki tablo | değişir (B1) |
| `src/backend/Tests/Valuables/CounterRateTests.cs` | Kasa kuru piyasadan; SQL'siz | yeniden yazılır (B1) |
| `src/backend/Tests/Valuables/TenantRateSheetTests.cs` | `BoardAsync` → `DocumentBoardAsync` | değişir (B1) |
| `src/backend/Tests/ExchangeRates/RateLocksTests.cs` | Açılış, bulma, süre dolumu, bilinmeyen kimlik, süpürme | yeni (B2) |
| `src/backend/Tests/ExchangeRates/ExchangeRateOptionsTests.cs` | `RateLockMinutes` varsayılanı ve sınırı | değişir (B2) |
| `src/backend/Tests/TestSupport/LiveExchangeRates.cs` | Gerçek `ExchangeRateService`'i DI dışında kuran yardımcı | yeni (B3) |
| `src/backend/Tests/TestSupport/StubExchangeRateService.cs` | Arayüzün iki yeni üyesi | değişir (B3) |
| `src/backend/Tests/ExchangeRates/ExchangeRateServiceTests.cs` | Sabitlenen kopyadan okuma; yardımcılar `LiveExchangeRates`'e | değişir (B3) |
| `src/backend/Tests/Common/RateLockBehaviourTests.cs` | Davranış (B4); kilidi taşıyan altı istek (B5) | yeni (B4), değişir (B5) |
| `src/backend/Tests/Valuables/OpenRateLockTests.cs` | `RateLockDto` ve `LifetimeSeconds` | yeni (B5) |
| `src/backend/Tests/Sales/RateLockIsRequiredTests.cs` | Validator: kilitsiz fiş yok | yeni (B5) |
| `src/backend/Tests/Sales/CompleteSaleTransactionTests.cs`, `CompleteSaleMixedKindsTests.cs`, `SaleProfitTests.cs`, `src/backend/Tests/Vaults/TypedRateIsBoundedTests.cs`, `SterlingCannotEnterADrawerTests.cs` | `CompleteSaleDocumentCommand` çağrı yerleri (5) | değişir (B5) |

`Valuer` çağıranlarının tam dökümü (HEAD'de `valuer.BoardAsync` / `valuer.RateAsync`):

| Çağıran | Satır | Tablo |
| --- | --- | --- |
| `CompleteSaleDocumentCommandHandler.WriteAsync` | `Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs:248` | belge |
| `GetCounterRateQueryHandler` (`RateAsync`) | `Application/Valuables/GetCounterRate/GetCounterRateQuery.cs:53` | belge (artık `FineGramRates.ForAsync`) |
| `GetAssetsQueryHandler` | `Application/Assets/GetAssets/GetAssetsQuery.cs:121` | stok |
| `VaultSummaryMapper.MapAsync` | `Application/Vaults/Common/VaultSummaryMapper.cs:47` | stok |
| ↳ `GetMyVaultsQueryHandler` | `Application/Vaults/GetMyVaults/GetMyVaultsQuery.cs:44` | stok (mapper üzerinden) |
| ↳ `GetVaultSummaryQueryHandler` | `Application/Vaults/GetVaultSummary/GetVaultSummaryQuery.cs:36` | stok (mapper üzerinden) — **listende yoktu** |
| `VaultTransferMapper.MapAsync` | `Application/VaultTransfers/Common/VaultTransferMapper.cs:63` | stok |
| ↳ `GetVaultTransfersQueryHandler` | `Application/VaultTransfers/GetList/GetVaultTransfersQuery.cs:79` | stok (mapper üzerinden) — **listende yoktu** |
| ↳ `GetVaultTransferQueryHandler` | `Application/VaultTransfers/GetDetail/GetVaultTransferQuery.cs:65` | stok (mapper üzerinden) — **listende yoktu** |
| `Valuer.LoadAsync` (kendi içi, `RateAsync`) | `Application/Valuables/Common/Valuer.cs:105,108` | iki tabloya ayrılır |

Üç "listende yoktu" satırı `Valuer`'ı yalnız mapper'a iletir; kendi dosyaları değişmez.

---

## Dosya haritası (frontend)

Satır numaraları `77d9f6bf` (dalın bugünkü ucu) içindir; önceki görevler dosyayı kaydırdıkça numara değil
alıntılanan metin esas alınır. `src/angular/` öneki kısaltıldı: `app/…` = `src/angular/src/app/…`.

| Dosya | Sorumluluk | Durum |
| --- | --- | --- |
| `app/shared/pricing/rate-lock.ts` | Bir kur kilidini tutmanın bütün kuralı: yerel bitiş (`lifetimeSeconds` − 5 sn), paylaşılan açılış, süre dolumu, sunucunun reddi | yeni (F1) |
| `app/shared/pricing/rate-lock.spec.ts` | Yukarıdakinin testleri | yeni (F1) |
| `app/features/pos/shared/sale-draft.ts` | Kilit sepetin: `rateLock`, `lockForPricing`, `rateStale`, `lockForSealing`, `reprice`; `DraftTender.labelPrice`; `isAtLabel` | değişir (F1, F2, F3, F4) |
| `app/features/pos/shared/sale-draft.spec.ts` | Kilit kuralları, etiketler, `reprice` | değişir (F1, F2, F3, F4) |
| `app/features/pos/shared/rate-renewal.ts` | Kur yenileme: satırların mağaza fiyatını yeni kilitten oku, etiket fiyatındaki/elle yazılan ayrımı, iki seçenek | yeni (F3) |
| `app/features/pos/shared/rate-renewal.spec.ts` | Yukarıdakinin testleri | yeni (F3) |
| `app/features/pos/shared/valuable-quote.ts` | `valuableQuery`; fiyat isteği kilidi taşır, kilit yokken hiç sorulmaz | değişir (F2) |
| `app/features/pos/shared/valuable-quote.spec.ts` | `valuableQuery` testleri | yeni (F2) |
| `app/features/pos/shared/price-board.ts` | Tahta kilidi taşır, kilit yokken hiç sorulmaz | değişir (F2) |
| `app/features/pos/shared/counter-tray/counter-tray.ts` | `rateLockId` girişi, `opened` ve `lockRefused` çıkışları | değişir (F2) |
| `app/features/pos/shared/counter-tray/counter-tray.spec.ts` | Tepsi açılışı, kilitli tahta | değişir (F2) |
| `app/features/pos/shared/basket-lines/basket-rows.spec.ts` | `DraftTender` örneğine `labelPrice` | değişir (F2) |
| `app/features/pos/item-dialog/item-dialog.ts` | Kilitli fiyat isteği; satır `labelPrice` taşır | değişir (F2) |
| `app/features/pos/tender-dialog/tender-dialog.ts` | Aynısı, alış tarafı | değişir (F2) |
| `app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.{ts,html}` | Kur kilitten sorulur (F2); "Sepet kuru", kalan süre, "Kuru yenile" (F4) | değişir (F2, F4) |
| `app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.spec.ts` | Kilitli okuma, elle girilen kurun korunması, geri sayım | değişir (F2, F4) |
| `app/features/pos/pos-screen/pos-screen.ts` | Tamamla'da kilit (F0); kilidi sepete verme (F1); fiyatlama eylemleri (F2); yenileme, süre dolumu, iki seçenek (F4) | değişir (F0, F1, F2, F4) |
| `app/features/pos/pos-screen/pos-screen.html` | Kilit bağlamaları (F2); "Kur eskidi", iki seçenek (F4) | değişir (F2, F4) |
| `app/features/products/quick-sale-dialog/quick-sale-dialog.{ts,html}` | Satışta kilit (F0); dialogun kendi kilidi, süre dolunca yeniden fiyat (F5) | değişir (F0, F5) |
| `app/features/ai-studio/ai-studio.ts` | `getProductById`'nin yeni imzasına uyum (tek satır) | değişir (F0) |
| `public/assets/i18n/{tr-TR,en-US,de-DE}.json` | `rate.*` (F2, F4), `productDetail.quickSale.priceRenewed` (F5) | değişir (F2, F4, F5) |
| `app/core/api/**` | Görev 6'nın ürettiği istemci; elle dokunulmaz, yalnız F0'ın commit'ine girer | üretilmiş |

---

### Görev B1: Fiş piyasadan mühürlenir

**Files:**
- Modify: `src/backend/Application/Valuables/Common/Valuer.cs` (tam dosya, 1-119)
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs:239-248`
- Modify: `src/backend/Application/Valuables/GetCounterRate/GetCounterRateQuery.cs` (tam dosya, 1-65)
- Modify: `src/backend/Application/Assets/GetAssets/GetAssetsQuery.cs:116-121`
- Modify: `src/backend/Application/Vaults/Common/VaultSummaryMapper.cs:21-23, 47`
- Modify: `src/backend/Application/VaultTransfers/Common/VaultTransferMapper.cs:46-49, 63`
- Modify (yalnız yorum): `src/backend/Application/Valuables/Common/FineGramRates.cs:14-17, 23-28, 53-55`
- Modify (yalnız yorum): `src/backend/Application/Products/Common/ProductPriceGuard.cs:42-45`
- Modify (yalnız yorum): `src/backend/Domain/Valuables/TenantFineRate.cs:8-23`
- Modify (yalnız yorum): `src/backend/Domain/Valuables/ValuationBoard.cs:7-10`
- Modify (yalnız yorum): `src/backend/Domain/ExchangeRates/PureGoldRateSource.cs` (tam dosya, 1-38)
- Modify (yalnız yorum): `src/backend/Api/Endpoints/Valuations.cs:52-57`
- Test (yeni): `src/backend/Tests/Sales/CompleteSaleRateTests.cs`
- Test: `src/backend/Tests/Valuables/ValuerTests.cs:99-123, 129-135, 146-152, 163-167, 185-199, 218, 223-236`
- Test: `src/backend/Tests/Valuables/CounterRateTests.cs` (tam dosya, 1-131)
- Test: `src/backend/Tests/Valuables/TenantRateSheetTests.cs:283`

**Interfaces:**
- Consumes: `FineGramRates.ForAsync(FineMetal, DisplayCurrency, CancellationToken) : Task<FineRate?>` (değişmez), `TenantRateSheet.FineRatesAsync` (değişmez).
- Produces:
  - `Task<ValuationBoard> Valuer.DocumentBoardAsync(CancellationToken cancellationToken)` — kurlar yalnız `FineGramRates`'ten.
  - `Task<ValuationBoard> Valuer.HoldingsBoardAsync(CancellationToken cancellationToken)` — bugünkü bileşim (mağaza kuru piyasanın üstünde).
  - `Valuer.BoardAsync` ve `Valuer.RateAsync` **kalkar**.
  - `GetCounterRateQueryHandler(FineGramRates rates, IExchangeRateService exchangeRates)`. `CounterRateDto`'nun şekli değişmez; `Source` artık yalnız `Feed` ya da `null`.

- [ ] **Step 1: Failing testleri yaz**

Önce fişin kendisi. Yeni dosya `src/backend/Tests/Sales/CompleteSaleRateTests.cs` (bugünkü kodla derlenir, davranışla kırılır):

```csharp
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// The rate a fiş is sealed at: the market's, whatever the shop says its stock is worth that day.
/// </summary>
/// <remarks>
/// <para>The ring: 14 ayar, 2,00 gr, 272 milyem işçilik, no margin. <c>(0,272 + 0,585) × 2,00 = 1,714</c> has,
/// which at the feed's ₺7.000 is a label of exactly <b>₺11.998</b>.</para>
///
/// <para>Through the real handler against a real server, because the shop's has fiyatı is a row and the
/// seal is a column: the question is which of the two rates reaches the document that gets written.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class CompleteSaleRateTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private const decimal FeedHasAltin = 7_000m;
    private const decimal RingHas = 1.714m;
    private const decimal RingLabel = 11_998m;

    private static readonly DateTimeOffset RungAt = new(2026, 10, 3, 10, 8, 0, TimeSpan.Zero);

    /// <param name="OwnerId">A real account: the sold piece records who sold it, through a foreign key.</param>
    private sealed record Shop(int KasaId, int RingId, int OwnerId);

    [RequiresDockerFact]
    public async Task OnADayTheShopSetItsOwnHasFiyati_AFisIsStillSealedAtTheMarket()
    {
        var shop = await SeedAsync(netWeight: 2.00m, workmanship: 0.272m);

        // Above the market on purpose. Sealed at this, the ring would cost 1,714 × 7.200 = ₺12.340,80 and
        // its own label — priced off the feed — would read as a sale at a loss.
        await SetShopRateAsync(7_200m);

        try
        {
            var feed = new StubExchangeRateService(gramRate: FeedHasAltin, silverGramRate: 60m);

            // No AcceptLoss: a piece sold at its label is not a loss to confirm.
            var result = await CompleteAsync(shop, _ => feed, RingLabel);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

            var fis = await ReadAsync(result.Value);

            Assert.Equal(FeedHasAltin, fis.PureGoldRate);
            Assert.Equal(PureGoldRateSource.Feed, fis.PureGoldRateSource);

            // The money counts at the rate the label was priced from, so a piece sold at its label with
            // no margin earns exactly nothing — not the gap between two rates.
            Assert.Equal(RingHas, Assert.Single(fis.Tenders).FineValue);
            Assert.Equal(0m, Assert.Single(fis.Profits).Amount);
        }
        finally
        {
            await SetShopRateAsync(null);
            await ClearAsync();
        }
    }

    /// <summary>Rings the ring up for cash at <paramref name="price"/>, as its owner, through the real handler.</summary>
    /// <param name="ratesOn">
    /// The request's rate service, built over the request's own context. A stub ignores the context; the
    /// real service reads through it.
    /// </param>
    private async Task<Result<int>> CompleteAsync(
        Shop shop,
        Func<ApplicationDbContext, IExchangeRateService> ratesOn,
        decimal price
    )
    {
        var user = new FakeCurrentUser { UserId = shop.OwnerId };
        await using var db = fixture.CreateContext(user);

        var (handler, command) = Fis(db, user, shop, ratesOn(db), price);

        return await handler.Handle(command, CancellationToken.None);
    }

    /// <summary>The ring sold for cash at <paramref name="price"/>, and the handler that rings it up.</summary>
    /// <remarks>
    /// One rate sheet and one <see cref="FineGramRates"/> between the handler's collaborators, the way one
    /// request's scope hands them out — and the real <see cref="ValuationService"/>, so every rate the fiş
    /// reads goes through the one <paramref name="exchangeRates"/>.
    /// </remarks>
    private static (CompleteSaleDocumentCommandHandler Handler, CompleteSaleDocumentCommand Command) Fis(
        ApplicationDbContext db,
        FakeCurrentUser user,
        Shop shop,
        IExchangeRateService exchangeRates,
        decimal price
    )
    {
        var sheet = RateSheets.Fresh(db, user);
        var catalog = StubGoldCoinCatalog.Empty;
        var rates = new FineGramRates(exchangeRates);

        var handler = new CompleteSaleDocumentCommandHandler(
            db,
            user,
            new ValuationService(sheet, exchangeRates, catalog),
            catalog,
            exchangeRates,
            new VaultPosting(db),
            rates,
            new Valuer(sheet, catalog, rates),
            new FixedTimeProvider(RungAt),
            NullLogger<CompleteSaleDocumentCommandHandler>.Instance
        );

        var command = new CompleteSaleDocumentCommand(
            shop.KasaId,
            CounterpartyId: null,
            DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: RungAt,
            Notes: null,
            Items: [new SaleItemInput(shop.RingId, null, null, null, null, 1m, PriceBasis.PerUnit, price, null)],
            Tenders:
            [
                new SaleTenderInput(
                    TenderKind.Cash,
                    SettlementUnit.TRY,
                    Purity: null,
                    GoldCoinId: null,
                    Quantity: price,
                    PriceBasis.PerUnit,
                    Price: 1m,
                    Card: null,
                    SettlementVaultId: null,
                    Description: null
                ),
            ]
        );

        return (handler, command);
    }

    private async Task<SaleDocument> ReadAsync(int documentId)
    {
        await using var db = fixture.CreateContext();

        return await db.SaleDocuments.AsNoTracking().Include(d => d.Tenders).SingleAsync(d => d.Id == documentId);
    }

    /// <summary>This shop's has altın fiyatı in lira for today, or none. Replaced, not added to.</summary>
    private async Task SetShopRateAsync(decimal? gramPrice)
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantFineRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Tenant && r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.TRY)
            .ExecuteDeleteAsync(CancellationToken.None);

        if (gramPrice is { } price)
        {
            db.TenantFineRates.Add(
                new TenantFineRate
                {
                    TenantId = Tenant,
                    Metal = FineMetal.Gold,
                    Currency = DisplayCurrency.TRY,
                    GramPrice = price,
                    // A figure counts only on the day it is for — see TenantFineRate.Day.
                    Day = TimeProvider.System.GetShopToday(),
                }
            );
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>One store, one drawer, one 14-ayar ring on its shelf, and an account to sell it.</summary>
    private async Task<Shop> SeedAsync(decimal netWeight, decimal workmanship)
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.VaultBalances.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var owner = await CounterSeller.EnsureAsync(db);

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        var category = new Category { Code = "YZK", Name = "Yüzük" };
        db.Stores.Add(store);
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        kasa.TenantId = Tenant;
        db.Vaults.Add(kasa);

        var ring = new Product
        {
            TenantId = Tenant,
            StoreId = store.Id,
            CategoryId = category.Id,
            Code = "YZK-0001",
            State = ProductState.Active,
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
        };
        db.Products.Add(ring);
        await db.SaveChangesAsync();

        return new Shop(kasa.Id, ring.Id, owner.UserId!.Value);
    }

    /// <summary>
    /// What this class writes that holds a drawer or a piece in place — before the test and after it.
    /// </summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.SaleDocumentCounters.ExecuteDeleteAsync();
    }
}
```

Tohum ve temizlik `CompleteSaleTransactionTests.cs:238-304`'ün aynısıdır (Depo ve banka hesabı hariç); `SetShopRateAsync`
`CounterRateTests.cs:105-130`'dan taşındı (o dosya aşağıda SQL'siz yazılıyor).

Sonra `Valuer`'ın iki tablosu. `src/backend/Tests/Valuables/ValuerTests.cs`:

Eski (`ValuerTests.cs:99-123`):

```csharp
    /// <summary>
    /// <b>The shop's own has fiyatı beats both the feed and the counter.</b> It is the owner declaring
    /// what their shop trades at, exactly as a has çarpanı is — where a figure typed on one fiş is a
    /// seller working around an outage and may never overrule a live quote.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheShopsOwnHasFiyati_BeatsTheFeedAndTheCounter()
    {
        var coin = await SeedAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);
        await SeedFineRateAsync(FineMetal.Silver, 55m);

        var board = await BoardAsync(coin);

        // Gold: the counter typed 7.000 into a silent feed, and the shop's own figure still wins.
        var gold = board.RateFor(FineMetal.Gold, DisplayCurrency.TRY);
        Assert.Equal(6_800m, gold!.Price);
        Assert.Equal(PureGoldRateSource.Shop, gold.Source);

        // Silver: the feed is quoting 60 and the shop's 55 wins anyway — which is also the only way a
        // silver fiş can be valued at all when the feed is down, since nothing types a silver rate.
        var silver = board.RateFor(FineMetal.Silver, DisplayCurrency.TRY);
        Assert.Equal(55m, silver!.Price);
        Assert.Equal(PureGoldRateSource.Shop, silver.Source);
    }
```

Yeni:

```csharp
    /// <summary>
    /// <b>On the board the shop's holdings are counted on, its own has fiyatı beats both the feed and
    /// the counter.</b> It is the owner declaring what their stock is worth today — where a figure typed
    /// on one fiş is a seller working around an outage.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheShopsOwnHasFiyati_CountsWhatTheShopHolds()
    {
        var coin = await SeedAsync();
        await ClearFineRatesAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);
        await SeedFineRateAsync(FineMetal.Silver, 55m);

        var board = await HoldingsBoardAsync(coin);

        // Gold: the counter typed 7.000 into a silent feed, and the shop's own figure still wins.
        var gold = board.RateFor(FineMetal.Gold, DisplayCurrency.TRY);
        Assert.Equal(6_800m, gold!.Price);
        Assert.Equal(PureGoldRateSource.Shop, gold.Source);

        // Silver: the feed is quoting 60 and the shop's 55 wins anyway.
        var silver = board.RateFor(FineMetal.Silver, DisplayCurrency.TRY);
        Assert.Equal(55m, silver!.Price);
        Assert.Equal(PureGoldRateSource.Shop, silver.Source);
    }

    /// <summary>
    /// <b>And it seals no fiş.</b> The board a document is measured on carries the market's rates and
    /// nothing over them, with the very rows above in the table — while the same request's Kasa still
    /// reads the shop's figure, and both count metal at one set of çarpanları.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheShopsOwnHasFiyati_NeverReachesTheBoardAFisIsSealedOn()
    {
        var coin = await SeedAsync();
        await ClearFineRatesAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);
        await SeedFineRateAsync(FineMetal.Silver, 55m);

        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);
        var valuer = ValuerOn(db, user, StubGoldCoinCatalog.Holding(coin));

        var document = await valuer.DocumentBoardAsync(CancellationToken.None);
        var holdings = await valuer.HoldingsBoardAsync(CancellationToken.None);

        // The fiş: gold is the figure typed into the feed's silence, silver the feed's own.
        var gold = document.RateFor(FineMetal.Gold, DisplayCurrency.TRY);
        Assert.Equal(TypedHasAltin, gold!.Price);
        Assert.Equal(PureGoldRateSource.Entered, gold.Source);

        var silver = document.RateFor(FineMetal.Silver, DisplayCurrency.TRY);
        Assert.Equal(HasGumusTry, silver!.Price);
        Assert.Equal(PureGoldRateSource.Feed, silver.Source);

        // The Kasa, on the same request: the shop's own.
        Assert.Equal(PureGoldRateSource.Shop, holdings.RateFor(FineMetal.Gold, DisplayCurrency.TRY)!.Source);

        // One table of çarpanları for both, read once.
        Assert.Same(document.FineConversions, holdings.FineConversions);
    }
```

Eski (`ValuerTests.cs:129-135`):

```csharp
    [RequiresDockerFact]
    public async Task APairTheShopHasNotSet_StaysOnTheMarket()
    {
        var coin = await SeedAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);

        var silver = (await BoardAsync(coin)).RateFor(FineMetal.Silver, DisplayCurrency.TRY);
```

Yeni:

```csharp
    [RequiresDockerFact]
    public async Task APairTheShopHasNotSet_StaysOnTheMarket()
    {
        var coin = await SeedAsync();
        await ClearFineRatesAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);

        var silver = (await HoldingsBoardAsync(coin)).RateFor(FineMetal.Silver, DisplayCurrency.TRY);
```

Eski (`ValuerTests.cs:146-152`):

```csharp
    [RequiresDockerFact]
    public async Task TheShopsRateCarriesTheMomentItWasSet()
    {
        var coin = await SeedAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);

        var gold = (await BoardAsync(coin)).RateFor(FineMetal.Gold, DisplayCurrency.TRY);
```

Yeni:

```csharp
    [RequiresDockerFact]
    public async Task TheShopsRateCarriesTheMomentItWasSet()
    {
        var coin = await SeedAsync();
        await ClearFineRatesAsync();
        await SeedFineRateAsync(FineMetal.Gold, 6_800m);

        var gold = (await HoldingsBoardAsync(coin)).RateFor(FineMetal.Gold, DisplayCurrency.TRY);
```

Eski (`ValuerTests.cs:163-167`):

```csharp
    /// <summary>
    /// Gold goes through <see cref="FineGramRates"/> so a figure the counter typed while the feed was
    /// silent reaches the board; silver comes straight off the feed, because nothing types a silver
    /// rate — the shop's own has fiyatı is the only way to give silver one.
    /// </summary>
```

Yeni (gövdesi değişmez; `BoardAsync(coin)` aşağıda belge tablosunu döndürür):

```csharp
    /// <summary>
    /// On the board a fiş is sealed on, gold goes through <see cref="FineGramRates"/> so a figure the
    /// counter typed while the feed was silent reaches it; silver comes straight off the feed, because
    /// nothing types a silver rate.
    /// </summary>
```

Eski (`ValuerTests.cs:185-199`):

```csharp
    /// <summary>
    /// The board is the request's snapshot, so the second ask is the same object — not a second query
    /// and, more to the point, not a second reading of the rate.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheBoardIsBuiltOnce_AndHandedBackAfterwards()
    {
        var coin = await SeedAsync();

        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);
        var valuer = ValuerOn(db, user, StubGoldCoinCatalog.Holding(coin));

        Assert.Same(await valuer.BoardAsync(CancellationToken.None), await valuer.BoardAsync(CancellationToken.None));
    }
```

Yeni:

```csharp
    /// <summary>
    /// A board is the request's snapshot, so the second ask is the same object — not a second query
    /// and, more to the point, not a second reading of the rate. True of each of the two.
    /// </summary>
    [RequiresDockerFact]
    public async Task EachBoardIsBuiltOnce_AndHandedBackAfterwards()
    {
        var coin = await SeedAsync();

        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);
        var valuer = ValuerOn(db, user, StubGoldCoinCatalog.Holding(coin));

        Assert.Same(
            await valuer.DocumentBoardAsync(CancellationToken.None),
            await valuer.DocumentBoardAsync(CancellationToken.None)
        );
        Assert.Same(
            await valuer.HoldingsBoardAsync(CancellationToken.None),
            await valuer.HoldingsBoardAsync(CancellationToken.None)
        );
    }
```

Eski (`ValuerTests.cs:218`):

```csharp
        await valuer.BoardAsync(CancellationToken.None);
```

Yeni:

```csharp
        await valuer.DocumentBoardAsync(CancellationToken.None);
```

Eski (`ValuerTests.cs:223-236`):

```csharp
    /// <summary>A board for this shop, with the typed gold rate declared first — as a handler must.</summary>
    private async Task<ValuationBoard> BoardAsync(GoldCoin coin, GoldCoin? alsoInCatalog = null)
    {
        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        var catalog = alsoInCatalog is null
            ? StubGoldCoinCatalog.Holding(coin)
            : new StubGoldCoinCatalog(
                new Dictionary<int, GoldCoin> { [coin.Id] = coin, [alsoInCatalog.Id] = alsoInCatalog }
            );

        return await ValuerOn(db, user, catalog).BoardAsync(CancellationToken.None);
    }
```

Yeni:

```csharp
    /// <summary>
    /// The board a fiş is sealed on, for this shop, with the typed gold rate declared first — as a handler must.
    /// </summary>
    private Task<ValuationBoard> BoardAsync(GoldCoin coin, GoldCoin? alsoInCatalog = null) =>
        BoardAsync(coin, alsoInCatalog, valuer => valuer.DocumentBoardAsync(CancellationToken.None));

    /// <summary>The board this shop's holdings are counted on — the same request, asked the other question.</summary>
    private Task<ValuationBoard> HoldingsBoardAsync(GoldCoin coin) =>
        BoardAsync(coin, alsoInCatalog: null, valuer => valuer.HoldingsBoardAsync(CancellationToken.None));

    private async Task<ValuationBoard> BoardAsync(
        GoldCoin coin,
        GoldCoin? alsoInCatalog,
        Func<Valuer, Task<ValuationBoard>> read
    )
    {
        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        var catalog = alsoInCatalog is null
            ? StubGoldCoinCatalog.Holding(coin)
            : new StubGoldCoinCatalog(
                new Dictionary<int, GoldCoin> { [coin.Id] = coin, [alsoInCatalog.Id] = alsoInCatalog }
            );

        return await read(ValuerOn(db, user, catalog));
    }
```

`SeedFineRateAsync`'in (`ValuerTests.cs:249-272`) hemen altına ekle. Bugün bu sınıfta bir test altın/gümüş satırını bırakıp
gidiyor ve "satır yok" diyen komşusu sıraya bağlı geçiyor; mağaza kurunu okuyan her test artık kendi başlangıcını kurar:

```csharp
    /// <summary>
    /// Takes this shop's has fiyatları out. A test that reads the holdings board starts from none: a row
    /// a neighbour in this class left behind would otherwise decide what "a pair the shop has not set" means.
    /// </summary>
    private async Task ClearFineRatesAsync()
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantFineRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Us)
            .ExecuteDeleteAsync(CancellationToken.None);
    }
```

`src/backend/Tests/Valuables/CounterRateTests.cs` — dosyanın tamamı (1-131: `[Collection(SqlServerCollection.Name)]` sınıfı, dört
`[RequiresDockerFact]`, `AskAsync`, `SetShopRateAsync`) şununla değişir. Handler artık mağaza kuruna ulaşabilecek hiçbir şey
almadığı için veritabanına gerek kalmıyor:

```csharp
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Valuables.GetCounterRate;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The rate the counter previews and asks about is the rate the fiş is sealed at: the market's.
/// </summary>
/// <remarks>
/// No database, and that is the point: the handler is handed the market's reading and nothing that
/// could reach the shop's own has fiyatı. That figure counts what the shop holds —
/// <see cref="ValuerTests"/> pins where it stops.
/// </remarks>
public class CounterRateTests
{
    private const decimal FeedHasAltin = 7_050m;
    private const decimal LastKnownHasAltin = 6_990m;
    private static readonly DateTimeOffset LastKnownAt = new(2026, 9, 22, 17, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheCounterReadsTheMarket()
    {
        var rate = await AskAsync(feed: FeedHasAltin);

        Assert.Equal(FeedHasAltin, rate.GramRate);
        Assert.Equal(PureGoldRateSource.Feed, rate.Source);
        Assert.Null(rate.LastKnown);
    }

    /// <summary>Only when the feed is silent is the counter asked, with the last reading as its hint.</summary>
    [Fact]
    public async Task WhenTheFeedIsSilent_TheCounterTypes_WithTheLastReadingBesideIt()
    {
        var rate = await AskAsync(feed: null);

        Assert.Null(rate.GramRate);
        Assert.Null(rate.Source);
        Assert.Equal(LastKnownHasAltin, rate.LastKnown);
        Assert.Equal(LastKnownAt, rate.LastKnownAsOf);
    }

    private static async Task<CounterRateDto> AskAsync(decimal? feed)
    {
        var exchangeRates = new StubExchangeRateService(feed, lastKnown: LastKnownHasAltin, asOf: LastKnownAt);

        var result = await new GetCounterRateQueryHandler(new FineGramRates(exchangeRates), exchangeRates).Handle(
            new GetCounterRateQuery(FineMetal.Gold, DisplayCurrency.TRY),
            CancellationToken.None
        );

        return result.Value;
    }
}
```

`src/backend/Tests/Valuables/TenantRateSheetTests.cs:283` — eski:

```csharp
        return (await valuer.BoardAsync(CancellationToken.None)).FineGramsPerUnitOf(ValuableRef.ScrapGold(Purity))
```

Yeni:

```csharp
        return (await valuer.DocumentBoardAsync(CancellationToken.None)).FineGramsPerUnitOf(ValuableRef.ScrapGold(Purity))
```

- [ ] **Step 2: Testin kırıldığını gör**

Önce yalnız `CompleteSaleRateTests.cs` eklenmişken (diğer üç test dosyasına daha dokunmadan):

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~CompleteSaleRateTests"`
Expected: 1 failed, 0 skipped — `Assert.True() Failure`, mesajında `Sale.Price.BelowCostNeedsConfirmation`. (Fiş mağazanın
7.200'ünden maliyetlendi: 1,714 × 7.200 = 12.340,80 > 11.998.) "Skipped: 1" görürsen Docker kapalıdır; aç ve tekrar çalıştır.

Sonra `ValuerTests`, `CounterRateTests`, `TenantRateSheetTests` değişikliklerini uygula ve aynı komutu çalıştır:

Expected: derleme hatası — `CS1061: 'Valuer' does not contain a definition for 'DocumentBoardAsync'` (ve `HoldingsBoardAsync`),
`CS1503` (`GetCounterRateQueryHandler`'ın ilk argümanı `Valuer` bekliyor).

- [ ] **Step 3: Uygula**

`src/backend/Application/Valuables/Common/Valuer.cs` — dosyanın tamamı şununla değişir (kalkanlar: `BoardAsync` 54-55,
`RateAsync` 69-86, tek `_board` alanı 44):

```csharp
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>
/// Builds the two <see cref="ValuationBoard"/>s one request's worth of has arithmetic is measured
/// against — the one a fiş is sealed on and the one stock is counted on — and does nothing else.
/// </summary>
/// <remarks>
/// <para><b>Read once, answered from many times.</b> A fiş values every line, every tender and its
/// residual; the Kasa screen values every holding in every drawer. Each of those asked for itself
/// would be a query per line and, worse, a rate per line: two legs of one document priced off two
/// readings report a profit the counter never made. So the shop's çarpanları and the day's rates are
/// loaded once, frozen into a board, and handed to <see cref="FineValuation"/>, which is pure.</para>
///
/// <para><b>Two boards, and the one difference between them is whose has rate.</b> A fiş is a trade:
/// the label its price came from, the floor that price is held to, the has its money counts for, what
/// it earned and the grams a debt is carried in all have to work off one rate, and that rate is the
/// market's. So <see cref="DocumentBoardAsync"/> carries the market alone. What the shop holds is not a
/// trade: the cash in a drawer is counted at what the owner says has is worth today — "bugün has 7.000"
/// — and stays there all day, so <see cref="HoldingsBoardAsync"/> lays today's
/// <see cref="TenantFineRate"/> over the market. That figure reaches no fiş. Sealed at it, a document's
/// profit was its margin plus the gap between two rates, and the label the counter read off the feed
/// could sit under the floor the server held it to.</para>
///
/// <para><b>The çarpanları are the same on both, and loaded once.</b> What a çeyrek or a gram of 22K
/// counts for is shop policy that does not depend on whose rate is asked, so a request that builds
/// both boards reads the sheets and the catalog a single time and the two boards share one table.</para>
///
/// <para><b>All three currencies and both registers, not just the document's.</b> A dollar tender
/// inside a lira fiş is converted at the dollar's own has rate, and a drawer holds notes in whatever it
/// was handed. A board has to be able to answer for any of them, and asking per currency on demand
/// would mean the board was not a snapshot after all.</para>
///
/// <para><b>Every market rate comes through <see cref="FineGramRates"/>, silver included.</b> That is
/// what lets a figure the counter typed reach the legs it was typed for — the same instance the fiş
/// handler declares into.</para>
///
/// <para><b>Building either board resolves every pair's market rate</b>, which closes
/// <see cref="FineGramRates.Declare"/> for all of them. Handlers therefore declare what the counter
/// typed before they ask for a board — and the guard is what says so out loud rather than letting a
/// late declaration go nowhere.</para>
///
/// <para>Scoped, alongside the <see cref="TenantRateSheet"/> and <see cref="FineGramRates"/> it reads
/// through.</para>
/// </remarks>
internal sealed class Valuer(TenantRateSheet rateSheet, IGoldCoinCatalog coinCatalog, FineGramRates fineRates)
{
    private IReadOnlyDictionary<ValuableRef, decimal>? _conversions;
    private ValuationBoard? _document;
    private ValuationBoard? _holdings;

    /// <summary>The board a fiş is sealed on: the market's rates and the shop's çarpanları.</summary>
    /// <remarks>
    /// <para>Loaded on first use and then reused for the request.</para>
    ///
    /// <para><b>Loading it resolves the has rate for every metal and currency, which closes
    /// <see cref="FineGramRates.Declare"/> for all of them.</b> A handler that lets the counter type a
    /// rate while the feed is silent must declare it <i>before</i> it asks for a board — declared
    /// after, the figure could not reach anything sealed with it, and <c>Declare</c> throws rather
    /// than accepting one that would go nowhere.</para>
    /// </remarks>
    public async Task<ValuationBoard> DocumentBoardAsync(CancellationToken cancellationToken) =>
        _document ??= await LoadAsync(fineRates.ForAsync, cancellationToken);

    /// <summary>
    /// The board the shop's holdings are counted on: its own has fiyatı for today over the market's
    /// rates, and the same çarpanları.
    /// </summary>
    /// <remarks>
    /// For the Kasa card, Varlıklarım and a transfer's has — never for a fiş. Loaded on first use and
    /// then reused; it closes <see cref="FineGramRates.Declare"/> exactly as the document board does.
    /// </remarks>
    public async Task<ValuationBoard> HoldingsBoardAsync(CancellationToken cancellationToken) =>
        _holdings ??= await LoadAsync(HoldingsRateAsync, cancellationToken);

    /// <summary>
    /// The has rate one pair of the shop's holdings is counted at: its own figure for today, else the
    /// market's.
    /// </summary>
    private async Task<FineRate?> HoldingsRateAsync(
        FineMetal metal,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        // Asked before the shop's row is consulted, and on purpose: resolving every pair is what closes
        // FineGramRates.Declare, the guard that catches a handler declaring a typed rate too late to
        // reach anything. Skipping the call for an overridden pair would make that guard depend on which
        // pairs a shop happens to have configured.
        var market = await fineRates.ForAsync(metal, currency, cancellationToken);

        // Today's own has fiyatı wins outright — yesterday's never reaches here (TenantFineRate.Day). A row
        // that is zero or absent is no answer at all and leaves the pair on the market, which is how
        // clearing one, or a new day, returns the shop to the feed. Read once per request by the sheet.
        var shopRates = await rateSheet.FineRatesAsync(cancellationToken);

        if (shopRates.GetValueOrDefault((metal, currency)) is { GramPrice: > 0m } shop)
            return new FineRate(shop.GramPrice, PureGoldRateSource.Shop, shop.LastModified ?? shop.Created);

        return market;
    }

    /// <summary>One board: every pair's rate as <paramref name="rateOf"/> answers it, over the shared çarpanları.</summary>
    private async Task<ValuationBoard> LoadAsync(
        Func<FineMetal, DisplayCurrency, CancellationToken, Task<FineRate?>> rateOf,
        CancellationToken cancellationToken
    )
    {
        var conversions = await ConversionsAsync(cancellationToken);

        var gold = new Dictionary<DisplayCurrency, FineRate>();
        var silver = new Dictionary<DisplayCurrency, FineRate>();

        foreach (var currency in Enum.GetValues<DisplayCurrency>())
        {
            if (await rateOf(FineMetal.Gold, currency, cancellationToken) is { } has)
                gold[currency] = has;

            if (await rateOf(FineMetal.Silver, currency, cancellationToken) is { } gumus)
                silver[currency] = gumus;
        }

        return new ValuationBoard
        {
            GoldRates = gold,
            SilverRates = silver,
            FineConversions = conversions,
        };
    }

    /// <summary>The shop's hasa dönüşüm çarpanları, resolved once for the request and shared by both boards.</summary>
    /// <remarks>
    /// This tenant's rows and nobody else's — <see cref="TenantRateSheet"/> says why that needs stating.
    /// Every fallback is spent inside <see cref="ValuationRates.FineConversions"/>, so a board carries the
    /// shop's final answer per valuable and the arithmetic reading it decides nothing.
    /// </remarks>
    private async Task<IReadOnlyDictionary<ValuableRef, decimal>> ConversionsAsync(
        CancellationToken cancellationToken
    ) =>
        _conversions ??= ValuationRates.FineConversions(
            await rateSheet.ScrapAsync(cancellationToken),
            await rateSheet.BarsAsync(cancellationToken),
            await coinCatalog.AllAsync(cancellationToken),
            await rateSheet.CoinsAsync(cancellationToken)
        );
}
```

`src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs:239-248` — eski:

```csharp
        // The board this fiş is measured by, resolved once: the day's has altın and has gümüş rates
        // and the shop's own multipliers, frozen so that no two legs of one document are priced off
        // two readings. Whatever the counter typed was declared before the transaction opened — see
        // Handle — because building a board closes FineGramRates.Declare for every currency.
        //
        // A missing rate is not fatal here, unlike in ResolveResidual. A residual has to be sized
        // in something and guessing would invent a debt; a profit figure can simply be absent — the
        // fiş says it was not computed — and refusing the sale would close the counter over a feed
        // outage.
        var settlement = new FineSettlement(kind.ToFineMetal(), await valuer.BoardAsync(cancellationToken));
```

Yeni:

```csharp
        // The board this fiş is measured by, resolved once: the market's has altın and has gümüş rates
        // and the shop's own multipliers, frozen so that no two legs of one document are priced off
        // two readings. The document board, never the holdings one: the shop's own has fiyatı counts
        // what is in its drawers and seals no fiş, so the label, the floor under it, the has of the
        // money and the profit all work off the one rate. Whatever the counter typed was declared
        // before the transaction opened — see Handle — because building a board closes
        // FineGramRates.Declare for every currency.
        //
        // A missing rate is not fatal here, unlike in ResolveResidual. A residual has to be sized
        // in something and guessing would invent a debt; a profit figure can simply be absent — the
        // fiş says it was not computed — and refusing the sale would close the counter over a feed
        // outage.
        var settlement = new FineSettlement(kind.ToFineMetal(), await valuer.DocumentBoardAsync(cancellationToken));
```

`src/backend/Application/Valuables/GetCounterRate/GetCounterRateQuery.cs` — dosyanın tamamı şununla değişir (kalkan:
`GetCounterRateQueryHandler(Valuer valuer, …)` ve `valuer.RateAsync` çağrısı, 48-53):

```csharp
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.GetCounterRate;

/// <summary>The has gram rate a fiş rung up now would be sealed at, and where it comes from.</summary>
/// <param name="GramRate">
/// The market's rate — the feed's has alış. <c>null</c> when the feed is silent, which is exactly the
/// state where the counter types one.
/// </param>
/// <param name="Source">
/// Whose figure <paramref name="GramRate"/> is — the feed's, whenever there is one — or <c>null</c>
/// alongside a null rate.
/// </param>
/// <param name="AsOf">When the feed read it.</param>
/// <param name="LastKnown">
/// The feed's newest reading at any age, only when it is silent. A suggestion for the figure the
/// counter types; no price is ever computed from it.
/// </param>
/// <param name="LastKnownAsOf">When that reading was taken. The screen prints its age beside it.</param>
public sealed record CounterRateDto(
    decimal? GramRate,
    PureGoldRateSource? Source,
    DateTimeOffset? AsOf,
    decimal? LastKnown,
    DateTimeOffset? LastKnownAsOf
);

/// <summary>
/// The rate the counter previews and asks about: the one the fiş will actually be sealed at.
/// </summary>
/// <remarks>
/// <para><b>Read through <see cref="FineGramRates.ForAsync"/>, the reading the completing handler's
/// document board is built from</b> — one pair of it, so nothing else is loaded.</para>
///
/// <para><b>The market's, never the shop's own has fiyatı.</b> That figure counts what the shop holds
/// — the Kasa card, Varlıklarım — and seals no fiş (<see cref="Valuer"/>). The read-out and the seal
/// have to be one number: "kalan ≈ 4,580 has" worked out at one rate and written at another is a
/// figure the seller said out loud and the fiş then contradicts.</para>
///
/// <para>A typed figure is not part of the answer: it belongs to the fiş being rung up, and the screen
/// holds it until the command declares it.</para>
///
/// <para>Not cacheable: a live rate.</para>
/// </remarks>
public sealed record GetCounterRateQuery(FineMetal Metal, DisplayCurrency Currency)
    : IQuery<CounterRateDto>,
        ITenantScoped;

internal sealed class GetCounterRateQueryHandler(FineGramRates rates, IExchangeRateService exchangeRates)
    : IQueryHandler<GetCounterRateQuery, CounterRateDto>
{
    public async Task<Result<CounterRateDto>> Handle(GetCounterRateQuery request, CancellationToken cancellationToken)
    {
        if (await rates.ForAsync(request.Metal, request.Currency, cancellationToken) is { } rate)
            return Result.Success(new CounterRateDto(rate.Price, rate.Source, rate.AsOf, null, null));

        // Only in the feed's silence: the last-known read is the one the counter types against.
        var lastKnown = await exchangeRates.GetLastKnownMetalGramRateAsync(
            request.Metal.ToSettlementUnit(),
            request.Currency,
            cancellationToken
        );

        return Result.Success(new CounterRateDto(null, null, null, lastKnown?.Price, lastKnown?.AsOf));
    }
}
```

`FineGramRates` zaten scoped kayıtlı (`Application/DependencyInjection.cs:42`); DI değişmez.

`src/backend/Application/Assets/GetAssets/GetAssetsQuery.cs:116-121` — eski:

```csharp
        // Sequential, never Task.WhenAll: IApplicationDbContext is scoped and not thread-safe.
        //
        // The same board the Kasa card, a transfer and a fiş are measured against — this shop's has çarpanı
        // per coin and has milyemi per hallmark. Read once for the whole answer rather than per drawer row:
        // two rows priced off two readings would not add up to the total printed over them.
        var board = await valuer.BoardAsync(cancellationToken);
```

Yeni:

```csharp
        // Sequential, never Task.WhenAll: IApplicationDbContext is scoped and not thread-safe.
        //
        // The holdings board — the one the Kasa card and a transfer are measured against: this shop's has
        // çarpanı per coin and has milyemi per hallmark, which a fiş counts at too, and for money the shop's
        // own has fiyatı over the market's. Read once for the whole answer rather than per drawer row: two
        // rows priced off two readings would not add up to the total printed over them.
        var board = await valuer.HoldingsBoardAsync(cancellationToken);
```

`src/backend/Application/Vaults/Common/VaultSummaryMapper.cs:21-23` — eski:

```csharp
/// <para><b>Silver never becomes gold.</b> A silver bar is has gümüş and totalled on its own; the two
/// metals share no rate on this screen. Cash is has altın at today's rate — the one row whose value
/// moves between two refreshes, and it is marked as such.</para>
```

Yeni:

```csharp
/// <para><b>Silver never becomes gold.</b> A silver bar is has gümüş and totalled on its own; the two
/// metals share no rate on this screen. Cash is has altın at the holdings board's rate — the shop's own
/// has fiyatı for today when it has set one, else the market's — the one row whose value moves between
/// two refreshes, and it is marked as such.</para>
```

`VaultSummaryMapper.cs:47` — eski:

```csharp
        var board = await valuer.BoardAsync(cancellationToken);
```

Yeni:

```csharp
        var board = await valuer.HoldingsBoardAsync(cancellationToken);
```

`src/backend/Application/VaultTransfers/Common/VaultTransferMapper.cs:46-49` — eski:

```csharp
/// One copy for both, so the two cannot disagree about a transfer's has total — a jeweler taps from the
/// list straight into the detail and reads the same figure twice. The has comes off the
/// <see cref="Valuer"/>'s board, the one the Kasa card is valued from, so the drawer and the transfer
/// that emptied it cannot disagree either.
```

Yeni:

```csharp
/// One copy for both, so the two cannot disagree about a transfer's has total — a jeweler taps from the
/// list straight into the detail and reads the same figure twice. The has comes off the
/// <see cref="Valuer"/>'s holdings board, the one the Kasa card is valued from, so the drawer and the
/// transfer that emptied it cannot disagree either.
```

`VaultTransferMapper.cs:63` — eski:

```csharp
        var board = await valuer.BoardAsync(cancellationToken);
```

Yeni:

```csharp
        var board = await valuer.HoldingsBoardAsync(cancellationToken);
```

Şimdi yalan söyleyen yorumlar.

`src/backend/Application/Valuables/Common/FineGramRates.cs:14-17` — eski:

```csharp
/// <para><b>Both metals, through one door.</b> <c>IExchangeRateService.GetMetalGramRateAsync</c> answers
/// for has altın and has gümüş alike, so there is nothing for a second path to do. Silver used to be
/// read straight off the feed beside this class, which meant the shop's own figure could never reach a
/// silver fiş and a silver document during an outage could never report what it earned.</para>
```

Yeni:

```csharp
/// <para><b>Both metals, through one door.</b> <c>IExchangeRateService.GetMetalGramRateAsync</c> answers
/// for has altın and has gümüş alike, so there is nothing for a second path to do.</para>
```

`FineGramRates.cs:23-28` — eski:

```csharp
/// <para><b>The shop's own has fiyatı is not here, and that is deliberate.</b> It is not a reading of the
/// market but shop policy, set by the owner exactly as a has çarpanı is, so it is read by
/// <see cref="TenantRateSheet"/> with the shop's other figures and laid over this by
/// <see cref="Valuer"/> — the one place the shop's board is composed over the market's. Folding it in
/// here would put a database read inside the class that answers what the feed said, and would give the
/// shop's configuration two homes.</para>
```

Yeni:

```csharp
/// <para><b>The shop's own has fiyatı is not here, and no fiş is valued at it.</b> It is not a reading
/// of the market but shop policy — what the owner says their stock is worth today — so it is read by
/// <see cref="TenantRateSheet"/> with the shop's other figures and laid over this by
/// <see cref="Valuer.HoldingsBoardAsync"/>, for the Kasa card and Varlıklarım alone. A fiş reads this
/// class and nothing over it (<see cref="Valuer.DocumentBoardAsync"/>).</para>
```

`FineGramRates.cs:53-55` — eski:

```csharp
    /// <para><b>Gold only, and there is no silver counterpart on purpose.</b> The counter has no field
    /// for a has gümüş rate, and a shop that needs silver to keep computing through an outage sets its
    /// own has fiyatı once instead of retyping a figure on every fiş.</para>
```

Yeni:

```csharp
    /// <para><b>Gold only, and there is no silver counterpart on purpose.</b> The counter has no field
    /// for a has gümüş rate, so in the feed's silence a silver fiş reports no profit and a debt carried
    /// in has gümüş is refused — the shop's own has fiyatı counts its stock and rescues neither.</para>
```

`src/backend/Application/Products/Common/ProductPriceGuard.cs:42-45` — eski:

```csharp
    /// <para>A gram-based gold piece is costed at the caller's own sealed has rate — the rate it is
    /// priced off <i>is</i> the has rate (<c>GetMetalGramRateAsync</c> routes through the same call
    /// product pricing uses), so asking the board again would only price one line off a second instant.
    /// Everything else — silver, a fixed-cost piece — needs the board.</para>
```

Yeni:

```csharp
    /// <para>A gram-based gold piece is costed at the caller's own sealed has rate. A fiş is sealed at
    /// the market's has alış and never at the shop's own has fiyatı, so that rate is the reading the
    /// label itself was priced from (<c>GetMetalGramRateAsync</c> routes through the same call product
    /// pricing uses): the label and the floor under it cannot disagree, and asking the board again would
    /// only price one line off a second instant. Everything else — silver, a fixed-cost piece — needs
    /// the board.</para>
```

`src/backend/Domain/Valuables/TenantFineRate.cs:8-23` — eski:

```csharp
/// <remarks>
/// <para><b>The trade's own practice.</b> A kuyumcu says "bugün has 7.000" in the morning, and the day's
/// has turnover is measured against that figure. It never prices anything — the counter always buys
/// and sells at the live feed — but a fiş's has equivalent, its profit and the drawer's has value are
/// counted at it, so the evening's "how much has did we turn" does not move with the market.</para>
///
/// <para><b>In force on <see cref="Day"/> only.</b> A figure left over from yesterday would count today's
/// has at yesterday's price — an 11.050 ₺ sale booked as 1,842 g where today's rate says 1,625 — with
/// nothing on the counter saying so. So a row counts only on the shop day it was set for (see
/// <c>TimeProviderExtensions.GetShopToday</c>); the next morning it simply stops counting and the has
/// is measured at the feed until the owner sets the new day's figure. No sweep deletes it: an
/// out-of-date row is read as no row, which is the whole of the rule.</para>
///
/// <para><b>Per metal and per currency, because a rate is a fact about exactly one pair.</b> A dollar
/// tender inside a lira fiş converts at the dollar's own has rate, and has gümüş is a different number
/// again. One row per pair, and the pairs the shop leaves unset keep reading the feed.</para>
```

Yeni:

```csharp
/// <remarks>
/// <para><b>The trade's own practice.</b> A kuyumcu says "bugün has 7.000" in the morning and counts
/// what the shop holds against that figure all day. <b>It prices nothing and it seals no fiş</b>: the
/// counter buys, sells and closes every document at the market's rate, so a fiş's label, its floor, the
/// has of its money and its profit all work off one number. What this figure counts is stock — the has
/// value of the cash in a drawer on the Kasa card, on Varlıklarım and in a transfer — so that the
/// 100.000 ₺ in the till is one amount of has all day and is not re-read with every tick of the
/// market.</para>
///
/// <para><b>In force on <see cref="Day"/> only.</b> A figure left over from yesterday would count today's
/// drawer at yesterday's price — ₺11.050 in the till read as 1,842 g where today's rate says 1,625 —
/// with nothing on the screen saying so. So a row counts only on the shop day it was set for (see
/// <c>TimeProviderExtensions.GetShopToday</c>); the next morning it simply stops counting and the has
/// is measured at the feed until the owner sets the new day's figure. No sweep deletes it: an
/// out-of-date row is read as no row, which is the whole of the rule.</para>
///
/// <para><b>Per metal and per currency, because a rate is a fact about exactly one pair.</b> Dollars in
/// a drawer are counted at the dollar's own has rate, and has gümüş is a different number again. One
/// row per pair, and the pairs the shop leaves unset keep reading the feed.</para>
```

`src/backend/Domain/Valuables/ValuationBoard.cs:7-10` — eski:

```csharp
/// <param name="Source">
/// The shop's own board, the feed, or the counter — in that order of authority. See
/// <see cref="PureGoldRateSource"/>.
/// </param>
```

Yeni:

```csharp
/// <param name="Source">
/// The feed, or in its silence the counter — and, on a board the shop's holdings are counted on, the
/// shop's own has fiyatı over both. See <see cref="PureGoldRateSource"/>.
/// </param>
```

`src/backend/Domain/ExchangeRates/PureGoldRateSource.cs` — dosyanın tamamı şununla değişir:

```csharp
namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Where a has gram rate came from — the one a fiş was sealed at, or the one a drawer is counted at.
/// </summary>
/// <remarks>
/// <para><b>It cannot be worked out afterwards.</b> The feed comes back, rows pile up, and "was
/// there a fresh quote at that moment" stops having an answer. Unwritten, it is lost.</para>
///
/// <para><b>A fiş is sealed <see cref="Feed"/> or <see cref="Entered"/>, and nothing else.</b>
/// <see cref="Shop"/> is read on the Kasa card and Varlıklarım; it is never written to a document.</para>
///
/// <para>An enum rather than a <c>bool</c>: the day a third source appears, a two-valued field starts
/// lying about every row already stored under it.</para>
/// </remarks>
public enum PureGoldRateSource
{
    /// <summary>The feed answered, inside its freshness window.</summary>
    Feed = 1,

    /// <summary>
    /// The feed was silent and somebody at the counter typed it. Who they were is on the row's own
    /// actor fields.
    /// </summary>
    Entered = 2,

    /// <summary>
    /// The shop's own has fiyatı, set by its owner for the day — in force on that shop day only.
    /// </summary>
    /// <remarks>
    /// <para><b>Counts what the shop holds, and seals no fiş.</b> Where the shop has set one, the cash
    /// in its drawers is read at this figure rather than the feed's: the owner is saying what their
    /// stock is worth today, exactly as they declare a has çarpanı, and that does not move with every
    /// tick of the market. A fiş is another matter — a trade whose price, floor and profit have to work
    /// off the one rate the price was quoted at — so no document carries this value.</para>
    ///
    /// <para><b>It carries its date everywhere it is printed.</b> A figure that wins over the feed can
    /// go stale in a way a quote cannot, so every screen showing a rate from this source shows when it
    /// was set. Clearing the row is one action and returns the shop to the feed.</para>
    /// </remarks>
    Shop = 3,
}
```

`src/backend/Api/Endpoints/Valuations.cs:52-57` — eski:

```csharp
    /// <summary>Get the has gram rate a fiş rung up now would be sealed at</summary>
    /// <remarks>
    /// The shop's own has fiyatı for today when it has one, otherwise the feed's — the rate the completing handler
    /// seals from. A null rate means neither can answer and the counter types one; the feed's last-known reading
    /// comes with it as a suggestion.
    /// </remarks>
```

Yeni (yayımlanan metin: `&`, `<`, `>` yok):

```csharp
    /// <summary>Get the has gram rate a fiş rung up now would be sealed at</summary>
    /// <remarks>
    /// The market's has rate, which is what the completing handler seals from. The shop's own has fiyatı counts its
    /// stock and never a fiş, so it is not this rate. A null rate means the feed is silent and the counter types one;
    /// the feed's last-known reading comes with it as a suggestion.
    /// </remarks>
```

- [ ] **Step 4: Testin geçtiğini gör**

Run: `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt`
Expected: `Build succeeded`, 0 error.

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~CompleteSaleRateTests|FullyQualifiedName~ValuerTests|FullyQualifiedName~CounterRateTests"`
Expected: 14 passed (1 + 11 + 2), 0 failed, 0 skipped.

Stok tarafının ve diğer fişlerin bozulmadığını gör:

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~KuyumSmart.Tests.Valuables|FullyQualifiedName~KuyumSmart.Tests.Sales|FullyQualifiedName~KuyumSmart.Tests.Assets|FullyQualifiedName~KuyumSmart.Tests.Vaults"`
Expected: 0 failed, 0 skipped. (`VaultSummaryValuationTests` Kasa kartında `Shop` kaynağını, `AssetsQueryTests` mağaza
çarpanlarını aynen doğrular.)

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/Valuables/Common/Valuer.cs src/backend/Application/Valuables/Common/FineGramRates.cs src/backend/Application/Valuables/GetCounterRate/GetCounterRateQuery.cs src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs src/backend/Application/Assets/GetAssets/GetAssetsQuery.cs src/backend/Application/Vaults/Common/VaultSummaryMapper.cs src/backend/Application/VaultTransfers/Common/VaultTransferMapper.cs src/backend/Application/Products/Common/ProductPriceGuard.cs src/backend/Domain/Valuables/TenantFineRate.cs src/backend/Domain/Valuables/ValuationBoard.cs src/backend/Domain/ExchangeRates/PureGoldRateSource.cs src/backend/Api/Endpoints/Valuations.cs src/backend/Tests/Sales/CompleteSaleRateTests.cs src/backend/Tests/Valuables/ValuerTests.cs src/backend/Tests/Valuables/CounterRateTests.cs src/backend/Tests/Valuables/TenantRateSheetTests.cs
git commit -m "fix(sales): a fiş is sealed at the market rate, never the shop's own has fiyatı" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev B2: `RateLocks` — kilit tablosu ve süresi

**Files:**
- Create: `src/backend/Infrastructure/Services/ExchangeRates/RateLocks.cs`
- Modify: `src/backend/Application/Common/Models/RateResults.cs` (sona ekle, 42. satırdan sonra)
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateOptions.cs:81` (hemen altına)
- Modify: `src/backend/Api/appsettings.json:33-37`
- Modify: `src/backend/Infrastructure/DependencyInjection.cs:59-62` (hemen altına)
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md:87, 271-273`
- Test (yeni): `src/backend/Tests/ExchangeRates/RateLocksTests.cs`
- Test: `src/backend/Tests/ExchangeRates/ExchangeRateOptionsTests.cs`

**Interfaces:**
- Consumes: `RateSnapshot(long Stamp, Dictionary<string, StoredRate> Rates)` (`Infrastructure/Services/ExchangeRates/RateStore.cs:27`, değişmez), `TimeProvider`.
- Produces:
  - `public sealed record RateLock(Guid Id, DateTimeOffset ExpiresAt)` — `KuyumSmart.Application.Common.Models`.
  - `public sealed class RateLocks(TimeProvider timeProvider)` — `RateLock Open(RateSnapshot snapshot, TimeSpan lifetime)`, `RateSnapshot? Find(Guid id)`, `internal int Count`. Singleton.
  - `int ExchangeRateOptions.RateLockMinutes` (varsayılan 10, `[Range(1, 60)]`).

Not: `RateLock` kaydı görev listesinde B3'teydi; `RateLocks.Open` onu döndürdüğü için buraya alındı. Süre `RateLocks`'a
parametre olarak gelir: tablo singleton, `ExchangeRateOptions` ise `IOptionsSnapshot` ile (scoped) okunuyor; süreyi okuyan,
kilidi açan scoped servis olur (B3).

- [ ] **Step 1: Failing testleri yaz**

Yeni dosya `src/backend/Tests/ExchangeRates/RateLocksTests.cs`. Saat, modelin kendi testindeki gibi `ManualTimeProvider`
(`PriceScreenPairingsTests.cs:13`):

```csharp
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>The rate copies baskets are priced on: held by id, for a while, and then forgotten.</summary>
public class RateLocksTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 3, 10, 8, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly ManualTimeProvider _clock = new(Start);
    private readonly RateLocks _locks;

    public RateLocksTests() => _locks = new RateLocks(_clock);

    /// <summary>A copy of the rate table. What is in it does not matter here — only which copy it is.</summary>
    private static RateSnapshot Copy(long stamp = 1) => new(stamp, []);

    [Fact]
    public void Open_GivesAnId_AndHoldsTheCopyForTheLifetimeAsked()
    {
        var copy = Copy();

        var opened = _locks.Open(copy, Lifetime);

        Assert.NotEqual(Guid.Empty, opened.Id);
        Assert.Equal(Start + Lifetime, opened.ExpiresAt);
        Assert.Same(copy, _locks.Find(opened.Id));
    }

    /// <summary>Two baskets priced in the same few seconds read one copy, and each has a lock of its own.</summary>
    [Fact]
    public void TwoBaskets_OnTheSameCopy_HoldTwoLocks()
    {
        var copy = Copy();

        var first = _locks.Open(copy, Lifetime);
        var second = _locks.Open(copy, Lifetime);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Same(_locks.Find(first.Id), _locks.Find(second.Id));
    }

    [Fact]
    public void ALock_AnswersUntilItsLastSecond_AndNotAfter()
    {
        var opened = _locks.Open(Copy(), Lifetime);

        _clock.Advance(Lifetime - TimeSpan.FromSeconds(1));
        Assert.NotNull(_locks.Find(opened.Id));

        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(_locks.Find(opened.Id));
    }

    [Fact]
    public void AnIdNobodyOpened_FindsNothing() => Assert.Null(_locks.Find(Guid.NewGuid()));

    /// <summary>The table forgets on the next open, not on a read and not on the clock alone.</summary>
    [Fact]
    public void Opening_ForgetsEveryLockWhoseTimeIsUp()
    {
        _locks.Open(Copy(1), Lifetime);
        _locks.Open(Copy(2), Lifetime);

        _clock.Advance(Lifetime);
        Assert.Equal(2, _locks.Count);

        _locks.Open(Copy(3), Lifetime);

        Assert.Equal(1, _locks.Count);
    }

    [Fact]
    public void Opening_KeepsTheLocksStillRunning()
    {
        var early = _locks.Open(Copy(1), Lifetime);
        _clock.Advance(TimeSpan.FromMinutes(6));
        var late = _locks.Open(Copy(2), Lifetime);
        _clock.Advance(TimeSpan.FromMinutes(5));

        _locks.Open(Copy(3), Lifetime);

        Assert.Null(_locks.Find(early.Id));
        Assert.NotNull(_locks.Find(late.Id));
        Assert.Equal(2, _locks.Count);
    }
}
```

`src/backend/Tests/ExchangeRates/ExchangeRateOptionsTests.cs` — eski (1-15, dosyanın tamamı):

```csharp
using KuyumSmart.Infrastructure.Services.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

public class ExchangeRateOptionsTests
{
    /// <summary>
    /// Harem writes every fifteen minutes at the weekend — gaps of 15.0 to 15.2 minutes, measured on
    /// 2026-08-29/30. A window of exactly fifteen lapses for seconds before every write, and in those
    /// seconds the counter asks for a typed rate and a price screen says "ask for a price".
    /// </summary>
    [Fact]
    public void TheFreshnessWindow_OutlastsTheFeedsSlowestNormalCadence() =>
        Assert.True(new ExchangeRateOptions().MaxRateAgeMinutes >= 20);
}
```

Yeni:

```csharp
using System.ComponentModel.DataAnnotations;
using KuyumSmart.Infrastructure.Services.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

public class ExchangeRateOptionsTests
{
    /// <summary>
    /// Harem writes every fifteen minutes at the weekend — gaps of 15.0 to 15.2 minutes, measured on
    /// 2026-08-29/30. A window of exactly fifteen lapses for seconds before every write, and in those
    /// seconds the counter asks for a typed rate and a price screen says "ask for a price".
    /// </summary>
    [Fact]
    public void TheFreshnessWindow_OutlastsTheFeedsSlowestNormalCadence() =>
        Assert.True(new ExchangeRateOptions().MaxRateAgeMinutes >= 20);

    /// <summary>A basket's rates hold for ten minutes unless the deployment says otherwise.</summary>
    [Fact]
    public void ARateLock_LivesTenMinutes_UnlessConfigured() =>
        Assert.Equal(10, new ExchangeRateOptions().RateLockMinutes);

    /// <summary>A lock of no length is no lock, and one of hours is a stale rate somebody could keep selling at.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public void ARateLockOutsideOneToSixtyMinutes_FailsAtStartup(int minutes)
    {
        var options = new ExchangeRateOptions { RateLockMinutes = minutes };

        Assert.False(
            Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true)
        );
    }
}
```

- [ ] **Step 2: Testin kırıldığını gör**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~RateLocksTests|FullyQualifiedName~ExchangeRateOptionsTests"`
Expected: derleme hatası — `CS0246: The type or namespace name 'RateLocks' could not be found` ve
`CS0117: 'ExchangeRateOptions' does not contain a definition for 'RateLockMinutes'`.

- [ ] **Step 3: Uygula**

`src/backend/Application/Common/Models/RateResults.cs` — dosyanın sonuna (`LastKnownMetalRate` kaydından sonra) ekle:

```csharp

/// <summary>One rate copy held for a basket: the id the counter carries, and when the copy stops answering.</summary>
/// <param name="Id">
/// Random, and the whole credential. The lock carries no shop's data — the rates are the same for
/// everyone — so whoever holds the id may price from the copy it names, and nobody can do more with it.
/// </param>
/// <param name="ExpiresAt">The first moment the lock no longer answers, on the server's clock.</param>
public sealed record RateLock(Guid Id, DateTimeOffset ExpiresAt);
```

Yeni dosya `src/backend/Infrastructure/Services/ExchangeRates/RateLocks.cs`:

```csharp
using System.Collections.Concurrent;
using KuyumSmart.Application.Common.Models;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>The rate copies baskets are being priced on, held in this process's memory.</summary>
/// <remarks>
/// <para><b>Singleton.</b> A basket's lock is opened on one request and read on the ones after it — every
/// price asked while the basket fills, then the fiş. All of them must see one table. One process is the
/// deployment today (IIS in-process, no web garden); a second server would need a shared store here, the
/// same as the pairing codes (<c>PriceScreenPairings</c>). A restart forgets every lock, and the counter
/// reads that as an expired one: it opens another and prices the basket again.</para>
///
/// <para><b>An id and a reference, nothing else.</b> A <see cref="RateSnapshot"/> is immutable and the
/// cache already hands every request the one copy, so a lock copies nothing: baskets priced within the
/// same few seconds hold the same object. No tenant is on it either — the rates are the same for every
/// shop — which is why the id is the whole credential and is drawn at random.</para>
///
/// <para><b>Swept on every open, and bounded by who can open.</b> Opening is behind a tenant role and
/// the global per-user budget, and an entry is an id and a date beside a copy the cache held anyway, so
/// the table needs no cap of its own — unlike the pairing codes, which a stranger can ask for.</para>
/// </remarks>
public sealed class RateLocks(TimeProvider timeProvider)
{
    private readonly ConcurrentDictionary<Guid, (RateSnapshot Snapshot, DateTimeOffset ExpiresAt)> _locks = new();

    /// <summary>How many locks the table holds, expired ones it has not swept yet included.</summary>
    /// <remarks>For the tests that pin the sweep; nothing else has a use for it.</remarks>
    internal int Count => _locks.Count;

    /// <summary>Holds <paramref name="snapshot"/> under a new id for <paramref name="lifetime"/>.</summary>
    /// <param name="lifetime">
    /// Handed in rather than read here: the options it comes from are reloaded per request, and this
    /// table outlives every request. A lock keeps the lifetime it was opened with.
    /// </param>
    public RateLock Open(RateSnapshot snapshot, TimeSpan lifetime)
    {
        var now = timeProvider.GetUtcNow();
        Sweep(now);

        var opened = new RateLock(Guid.NewGuid(), now + lifetime);
        _locks[opened.Id] = (snapshot, opened.ExpiresAt);

        return opened;
    }

    /// <summary>The copy <paramref name="id"/> holds, or <c>null</c> when it names no lock or one whose time is up.</summary>
    /// <remarks>
    /// One answer for both, on purpose: the counter does the same thing either way — opens a new lock —
    /// and telling "expired" from "never existed" would only tell a guesser which ids were once real.
    /// </remarks>
    public RateSnapshot? Find(Guid id) =>
        _locks.TryGetValue(id, out var held) && held.ExpiresAt > timeProvider.GetUtcNow() ? held.Snapshot : null;

    /// <summary>Forgets every lock whose time is up, so a copy nobody can read any more can be collected.</summary>
    private void Sweep(DateTimeOffset now)
    {
        foreach (var (id, held) in _locks)
        {
            if (held.ExpiresAt <= now)
                _locks.TryRemove(id, out _);
        }
    }
}
```

`src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateOptions.cs` — `SnapshotCacheTtlSeconds`'ın (72-81) hemen
altına, 81. satırdaki

```csharp
    public int SnapshotCacheTtlSeconds { get; set; } = 5;
```

satırından sonra ekle:

```csharp

    /// <summary>
    /// <b>How long a rate lock holds its copy of the rates</b>, in minutes — how long a basket may be
    /// priced, and its fiş sealed, on the rates it was first priced at.
    /// Default: 10 minutes.
    /// </summary>
    /// <remarks>
    /// <para>Read when a lock is opened. A lock already running keeps the lifetime it was given, so an
    /// edit here reaches the next basket and never one a seller is in the middle of.</para>
    ///
    /// <para><b>It adds to <see cref="MaxRateAgeMinutes"/>, it does not sit inside it.</b> A lock opened
    /// on a reading already nineteen minutes old holds that reading for this long again, so the oldest
    /// rate a fiş can be sealed at is the two added together — thirty minutes at the defaults. Raising
    /// either lengthens that.</para>
    ///
    /// <para>Capped at an hour: past that it is no longer "the rate the customer was quoted" but a rate
    /// somebody kept.</para>
    /// </remarks>
    [Range(1, 60, ErrorMessage = "RateLockMinutes must be between 1 and 60.")]
    public int RateLockMinutes { get; set; } = 10;
```

`src/backend/Api/appsettings.json:33-37` — eski:

```json
  "ExchangeRate": {
    "MaxDeviationPercentage": 5,
    "MaxRateAgeMinutes": 20,
    "AllowSecondaryProvider": true
  },
```

Yeni:

```json
  "ExchangeRate": {
    "MaxDeviationPercentage": 5,
    "MaxRateAgeMinutes": 20,
    "RateLockMinutes": 10,
    "AllowSecondaryProvider": true
  },
```

`src/backend/Infrastructure/DependencyInjection.cs:59-62` — eski:

```csharp
        // The rate feed's version: one per process, moved by the watcher, read by the rate snapshot's key
        // and awaited by every open price-screen stream.
        services.AddSingleton<RateFeed>();
        services.AddSingleton<IRateFeed>(provider => provider.GetRequiredService<RateFeed>());
```

Yeni:

```csharp
        // The rate feed's version: one per process, moved by the watcher, read by the rate snapshot's key
        // and awaited by every open price-screen stream.
        services.AddSingleton<RateFeed>();
        services.AddSingleton<IRateFeed>(provider => provider.GetRequiredService<RateFeed>());

        // One table of rate locks for the whole process: a basket's lock is opened on one request and
        // read by the ones that price the basket and by its fiş.
        services.AddSingleton<RateLocks>();
```

`ExchangeRateOptions` zaten `AddValidatedOptions<ExchangeRateOptions>` ile bağlı (`Infrastructure/Configuration/OptionsServiceExtensions.cs:21`:
`ValidateDataAnnotations().ValidateOnStart()`), yani `[Range]` başlangıçta doğrulanır; ek kayıt gerekmez.

`src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md:87` — şu satırın

```markdown
| `SnapshotCacheTtlSeconds` | `int` | 5 | 1–300 | `HybridCache` TTL — fallback when `RateFeedWatcher` is not running. The snapshot's key already carries the watcher's `RateFeed.Version`, so a new row reaches the next request within about a second regardless of this TTL. |
```

altına ekle:

```markdown
| `RateLockMinutes` | `int` | 10 | 1–60 | **How long a rate lock holds the copy a basket was priced on.** Read when the lock is opened. Adds to `MaxRateAgeMinutes`: the oldest rate a fiş can be sealed at is the two together. |
```

`EXCHANGE-RATE-SERVICE.md:271-273` — eski:

```markdown
Infrastructure/Services/ExchangeRates/
                               RateStore, ExchangeRateService, ExchangeRateOptions,
                               DevExchangeRateFeedService, HaremFeedMapper
```

Yeni:

```markdown
Infrastructure/Services/ExchangeRates/
                               RateStore, ExchangeRateService, ExchangeRateOptions, RateLocks,
                               DevExchangeRateFeedService, HaremFeedMapper
```

- [ ] **Step 4: Testin geçtiğini gör**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~RateLocksTests|FullyQualifiedName~ExchangeRateOptionsTests"`
Expected: 10 passed (6 + 4), 0 failed, 0 skipped. (Bu iki sınıf Docker istemez.)

Run: `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt`
Expected: `Build succeeded`, 0 error.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Infrastructure/Services/ExchangeRates/RateLocks.cs src/backend/Application/Common/Models/RateResults.cs src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateOptions.cs src/backend/Api/appsettings.json src/backend/Infrastructure/DependencyInjection.cs src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md src/backend/Tests/ExchangeRates/RateLocksTests.cs src/backend/Tests/ExchangeRates/ExchangeRateOptionsTests.cs
git commit -m "feat(rates): a table of rate locks, each holding one rate copy for ten minutes" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev B3: `IExchangeRateService.OpenLockAsync` / `TryPin`

**Files:**
- Modify: `src/backend/Application/Common/Interfaces/Services/IExchangeRateService.cs:10-14, 107-112`
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateService.cs:32-42, 52-55, 175-184, 209-215, 268-321`
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md:161-162` (altına)
- Create: `src/backend/Tests/TestSupport/LiveExchangeRates.cs`
- Modify: `src/backend/Tests/TestSupport/StubExchangeRateService.cs:47` (altına)
- Test: `src/backend/Tests/ExchangeRates/ExchangeRateServiceTests.cs:12, 14, 54-107, 379-391` + yeni testler

**Interfaces:**
- Consumes: `RateLocks.Open(RateSnapshot, TimeSpan)`, `RateLocks.Find(Guid)`, `ExchangeRateOptions.RateLockMinutes`, `RateLock` (B2).
- Produces:
  - `Task<RateLock> IExchangeRateService.OpenLockAsync(CancellationToken cancellationToken = default);` — bu isteğin okuduğu kopyayı kilitler.
  - `bool IExchangeRateService.TryPin(Guid lockId);` — bu scoped örneği kilitli kopyaya sabitler; kimlik bilinmiyor ya da süresi dolmuşsa `false`; kopya bu örnekte zaten okunmuş (ya da sabitlenmiş) ise `InvalidOperationException`.
  - `ExchangeRateService` kurucusu altıncı parametre alır: `RateLocks locks`.
  - Test yardımcısı `LiveExchangeRates.Service(ApplicationDbContext db, DateTimeOffset now, HybridCache cache, RateFeed feed, RateLocks locks)` ve `LiveExchangeRates.NewCache()` (B5 fiş testinde de kullanılır).

Tasarıma bir ek: **sabitlenmiş bir örnek `OpenLockAsync` çağırırsa `InvalidOperationException` atar.** Aksi halde sabitli bir
istek elindeki eski kopyayı yeni bir kimlikle on dakika daha kilitleyebilir; "kur korunamaz" kararı bir çağrıyla delinir.
Bugün hiçbir yol bunu yapmıyor (`OpenRateLockCommand` kilit taşımaz); bekçi o kararı koda yazar.

- [ ] **Step 1: Failing testleri yaz**

`ExchangeRateServiceTests` içindeki iki özel yardımcı sınıf (`OneStoreScopeFactory`, `FixedOptionsSnapshot<T>`) ikinci bir
tüketici kazanıyor (B5'teki fiş testi), o yüzden `TestSupport`'a çıkar. Yeni dosya `src/backend/Tests/TestSupport/LiveExchangeRates.cs`:

```csharp
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The real <see cref="ExchangeRateService"/> over a test's own rate rows, built by hand as one request
/// would be handed it.
/// </summary>
/// <remarks>
/// What outlives a request — the snapshot cache, the feed's version, the lock table — is passed in, so
/// a test builds one service per "request" and shares those between them, exactly as the running app does.
/// </remarks>
internal static class LiveExchangeRates
{
    /// <param name="now">
    /// The moment the rate table is read at: rows older than the freshness window before it are not seen.
    /// </param>
    public static ExchangeRateService Service(
        ApplicationDbContext db,
        DateTimeOffset now,
        HybridCache cache,
        RateFeed feed,
        RateLocks locks
    )
    {
        var store = new RateStore(db, new FixedTimeProvider(now));
        var options = new FixedOptionsSnapshot<ExchangeRateOptions>(new ExchangeRateOptions());

        return new ExchangeRateService(new OneStoreScopeFactory(store), db, options, cache, feed, locks);
    }

    /// <summary>A throwaway in-process HybridCache, unconnected to any other test's.</summary>
    public static HybridCache NewCache()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }

    /// <summary>
    /// Hands the seeded <see cref="RateStore"/> to the cache factory, which resolves one per load.
    /// </summary>
    /// <remarks>
    /// The service takes a scope factory rather than a store because a HybridCache load outlives the
    /// request that started it — see <c>ExchangeRateService.LoadAsync</c>. A test has one store and
    /// one context, so every "scope" here is the same thing; hand-written rather than a container,
    /// so it cannot quietly resolve anything the production factory does not ask for.
    /// </remarks>
    private sealed class OneStoreScopeFactory(RateStore store) : IServiceScopeFactory, IServiceScope, IServiceProvider
    {
        public IServiceScope CreateScope() => this;

        public IServiceProvider ServiceProvider => this;

        public object? GetService(Type serviceType) => serviceType == typeof(RateStore) ? store : null;

        public void Dispose() { }
    }

    /// <summary>
    /// An <see cref="IOptionsSnapshot{T}"/> over one fixed value, for constructing
    /// <see cref="ExchangeRateService"/> outside DI.
    /// </summary>
    private sealed class FixedOptionsSnapshot<T>(T value) : IOptionsSnapshot<T>
        where T : class
    {
        public T Value { get; } = value;

        public T Get(string? name) => Value;
    }
}
```

`src/backend/Tests/ExchangeRates/ExchangeRateServiceTests.cs`:

Using'lerden iki satır kalkar (artık bu dosyada kullanılmıyorlar) — eski (`:12` ve `:14`):

```csharp
using Microsoft.Extensions.DependencyInjection;
```

```csharp
using Microsoft.Extensions.Options;
```

Eski (`:54-107`, `BuildAsync`'ten `CreateHybridCache`'in sonuna kadar):

```csharp
    /// <summary>Seeds a clean table with <paramref name="rows"/> and returns a real service over it.</summary>
    private async Task<ExchangeRateService> BuildAsync(
        IEnumerable<ExchangeRate> rows,
        HybridCache? cache = null,
        RateFeed? feed = null
    )
    {
        var db = fixture.CreateContext();

        // Global rather than tenant-scoped, same as RateStoreTests: a neighbouring test's rows would
        // otherwise become part of this one's feed history.
        await db.ExchangeRates.ExecuteDeleteAsync();
        db.ExchangeRates.AddRange(rows);
        await db.SaveChangesAsync();

        return Service(db, cache ?? CreateHybridCache(), feed ?? new RateFeed());
    }

    private static ExchangeRateService Service(ApplicationDbContext db, HybridCache cache, RateFeed feed)
    {
        var store = new RateStore(db, new FixedTimeProvider(Now));
        var options = new FixedOptionsSnapshot<ExchangeRateOptions>(new ExchangeRateOptions());
        return new ExchangeRateService(new OneStoreScopeFactory(store), db, options, cache, feed);
    }

    /// <summary>
    /// Hands the seeded <see cref="RateStore"/> to the cache factory, which resolves one per load.
    /// </summary>
    /// <remarks>
    /// The service takes a scope factory rather than a store because a HybridCache load outlives the
    /// request that started it — see <c>ExchangeRateService.LoadAsync</c>. A test has one store and
    /// one context, so every "scope" here is the same thing; hand-written rather than a container,
    /// so it cannot quietly resolve anything the production factory does not ask for.
    /// </remarks>
    private sealed class OneStoreScopeFactory(RateStore store) : IServiceScopeFactory, IServiceScope, IServiceProvider
    {
        public IServiceScope CreateScope() => this;

        public IServiceProvider ServiceProvider => this;

        public object? GetService(Type serviceType) => serviceType == typeof(RateStore) ? store : null;

        public void Dispose() { }
    }

    // A throwaway in-process HybridCache, unconnected to any other test's — CodeFor's tests never
    // reach it, and the one test that does (No_chosen_rate_is_null_not_a_thrown_exception) needs an
    // empty one, not a cache that might still hold another test's snapshot under the same key.
    private static HybridCache CreateHybridCache()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }
```

Yeni:

```csharp
    /// <summary>Seeds a clean table with <paramref name="rows"/> and returns a real service over it.</summary>
    private async Task<ExchangeRateService> BuildAsync(
        IEnumerable<ExchangeRate> rows,
        HybridCache? cache = null,
        RateFeed? feed = null,
        RateLocks? locks = null
    )
    {
        var db = fixture.CreateContext();

        // Global rather than tenant-scoped, same as RateStoreTests: a neighbouring test's rows would
        // otherwise become part of this one's feed history.
        await db.ExchangeRates.ExecuteDeleteAsync();
        db.ExchangeRates.AddRange(rows);
        await db.SaveChangesAsync();

        return Service(db, cache ?? CreateHybridCache(), feed ?? new RateFeed(), locks);
    }

    /// <summary>One request's service over what the process shares: the cache, the feed, the lock table.</summary>
    private static ExchangeRateService Service(
        ApplicationDbContext db,
        HybridCache cache,
        RateFeed feed,
        RateLocks? locks = null
    ) => LiveExchangeRates.Service(db, Now, cache, feed, locks ?? new RateLocks(new FixedTimeProvider(Now)));

    // A throwaway in-process HybridCache, unconnected to any other test's — CodeFor's tests never
    // reach it, and the one test that does (No_chosen_rate_is_null_not_a_thrown_exception) needs an
    // empty one, not a cache that might still hold another test's snapshot under the same key.
    private static HybridCache CreateHybridCache() => LiveExchangeRates.NewCache();
```

Eski (`:379-391`, dosyanın sonundaki iç sınıf) — **sil**; `LiveExchangeRates`'e taşındı:

```csharp
    /// <summary>
    /// An <see cref="IOptionsSnapshot{T}"/> over one fixed value, for constructing
    /// <see cref="ExchangeRateService"/> outside DI. Kept local rather than added to
    /// <c>TestSupport</c>'s <see cref="StaticOptionsMonitor{T}"/> — that one was extracted after four
    /// duplicates; this is the first place anything needs an <see cref="IOptionsSnapshot{T}"/> double.
    /// </summary>
    private sealed class FixedOptionsSnapshot<T>(T value) : IOptionsSnapshot<T>
        where T : class
    {
        public T Value { get; } = value;

        public T Get(string? name) => Value;
    }
```

Yeni testler — `BeforeTheWatchersFirstRead_PricesStillCome` testinin (`:149-156`) hemen altına ekle:

```csharp
    /// <summary>
    /// A basket's lock holds the copy it was priced on: a request that pins it answers from that copy,
    /// whatever the table says by then.
    /// </summary>
    [RequiresDockerFact]
    public async Task APinnedRequest_AnswersFromTheLockedCopy_WhateverTheFeedSaysNow()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_645.74m, Now.AddSeconds(-5))], cache, feed, locks);

        var opened = await first.OpenLockAsync();
        var lockedStamp = await first.GetSnapshotStampAsync();

        var db = fixture.CreateContext();
        var newer = Row(CurrencyCode.HAS_ALTIN, 6_647.03m, Now.AddSeconds(-1));
        db.ExchangeRates.Add(newer);
        await db.SaveChangesAsync();
        feed.Advance(newer.Id);

        // A request that carries no lock reads the newer row…
        var live = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.Equal(6_647.03m, (await live.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price);

        // …and one pinned to the lock reads the copy the basket was priced on, through every door.
        var pinned = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.True(pinned.TryPin(opened.Id));

        Assert.Equal(6_645.74m, (await pinned.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price);
        Assert.Equal(6_645.74m, (await pinned.GetMetalRatesAsync(DisplayCurrency.TRY)).Gold!.Price);
        Assert.Equal(6_645.74m, (await pinned.GetPairSnapshotAsync(CurrencyCode.HAS_ALTIN)).ChosenRate!.BuyingPrice);

        // The stamp is the copy's own, so anything keyed on it is keyed on the copy actually priced from.
        Assert.Equal(lockedStamp, await pinned.GetSnapshotStampAsync());
    }

    /// <summary>
    /// <b>Pin before reading anything.</b> A pin that arrived after the first read could not change what
    /// was already priced, so it is refused out loud rather than quietly dropped.
    /// </summary>
    [RequiresDockerFact]
    public async Task APinAfterTheCopyWasRead_IsRefused()
    {
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var service = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], locks: locks);

        // Opening a lock reads the copy, which settles it for this unit of work.
        var opened = await service.OpenLockAsync();

        Assert.Throws<InvalidOperationException>(() => service.TryPin(opened.Id));
    }

    /// <summary>A lock whose time is up, or an id nobody opened, pins nothing — and the request stays on the live copy.</summary>
    [RequiresDockerFact]
    public async Task AnExpiredOrUnknownLock_IsNotPinned()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var clock = new ManualTimeProvider(Now);
        var locks = new RateLocks(clock);
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], cache, feed, locks);

        var opened = await first.OpenLockAsync();

        // The lifetime is the option's, counted from the moment of opening.
        var lifetime = TimeSpan.FromMinutes(new ExchangeRateOptions().RateLockMinutes);
        Assert.Equal(Now + lifetime, opened.ExpiresAt);

        clock.Advance(lifetime);

        var late = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.False(late.TryPin(opened.Id));
        Assert.False(late.TryPin(Guid.NewGuid()));

        Assert.Equal(6_700m, (await late.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price);
    }

    /// <summary>
    /// A pinned request reads a copy some lock already holds. Locking that copy again would give it a
    /// fresh lifetime, and a rate could be kept for as long as somebody kept asking.
    /// </summary>
    [RequiresDockerFact]
    public async Task APinnedRequest_CannotOpenALockOfItsOwn()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var locks = new RateLocks(new FixedTimeProvider(Now));
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], cache, feed, locks);
        var opened = await first.OpenLockAsync();

        var pinned = Service(fixture.CreateContext(), cache, feed, locks);
        Assert.True(pinned.TryPin(opened.Id));

        await Assert.ThrowsAsync<InvalidOperationException>(() => pinned.OpenLockAsync());
    }
```

- [ ] **Step 2: Testin kırıldığını gör**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~ExchangeRateServiceTests"`
Expected: derleme hatası — `CS1729: 'ExchangeRateService' does not contain a constructor that takes 6 arguments`,
`CS1061: 'ExchangeRateService' does not contain a definition for 'OpenLockAsync'` ve `'TryPin'`.

- [ ] **Step 3: Uygula**

`src/backend/Application/Common/Interfaces/Services/IExchangeRateService.cs:10-14` — eski:

```csharp
/// <remarks>
/// Four of these answer "what does this cost"; <see cref="GetPairSnapshotAsync"/> answers "and can we
/// believe it"; <see cref="GetLastKnownMetalGramRateAsync"/> answers "what's the newest we have, and
/// how old is it" — for the moment a screen must show something even though nothing here can be priced.
/// </remarks>
```

Yeni:

```csharp
/// <remarks>
/// Four of these answer "what does this cost"; <see cref="GetPairSnapshotAsync"/> answers "and can we
/// believe it"; <see cref="GetLastKnownMetalGramRateAsync"/> answers "what's the newest we have, and
/// how old is it" — for the moment a screen must show something even though nothing here can be priced.
/// <see cref="OpenLockAsync"/> and <see cref="TryPin"/> hold one copy of all of it still, for the
/// minutes a basket takes.
/// </remarks>
```

`IExchangeRateService.cs:107-112` — eski:

```csharp
    /// <summary>
    /// The stamp of the rate copy this request prices from — a different number for every copy the process
    /// loads. A cache of anything priced from the rates keys on it, so it cannot outlive the copy it came from.
    /// </summary>
    Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default);
}
```

Yeni:

```csharp
    /// <summary>
    /// The stamp of the rate copy this request prices from — a different number for every copy the process
    /// loads. A cache of anything priced from the rates keys on it, so it cannot outlive the copy it came from.
    /// </summary>
    Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the rate copy this request reads, so later requests can price from that same copy.
    /// </summary>
    /// <remarks>
    /// <para><b>Why a lock.</b> A basket is priced when a piece is scanned and sealed when the seller taps
    /// "tamamla", and the feed moves every few seconds in between. Priced at one reading and sealed at
    /// another, a fiş's own rate does not reproduce its price, and a piece sold at its label with no
    /// margin reports those seconds as a loss. The lock is that one reading, kept.</para>
    ///
    /// <para><b>The whole copy, not a rate.</b> Has altın, has gümüş, every cross: a fiş reads four
    /// different things off the rates, and all of them have to come from one instant.</para>
    ///
    /// <para>The caller is handed an id and nothing else. The figures stay the server's own.</para>
    /// </remarks>
    /// <returns>The lock's id, and the moment it stops answering.</returns>
    /// <exception cref="InvalidOperationException">
    /// This unit of work is itself pinned to a lock. Locking that copy again would renew a rate past its
    /// lifetime; a lock is opened on the live copy.
    /// </exception>
    Task<RateLock> OpenLockAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes this unit of work read the rate copy <paramref name="lockId"/> holds, instead of the live one.
    /// </summary>
    /// <remarks>
    /// <para><b>Pin before reading anything.</b> The first read settles the copy for the whole unit of
    /// work, so a pin arriving afterwards could not change what was already priced and would silently do
    /// nothing. It throws instead — the rule <c>FineGramRates.Declare</c> follows, for its reason.
    /// <c>RateLockBehaviour</c> is the one caller, ahead of every handler.</para>
    ///
    /// <para><see cref="GetLastKnownMetalGramRateAsync"/> is not part of the copy and stays live: it is
    /// shown, never priced from.</para>
    /// </remarks>
    /// <returns>
    /// <c>false</c> when the id names no lock, or one whose time is up. Nothing is pinned, and the caller
    /// refuses the request rather than pricing it live.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The rate copy was already read, or already pinned, on this unit of work.
    /// </exception>
    bool TryPin(Guid lockId);
}
```

`src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateService.cs`:

Eski (`:32-42`):

```csharp
/// <para><b>The copy's key carries the feed's version</b> (<see cref="RateFeedWatcher"/>): a new row
/// reaches the next request within a second; the TTL stays as the fallback when the watcher is not
/// running.</para>
/// </remarks>
public sealed class ExchangeRateService(
    IServiceScopeFactory scopeFactory,
    IApplicationDbContext dbContext,
    IOptionsSnapshot<ExchangeRateOptions> options,
    HybridCache hybridCache,
    IRateFeed feed
) : IExchangeRateService
```

Yeni:

```csharp
/// <para><b>The copy's key carries the feed's version</b> (<see cref="RateFeedWatcher"/>): a new row
/// reaches the next request within a second; the TTL stays as the fallback when the watcher is not
/// running.</para>
///
/// <para><b>A rate lock pins the copy.</b> A basket is priced over several requests and its fiş sealed
/// on one more, and each would otherwise read whichever copy is newest — a price quoted at one rate and
/// a seal at another. <see cref="OpenLockAsync"/> files the copy this request read under an id, and
/// <see cref="TryPin"/> makes a later request's memo that same copy: every method here then answers
/// from it, and neither the cache nor the feed's version is asked. <see cref="RateLocks"/> holds them.</para>
/// </remarks>
public sealed class ExchangeRateService(
    IServiceScopeFactory scopeFactory,
    IApplicationDbContext dbContext,
    IOptionsSnapshot<ExchangeRateOptions> options,
    HybridCache hybridCache,
    IRateFeed feed,
    RateLocks locks
) : IExchangeRateService
```

Eski (`:52-55`):

```csharp
    // Memoised for the lifetime of the request. No lock: this service is Scoped and a DbContext is
    // not thread-safe, so concurrent use of a single instance is already prevented a layer down.
    private FrozenDictionary<string, StoredRate>? _snapshot;
    private long _stamp;
```

Yeni:

```csharp
    // Memoised for the lifetime of the request: the copy the cache handed out, or the one a rate lock
    // pinned before anything was read. The whole copy rather than its two halves, because a lock needs
    // the object itself. No lock: this service is Scoped and a DbContext is not thread-safe, so
    // concurrent use of a single instance is already prevented a layer down.
    private RateSnapshot? _snapshot;

    // Whether that copy came from a rate lock rather than the cache. Such a request may not open a lock
    // of its own — see OpenLockAsync.
    private bool _pinned;
```

Eski (`:175-184`):

```csharp
    /// <inheritdoc />
    public async Task<PairSnapshot> GetPairSnapshotAsync(
        CurrencyCode symbol,
        CancellationToken cancellationToken = default
    )
    {
        var snapshot = await LoadAsync(cancellationToken);

        return Resolve(snapshot, symbol);
    }
```

Yeni (altına kilit bölümü eklenir):

```csharp
    /// <inheritdoc />
    public async Task<PairSnapshot> GetPairSnapshotAsync(
        CurrencyCode symbol,
        CancellationToken cancellationToken = default
    )
    {
        var snapshot = await LoadAsync(cancellationToken);

        return Resolve(snapshot.Frozen, symbol);
    }

    // -------------------------------------------------------------------------
    // Rate locks
    // -------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<RateLock> OpenLockAsync(CancellationToken cancellationToken = default)
    {
        // A pinned request reads a copy some lock already holds. Locking that copy again would hand it a
        // fresh lifetime, and a rate could then be kept for as long as somebody kept asking.
        if (_pinned)
            throw new InvalidOperationException(
                "This unit of work reads a pinned rate snapshot. A lock is opened on the live one."
            );

        var snapshot = await LoadAsync(cancellationToken);

        // The lifetime is read at the moment of opening, so an edited option reaches the next lock and
        // never one already running.
        return locks.Open(snapshot, TimeSpan.FromMinutes(Options.RateLockMinutes));
    }

    /// <inheritdoc />
    public bool TryPin(Guid lockId)
    {
        if (_snapshot is not null)
            throw new InvalidOperationException(
                "The rate snapshot was already settled on this unit of work. Pin before reading."
            );

        if (locks.Find(lockId) is not { } locked)
            return false;

        _snapshot = locked;
        _pinned = true;

        return true;
    }
```

Eski (`:209-215`):

```csharp
    /// <summary>The reading the counter should trade on for <paramref name="symbol"/>, if any.</summary>
    private async Task<ExchangeRate?> TradedRateAsync(CurrencyCode symbol, CancellationToken cancellationToken)
    {
        var snapshot = await LoadAsync(cancellationToken);

        return Resolve(snapshot, symbol).ChosenRate;
    }
```

Yeni:

```csharp
    /// <summary>The reading the counter should trade on for <paramref name="symbol"/>, if any.</summary>
    private async Task<ExchangeRate?> TradedRateAsync(CurrencyCode symbol, CancellationToken cancellationToken)
    {
        var snapshot = await LoadAsync(cancellationToken);

        return Resolve(snapshot.Frozen, symbol).ChosenRate;
    }
```

Eski (`:268-321`, `LoadAsync`'in özetinden `GetSnapshotStampAsync`'in sonuna):

```csharp
    /// <summary>
    /// The snapshot, from the request memo, the process-wide cache, or the database, in that order.
    /// </summary>
    /// <remarks>
    /// <para><c>HybridCache</c> also collapses a stampede: on a cold cache one request loads and the
    /// rest wait on it rather than each opening its own query.</para>
    ///
    /// <para><b>The factory opens its own scope, and that is what stampede protection costs.</b> The
    /// shared operation outlives whichever caller happened to start it — the token it receives is
    /// cancelled only when <i>every</i> waiter has given up — so a <see cref="RateStore"/> captured
    /// from this request's scope can be asked to read through a <c>DbContext</c> that request has
    /// already disposed. One client disconnecting would then fail the load for everybody still
    /// waiting on it, surfacing as every instrument reading Unavailable: a dead feed, from a healthy
    /// one. A scope of its own lives exactly as long as the load and belongs to no request.</para>
    /// </remarks>
    private async Task<FrozenDictionary<string, StoredRate>> LoadAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is not null)
            return _snapshot;

        // Read the options once. The factory can run after this method's caller has moved on, and a
        // hot-reloaded appsettings.json must not build one snapshot to two different sets of numbers.
        var settings = Options;

        // The key carries the feed's version: a new row makes a new key, so no load that began before the
        // row can be taken for the copy that includes it — the one a deletion could not rule out.
        var loaded = await hybridCache.GetOrCreateAsync(
            $"{SnapshotCacheKey}:{feed.Version}",
            (Scopes: scopeFactory, settings.MaxRateAgeMinutes, settings.SnapshotRowsPerPair),
            static async (state, ct) =>
            {
                await using var scope = state.Scopes.CreateAsyncScope();

                var rates = await scope
                    .ServiceProvider.GetRequiredService<RateStore>()
                    .LoadAsync(state.MaxRateAgeMinutes, state.SnapshotRowsPerPair, ct);

                return new RateSnapshot(Interlocked.Increment(ref s_loads), rates);
            },
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromSeconds(settings.SnapshotCacheTtlSeconds) },
            cancellationToken: cancellationToken
        );

        _stamp = loaded.Stamp;

        return _snapshot = loaded.Frozen;
    }

    /// <inheritdoc />
    public async Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default)
    {
        await LoadAsync(cancellationToken);
        return _stamp;
    }
```

Yeni:

```csharp
    /// <summary>
    /// The snapshot, from the request memo — which a rate lock may have pinned — the process-wide
    /// cache, or the database, in that order.
    /// </summary>
    /// <remarks>
    /// <para><c>HybridCache</c> also collapses a stampede: on a cold cache one request loads and the
    /// rest wait on it rather than each opening its own query.</para>
    ///
    /// <para><b>The factory opens its own scope, and that is what stampede protection costs.</b> The
    /// shared operation outlives whichever caller happened to start it — the token it receives is
    /// cancelled only when <i>every</i> waiter has given up — so a <see cref="RateStore"/> captured
    /// from this request's scope can be asked to read through a <c>DbContext</c> that request has
    /// already disposed. One client disconnecting would then fail the load for everybody still
    /// waiting on it, surfacing as every instrument reading Unavailable: a dead feed, from a healthy
    /// one. A scope of its own lives exactly as long as the load and belongs to no request.</para>
    /// </remarks>
    private async Task<RateSnapshot> LoadAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is not null)
            return _snapshot;

        // Read the options once. The factory can run after this method's caller has moved on, and a
        // hot-reloaded appsettings.json must not build one snapshot to two different sets of numbers.
        var settings = Options;

        // The key carries the feed's version: a new row makes a new key, so no load that began before the
        // row can be taken for the copy that includes it — the one a deletion could not rule out.
        return _snapshot = await hybridCache.GetOrCreateAsync(
            $"{SnapshotCacheKey}:{feed.Version}",
            (Scopes: scopeFactory, settings.MaxRateAgeMinutes, settings.SnapshotRowsPerPair),
            static async (state, ct) =>
            {
                await using var scope = state.Scopes.CreateAsyncScope();

                var rates = await scope
                    .ServiceProvider.GetRequiredService<RateStore>()
                    .LoadAsync(state.MaxRateAgeMinutes, state.SnapshotRowsPerPair, ct);

                return new RateSnapshot(Interlocked.Increment(ref s_loads), rates);
            },
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromSeconds(settings.SnapshotCacheTtlSeconds) },
            cancellationToken: cancellationToken
        );
    }

    /// <inheritdoc />
    public async Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default) =>
        (await LoadAsync(cancellationToken)).Stamp;
```

`using System.Collections.Frozen;` kalır (`Resolve` hâlâ `FrozenDictionary` alıyor). `RateLocks` B2'de singleton kayıtlı;
`ExchangeRateService` scoped kaldığı için DI'da başka değişiklik yok (`InfrastructureServicesExtensions.cs:34`).

`src/backend/Tests/TestSupport/StubExchangeRateService.cs:47` — şu satırın

```csharp
    public Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default) => Task.FromResult(Stamp);
```

altına ekle:

```csharp

    /// <remarks>
    /// Unused by default like every member a test does not lean on, and virtual like the gram rate: the
    /// tests that are about a lock override the one they need.
    /// </remarks>
    public virtual Task<RateLock> OpenLockAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    /// <inheritdoc cref="OpenLockAsync" path="/remarks" />
    public virtual bool TryPin(Guid lockId) => throw new NotSupportedException();
```

`src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md:161-162` — şu paragrafın

```markdown
The cache holds rows and baselines, never verdicts. Judging happens per read, so a change to
`MaxDeviationPercentage` applies on the next request instead of waiting for the snapshot to turn over.
```

altına ekle:

```markdown

**Rate locks.** A basket is priced over several requests and its fiş sealed on one more, and all of them
have to read one copy. `OpenLockAsync` files the copy the request read in `RateLocks` (singleton, in
memory, swept on every open) under a new id for `RateLockMinutes`. A later request that carries the id is
pinned to that copy by `RateLockBehaviour` (`TryPin`) before its handler runs, and every method here then
answers from it — the cache and the feed's version are not asked. Pinning comes before the first read or
it throws; an unknown or expired id is refused as `RateLock.Expired` (409). The copy is immutable, so a
lock is an id and a reference. A restart forgets every lock, which the counter sees as an expired one.
`GetLastKnownMetalGramRateAsync` is not part of the copy and stays live.
```

- [ ] **Step 4: Testin geçtiğini gör**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~ExchangeRateServiceTests"`
Expected: 15 passed (11 eski + 4 yeni), 0 failed, 0 skipped.

Run: `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt`
Expected: `Build succeeded`, 0 error.

Kurucusu değişen servis başka testlerde de kuruluyor mu diye tüm paketi derleyip kur testlerini çalıştır:

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~KuyumSmart.Tests.ExchangeRates"`
Expected: 0 failed, 0 skipped.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/Common/Interfaces/Services/IExchangeRateService.cs src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateService.cs src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md src/backend/Tests/TestSupport/LiveExchangeRates.cs src/backend/Tests/TestSupport/StubExchangeRateService.cs src/backend/Tests/ExchangeRates/ExchangeRateServiceTests.cs
git commit -m "feat(rates): a request can lock the rate copy it read, and a later one can pin it" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev B4: `IRateLocked`, `RateLockBehaviour`, `RateLock.Expired`

**Files:**
- Create: `src/backend/Application/Common/Interfaces/Messaging/IRateLocked.cs`
- Create: `src/backend/Application/Common/Behaviours/RateLockBehaviour.cs`
- Create: `src/backend/Domain/ExchangeRates/RateLockErrors.cs`
- Modify: `src/backend/Application/DependencyInjection.cs:23-28`
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.tr.json:151`, `AppTranslations.en.json:151`, `AppTranslations.de.json:151` (altına)
- Test (yeni): `src/backend/Tests/Common/RateLockBehaviourTests.cs`
- Test (mevcut, değişmez): `src/backend/Tests/Common/ErrorTranslationTests.cs` — yeni hata kodunu kendiliğinden yakalar

**Interfaces:**
- Consumes: `IExchangeRateService.TryPin(Guid)` (B3).
- Produces:
  - `public interface IRateLocked { Guid? RateLockId { get; } }` — `KuyumSmart.Application.Common.Interfaces.Messaging`; **isteğin** üzerinde durur.
  - `public sealed class RateLockBehaviour<TRequest, TResponse>(IExchangeRateService exchangeRates) : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull where TResponse : IOperationResult`.
  - `RateLockErrors.Expired` — `Error.Conflict("RateLock.Expired", …)` → HTTP 409 (`Api/Common/CustomResults.cs:70`, `ErrorType.Conflict => 409`; ayrıca kayıt gerekmez).
  - Pipeline sırası: Logging → Validation → TenantValidation → **RateLock** → Performance → Caching → CacheInvalidation.

Sıranın neden güvenli olduğu (okuyarak doğrulandı): kilit taşıyacak isteklerin validator'larından yalnız
`CompleteSaleDocumentCommandValidator` kur servisine dokunuyor ve yalnız `GetLastKnownMetalGramRateAsync`'i çağırıyor
(`TypedGramRateRules.cs:50`); o okuma kopyayı yüklemez (`ExchangeRateService.cs:109-169`, `LoadAsync` çağrısı yok). Yani
validator'lardan sonra `TryPin` hâlâ "ilk okumadan önce"dir. Bir gün bir validator kopyayı okursa `TryPin` yüksek sesle
patlar; sessizce yanlış kurdan fiyatlamaz.

- [ ] **Step 1: Failing testleri yaz**

Yeni dosya `src/backend/Tests/Common/RateLockBehaviourTests.cs`:

```csharp
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Tests.TestSupport;
using MediatR;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A request that names a rate lock is pinned to it before its handler runs — or refused, and the
/// handler never runs at all.
/// </summary>
public class RateLockBehaviourTests
{
    private static readonly Guid Known = Guid.NewGuid();

    /// <summary>A request that can carry a lock, the way a price query does.</summary>
    private sealed record Priced(Guid? RateLockId) : IQuery<int>, IRateLocked;

    /// <summary>A request that has nothing to do with rates.</summary>
    private sealed record Plain : IQuery<int>;

    /// <summary>Knows one lock, and records every id it was asked to pin.</summary>
    private sealed class Pinning() : StubExchangeRateService(gramRate: null)
    {
        public List<Guid> Asked { get; } = [];

        public override bool TryPin(Guid lockId)
        {
            Asked.Add(lockId);
            return lockId == Known;
        }
    }

    /// <summary>The handler at the end of the pipeline: answers 7, and says whether it ran.</summary>
    private sealed class Handler
    {
        public bool Ran { get; private set; }

        public Task<Result<int>> Handle(CancellationToken cancellationToken)
        {
            Ran = true;
            return Task.FromResult(Result.Success(7));
        }
    }

    private static Task<Result<int>> SendAsync<TRequest>(TRequest request, Pinning rates, Handler handler)
        where TRequest : notnull =>
        new RateLockBehaviour<TRequest, Result<int>>(rates).Handle(request, handler.Handle, CancellationToken.None);

    [Fact]
    public async Task ARequestThatCannotCarryALock_GoesStraightThrough()
    {
        var rates = new Pinning();
        var handler = new Handler();

        var result = await SendAsync(new Plain(), rates, handler);

        Assert.Equal(7, result.Value);
        Assert.Empty(rates.Asked);
    }

    /// <summary>The lock is optional on every read: without one the request is priced live, as it always was.</summary>
    [Fact]
    public async Task ARequestThatNamesNoLock_GoesStraightThrough()
    {
        var rates = new Pinning();
        var handler = new Handler();

        var result = await SendAsync(new Priced(RateLockId: null), rates, handler);

        Assert.Equal(7, result.Value);
        Assert.Empty(rates.Asked);
    }

    [Fact]
    public async Task ALockThatStands_IsPinned_AndTheHandlerRuns()
    {
        var rates = new Pinning();
        var handler = new Handler();

        var result = await SendAsync(new Priced(Known), rates, handler);

        Assert.Equal([Known], rates.Asked);
        Assert.True(handler.Ran);
        Assert.Equal(7, result.Value);
    }

    /// <summary>
    /// Refused rather than priced live: a basket whose lock has gone must not quietly pick up a second
    /// rate for one of its lines.
    /// </summary>
    [Fact]
    public async Task ALockThatIsUnknownOrExpired_IsRefused_AndTheHandlerNeverRuns()
    {
        var rates = new Pinning();
        var handler = new Handler();

        var result = await SendAsync(new Priced(Guid.NewGuid()), rates, handler);

        Assert.True(result.IsFailure);
        Assert.Equal(RateLockErrors.Expired, result.Error);
        Assert.Equal("RateLock.Expired", result.Error.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.False(handler.Ran);
    }

    /// <summary>
    /// A cached answer is keyed by the query, not by the rate copy it was priced on: a cacheable request
    /// that carried a lock would hand one basket another basket's prices.
    /// </summary>
    [Fact]
    public void NoRequestThatCarriesALock_IsCacheable()
    {
        var both = typeof(IRateLocked)
            .Assembly.GetTypes()
            .Where(type => !type.IsInterface)
            .Where(type => typeof(IRateLocked).IsAssignableFrom(type) && typeof(ICacheableQuery).IsAssignableFrom(type))
            .Select(type => type.Name);

        Assert.Empty(both);
    }
}
```

- [ ] **Step 2: Testin kırıldığını gör**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~RateLockBehaviourTests"`
Expected: derleme hatası — `CS0246: The type or namespace name 'IRateLocked' could not be found`, aynısı
`RateLockBehaviour<,>` ve `RateLockErrors` için.

- [ ] **Step 3: Uygula**

Yeni dosya `src/backend/Application/Common/Interfaces/Messaging/IRateLocked.cs`:

```csharp
namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// A command or query that can be priced on a rate lock: the copy of the rates a basket was first
/// priced on, instead of whatever the feed says now.
/// </summary>
/// <remarks>
/// <para><b>On the request, never the handler</b> — the rule <see cref="ITenantScoped"/> follows.
/// <c>RateLockBehaviour</c> inspects the request type at runtime; a handler marked instead compiles,
/// runs, and silently prices live.</para>
///
/// <para><b>The handler does nothing about it.</b> Every rate is read through
/// <c>IExchangeRateService</c>, and the behaviour has pinned that service to the lock's copy before the
/// handler is called.</para>
///
/// <para><b>Never together with <see cref="ICacheableQuery"/>.</b> The cache keys an answer by the
/// query, not by the copy it was priced on, and would hand one basket another basket's prices.</para>
/// </remarks>
public interface IRateLocked
{
    /// <summary>
    /// The lock to price under, or <c>null</c> to price live. An id only: the figures are the server's
    /// own copy and never come from the client.
    /// </summary>
    Guid? RateLockId { get; }
}
```

Yeni dosya `src/backend/Domain/ExchangeRates/RateLockErrors.cs`:

```csharp
namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Errors about a rate lock — the copy of the rates a basket is priced and sealed on.
/// </summary>
public static class RateLockErrors
{
    /// <summary>
    /// The request named a lock that no longer answers: its time is up, or the server never held it —
    /// which, after a restart, is every lock there was.
    /// </summary>
    /// <remarks>
    /// <para>A conflict, not a validation failure: the request is well formed, and would have worked a
    /// minute ago. The counter answers it the same way either time — it opens a new lock and prices the
    /// basket again — which is why "expired" and "unknown" are one code.</para>
    ///
    /// <para>Never answered by pricing live instead. A basket half priced on one copy and half on
    /// another is the fault the lock exists to remove.</para>
    /// </remarks>
    public static readonly Error Expired = Error.Conflict(
        "RateLock.Expired",
        "The rate lock is unknown or has expired. Open a new one and price the basket again."
    );
}
```

Yeni dosya `src/backend/Application/Common/Behaviours/RateLockBehaviour.cs`:

```csharp
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Common.Behaviours;

/// <summary>
/// Pins a request that names a rate lock to the rate copy that lock holds, before its handler runs.
/// </summary>
/// <remarks>
/// <para><b>Here rather than in each handler</b>, because six requests carry a lock and every one of
/// them reads its rates through the one scoped <see cref="IExchangeRateService"/>. Pinned once, ahead of
/// the handler, the lock reaches the label price, the standard values, a piece's cost rates and the
/// fixed-cost conversions alike — and a handler has nothing to remember.</para>
///
/// <para><b>After validation, before anything reads a rate.</b> A malformed request is refused without
/// touching a lock, and the pin has to land before the first read of the copy or it throws
/// (<see cref="IExchangeRateService.TryPin"/>). No validator of a locked request reads the copy: the one
/// that touches rates asks for the last-known figure, which is read live and is not part of it.</para>
///
/// <para><b>A lock that does not stand refuses the request</b> — it is never priced live instead. A
/// basket whose lock has gone must not pick up a second rate for one of its lines.</para>
/// </remarks>
public sealed class RateLockBehaviour<TRequest, TResponse>(IExchangeRateService exchangeRates)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IOperationResult
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken
    )
    {
        if (request is IRateLocked { RateLockId: { } lockId } && !exchangeRates.TryPin(lockId))
            return (TResponse)TResponse.CreateFailure(RateLockErrors.Expired);

        return await next(cancellationToken);
    }
}
```

Tipli başarısızlık, `TenantValidationBehaviour.cs:34` ve `ValidationBehaviour.cs:43` ile aynı yoldan döner:
`(TResponse)TResponse.CreateFailure(error)` (`IOperationResult`'ın statik soyut üyesi, `Domain/Common/Result.cs:9`).

`src/backend/Application/DependencyInjection.cs:23-28` — eski:

```csharp
            cfg.AddOpenBehavior(typeof(LoggingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(TenantValidationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(PerformanceBehaviour<,>));
            cfg.AddOpenBehavior(typeof(CachingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(CacheInvalidationBehaviour<,>));
```

Yeni:

```csharp
            cfg.AddOpenBehavior(typeof(LoggingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(TenantValidationBehaviour<,>));
            // After the two refusals that need no rates, and before anything that could read one: the
            // pin has to land ahead of the first read of the rate copy, or it throws.
            cfg.AddOpenBehavior(typeof(RateLockBehaviour<,>));
            cfg.AddOpenBehavior(typeof(PerformanceBehaviour<,>));
            cfg.AddOpenBehavior(typeof(CachingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(CacheInvalidationBehaviour<,>));
```

Çeviriler. Üç dosyada da 151. satırın (`"ExchangeRate.CashRate.NoteOnly"`) altına bir satır eklenir.

`src/backend/Api/Resources/Localization/AppTranslations.tr.json:151` — eski:

```json
  "ExchangeRate.CashRate.NoteOnly": "Yalnız dolar ya da euro sorulabilir.",
```

Yeni:

```json
  "ExchangeRate.CashRate.NoteOnly": "Yalnız dolar ya da euro sorulabilir.",
  "RateLock.Expired": "Kur eskidi. Kuru yenileyip tekrar dene.",
```

`AppTranslations.en.json:151` — eski:

```json
  "ExchangeRate.CashRate.NoteOnly": "Only dollars or euros can be asked for.",
```

Yeni:

```json
  "ExchangeRate.CashRate.NoteOnly": "Only dollars or euros can be asked for.",
  "RateLock.Expired": "The rate has expired. Refresh the rate and try again.",
```

`AppTranslations.de.json:151` — eski:

```json
  "ExchangeRate.CashRate.NoteOnly": "Nur Dollar oder Euro können abgefragt werden.",
```

Yeni:

```json
  "ExchangeRate.CashRate.NoteOnly": "Nur Dollar oder Euro können abgefragt werden.",
  "RateLock.Expired": "Der Kurs ist abgelaufen. Aktualisieren Sie den Kurs und versuchen Sie es erneut.",
```

Çevirileri eklemeden önce `ErrorTranslationTests`'i çalıştırırsan üç dilde de
`AppTranslations.{lang}.json has no entry for: RateLock.Expired (RateLockErrors)` ile kırılır; test hata sınıflarını
reflection'la topluyor (`TestSupport/TranslationFiles.cs:53-70`), elle bir listeye eklemek gerekmez.

- [ ] **Step 4: Testin geçtiğini gör**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~RateLockBehaviourTests|FullyQualifiedName~ErrorTranslationTests"`
Expected: 9 passed (5 + 4), 0 failed, 0 skipped.

Run: `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt`
Expected: `Build succeeded`, 0 error.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/Common/Interfaces/Messaging/IRateLocked.cs src/backend/Application/Common/Behaviours/RateLockBehaviour.cs src/backend/Domain/ExchangeRates/RateLockErrors.cs src/backend/Application/DependencyInjection.cs src/backend/Api/Resources/Localization/AppTranslations.tr.json src/backend/Api/Resources/Localization/AppTranslations.en.json src/backend/Api/Resources/Localization/AppTranslations.de.json src/backend/Tests/Common/RateLockBehaviourTests.cs
git commit -m "feat(rates): a request that names a rate lock is pinned to it before its handler runs" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev B5: İstekler ve uçlar kilidi taşır; fiş kilitsiz tamamlanmaz

**Files:**
- Create: `src/backend/Application/Valuables/OpenRateLock/OpenRateLockCommand.cs`
- Modify: `src/backend/Application/Products/ScanProduct/ScanProductQuery.cs:15-19`
- Modify: `src/backend/Application/Products/GetById/GetProductByIdQuery.cs:8-12`
- Modify: `src/backend/Application/Valuables/ValueValuable/ValueValuableQuery.cs:23-41`
- Modify: `src/backend/Application/Valuables/GetPriceBoard/GetPriceBoardQuery.cs:29-33`
- Modify: `src/backend/Application/Valuables/GetCounterRate/GetCounterRateQuery.cs` (B1 sonrası: `Not cacheable` satırından kayıt tanımının sonuna)
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs:64-65, 84-89, 122-125`
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommandValidator.cs:14`
- Modify: `src/backend/Api/Endpoints/Valuations.cs` (tam dosya)
- Modify: `src/backend/Api/Endpoints/Products.cs:36-42, 67-70, 163-178, 216-221`
- Modify: `src/backend/Api/Endpoints/Sales.cs:63-70, 164-170`
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json` (`"PropertyName.Rate"` satırının altına; HEAD'de 211)
- Test (yeni): `src/backend/Tests/Valuables/OpenRateLockTests.cs`
- Test (yeni): `src/backend/Tests/Sales/RateLockIsRequiredTests.cs`
- Test: `src/backend/Tests/Common/RateLockBehaviourTests.cs` (bir `[Theory]` eklenir)
- Test: `src/backend/Tests/Sales/CompleteSaleRateTests.cs` (kilit testleri)
- Test (çağrı yerleri): `src/backend/Tests/Sales/CompleteSaleTransactionTests.cs:209-233`, `src/backend/Tests/Sales/CompleteSaleMixedKindsTests.cs:91-118`, `src/backend/Tests/Sales/SaleProfitTests.cs:638-642`, `src/backend/Tests/Vaults/TypedRateIsBoundedTests.cs:29-41`, `src/backend/Tests/Vaults/SterlingCannotEnterADrawerTests.cs:142-169`

**Interfaces:**
- Consumes: `IRateLocked`, `RateLockBehaviour`, `RateLockErrors.Expired` (B4); `IExchangeRateService.OpenLockAsync` (B3); `LiveExchangeRates` (B3); `RateLocks` (B2).
- Produces (ön yüz yarısı bu adlara dayanır; değiştirme):
  - `POST /api/Valuations/rate-locks` — operationId `OpenRateLock`, gövdesiz, `AnyTenantRolePolicy`, 200 → `RateLockDto { id: uuid, expiresAt: date-time, lifetimeSeconds: int }`.
  - `OpenRateLockCommand : ICommand<RateLockDto>, ITenantScoped`; `RateLockDto(Guid Id, DateTimeOffset ExpiresAt, int LifetimeSeconds)`.
  - `GET /api/Products/scan/{code}?codeType=&rateLockId=` ve `GET /api/Products/{id}?rateLockId=` — tek tek bağlanan parametre, camelCase (`codeType` gibi; üretilen istemcide `scanProductParams.ts:11`).
  - `GET /api/Valuations?…&RateLockId=`, `GET /api/Valuations/board?Side=&QuoteIn=&RateLockId=`, `GET /api/Valuations/counter-rate?Metal=&Currency=&RateLockId=` — `[AsParameters]` kaydı, PascalCase (`QuoteIn` gibi; `getPriceBoardParams.ts:13`).
  - `POST /api/Sales` gövdesinde `rateLockId` **zorunlu** (`Guid RateLockId`, varsayılansız).
  - Kilit bilinmiyor/süresi dolmuş: HTTP 409, ProblemDetails `code: "RateLock.Expired"` — altı ucun hepsinde.
  - Kayıt imzaları: `ScanProductQuery(string Code, ScanCodeType CodeType = ScanCodeType.OwnTenant, Guid? RateLockId = null)`, `GetProductByIdQuery(int Id, Guid? RateLockId = null)`, `ValueValuableQuery(…, DisplayCurrency QuoteIn, Guid? RateLockId = null)`, `GetPriceBoardQuery(ValuationSide Side, DisplayCurrency QuoteIn, Guid? RateLockId = null)`, `GetCounterRateQuery(FineMetal Metal, DisplayCurrency Currency, Guid? RateLockId = null)`, `CompleteSaleDocumentCommand(…, IReadOnlyList<SaleTenderInput> Tenders, Guid RateLockId, bool AcceptLoss = false, IReadOnlyList<EnteredPureGoldRate>? EnteredPureGoldRates = null)`.

Doğrulandı: bu altı istekten hiçbiri `ICacheableQuery` değil (`Application` altında `ICacheableQuery` uyhandean 15 tip var;
`Products`'ta yalnız `GetCategoriesQuery`, `Valuables`'ta yalnız `GetGoldCoinsQuery`). B4'teki `NoRequestThatCarriesALock_IsCacheable`
bunu bundan sonra da tutar. Kopya damgasıyla anahtarlanan tek önbellek `PriceScreenQuotes` (`PriceScreenQuotes.cs:44-47`);
kilit taşıyan hiçbir handler ona ulaşmıyor (`GetPriceBoardQueryHandler` `IValuationService` + `PriceBoardCatalog` kullanır), ve
sabitli bir örnekte `GetSnapshotStampAsync` kilitli kopyanın kendi damgasını döndürdüğü için (B3 testi) anahtar yine fiyatın
geldiği kopyayı adlandırır. Mağaza marjlarının önbelleği (`TenantRateSheet`) kiracı + gün + marj sürümüyle anahtarlıdır; kur
kopyasından bağımsızdır.

Mevcut harness hakkında: fiş testleri handler'ı elle kurar (`CompleteSaleTransactionTests.cs:195-206`), MediatR pipeline'ı
ayağa kaldıran bir test altyapısı yok ve `StubExchangeRateService` tek bir sabit kur verir; "iki çağrı arasında besleme oynar"
onunla kurulamaz. En küçük dikiş: gerçek `ExchangeRateService` (`LiveExchangeRates`, B3) + ortak `RateLocks`/`RateFeed`/`HybridCache`,
ve handler'ın önüne `RateLockBehaviour`'ı MediatR'ın dizdiği sırayla elle koymak. Pipeline'ın kendisi kurulmaz; sıra B4'te
`DependencyInjection.cs`'te okunur.

- [ ] **Step 1: Failing testleri yaz**

Yeni dosya `src/backend/Tests/Valuables/OpenRateLockTests.cs`:

```csharp
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Valuables.OpenRateLock;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

/// <summary>Opening a lock answers with its id, its end, and how many seconds the counter may count on.</summary>
public class OpenRateLockTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 3, 10, 8, 0, TimeSpan.Zero);

    /// <summary>A rate service whose only answer is the lock it opens.</summary>
    private sealed class Locking(RateLock opened) : StubExchangeRateService(gramRate: null)
    {
        public override Task<RateLock> OpenLockAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(opened);
    }

    private static async Task<RateLockDto> OpenAsync(RateLock opened, DateTimeOffset answeredAt)
    {
        var handler = new OpenRateLockCommandHandler(new Locking(opened), new FixedTimeProvider(answeredAt));

        return (await handler.Handle(new OpenRateLockCommand(), CancellationToken.None)).Value;
    }

    [Fact]
    public async Task TheAnswerIsTheLock_AndTheSecondsItHasLeft()
    {
        var opened = new RateLock(Guid.NewGuid(), Now.AddMinutes(10));

        Assert.Equal(new RateLockDto(opened.Id, opened.ExpiresAt, LifetimeSeconds: 600), await OpenAsync(opened, Now));
    }

    /// <summary>
    /// The answer leaves a moment after the lock was opened. The counter counts the seconds on its own
    /// clock, so it is never told of a second the lock does not have.
    /// </summary>
    [Fact]
    public async Task APartOfASecond_IsNotPromised()
    {
        var opened = new RateLock(Guid.NewGuid(), Now.AddMinutes(10));

        Assert.Equal(599, (await OpenAsync(opened, Now.AddMilliseconds(250))).LifetimeSeconds);
    }
}
```

Yeni dosya `src/backend/Tests/Sales/RateLockIsRequiredTests.cs`:

```csharp
using FluentValidation.TestHelper;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Domain.Common;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Sales;

/// <summary>A fiş names the rate lock its basket was priced under, or it is not completed.</summary>
public class RateLockIsRequiredTests
{
    private static CompleteSaleDocumentCommandValidator Validator() =>
        new(new FakeLocalizer(), new StubExchangeRateService(null));

    private static CompleteSaleDocumentCommand Fis(Guid rateLockId) =>
        new(
            VaultId: 1,
            CounterpartyId: null,
            Currency: DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: null,
            Notes: null,
            Items: [],
            Tenders: [],
            RateLockId: rateLockId
        );

    /// <summary>A body that leaves the field out binds it as the empty id, which is what this refuses.</summary>
    [Fact]
    public async Task AFisThatNamesNoLock_IsRefusedOnThatField()
    {
        var result = await Validator().TestValidateAsync(Fis(Guid.Empty));

        result.ShouldHaveValidationErrorFor(x => x.RateLockId);
    }

    [Fact]
    public async Task AFisThatNamesALock_PassesThatRule()
    {
        var result = await Validator().TestValidateAsync(Fis(Guid.NewGuid()));

        result.ShouldNotHaveValidationErrorFor(x => x.RateLockId);
    }
}
```

`src/backend/Tests/Common/RateLockBehaviourTests.cs` — using'lere ekle:

```csharp
using KuyumSmart.Application.Products.GetById;
using KuyumSmart.Application.Products.ScanProduct;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Application.Valuables.GetCounterRate;
using KuyumSmart.Application.Valuables.GetPriceBoard;
using KuyumSmart.Application.Valuables.ValueValuable;
```

ve `NoRequestThatCarriesALock_IsCacheable` testinin üstüne ekle:

```csharp
    /// <summary>
    /// The marker rides on the request — the behaviour inspects the request type — so each of the six is
    /// pinned here by name. A basket priced through a request that forgot it would mix two rate copies.
    /// </summary>
    [Theory]
    [InlineData(typeof(ScanProductQuery))]
    [InlineData(typeof(GetProductByIdQuery))]
    [InlineData(typeof(ValueValuableQuery))]
    [InlineData(typeof(GetPriceBoardQuery))]
    [InlineData(typeof(GetCounterRateQuery))]
    [InlineData(typeof(CompleteSaleDocumentCommand))]
    public void EveryRequestABasketIsPricedThrough_CarriesItsLock(Type request) =>
        Assert.True(typeof(IRateLocked).IsAssignableFrom(request), $"{request.Name} does not carry the rate lock.");
```

`src/backend/Tests/Sales/CompleteSaleRateTests.cs` (B1'de yazıldı):

Using'lere ekle:

```csharp
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using Microsoft.Extensions.Caching.Hybrid;
```

Eski (`CompleteAsync`'in gövdesindeki satır):

```csharp
        var (handler, command) = Fis(db, user, shop, ratesOn(db), price);

        return await handler.Handle(command, CancellationToken.None);
```

Yeni:

```csharp
        // The handler alone, with nothing in front of it to pin a lock: the id names none, and the fiş
        // is sealed on whatever copy the service reads live.
        var (handler, command) = Fis(db, user, shop, ratesOn(db), price, rateLockId: Guid.NewGuid());

        return await handler.Handle(command, CancellationToken.None);
```

Eski (`Fis`'in imzası):

```csharp
    private static (CompleteSaleDocumentCommandHandler Handler, CompleteSaleDocumentCommand Command) Fis(
        ApplicationDbContext db,
        FakeCurrentUser user,
        Shop shop,
        IExchangeRateService exchangeRates,
        decimal price
    )
```

Yeni:

```csharp
    private static (CompleteSaleDocumentCommandHandler Handler, CompleteSaleDocumentCommand Command) Fis(
        ApplicationDbContext db,
        FakeCurrentUser user,
        Shop shop,
        IExchangeRateService exchangeRates,
        decimal price,
        Guid rateLockId
    )
```

Eski (`Fis` içinde komutun son argümanı):

```csharp
                    SettlementVaultId: null,
                    Description: null
                ),
            ]
        );

        return (handler, command);
```

Yeni:

```csharp
                    SettlementVaultId: null,
                    Description: null
                ),
            ],
            RateLockId: rateLockId
        );

        return (handler, command);
```

`OnADayTheShopSetItsOwnHasFiyati_AFisIsStillSealedAtTheMarket` testinin altına, `CompleteAsync`'in üstüne ekle:

```csharp
    // ── The lock ──────────────────────────────────────────────────────────────
    //
    // Prod fiş 2026-00001: 14 ayar, 4,26 gr, 165 milyem işçilik, no margin — (0,165 + 0,585) × 4,26 = 3,195
    // has. Priced at 6.645,74 it read ₺21.233,14; by "tamamla" the feed said 6.647,03, the fiş was sealed
    // at that, and the cash counted for 3,194 has: a profit of −0,001 on a sale that earned nothing.

    private const decimal LockedRate = 6_645.74m;
    private const decimal MovedRate = 6_647.03m;

    /// <summary>The label at the locked rate: 3,195 × 6.645,74 = ₺21.233,1393, to the kuruş.</summary>
    private const decimal PricedAtTheLock = 21_233.14m;

    /// <summary>
    /// What outlives a request in the running app: the snapshot cache, the feed's version, the lock
    /// table and the clock that table expires by.
    /// </summary>
    private sealed class Server
    {
        public HybridCache Cache { get; } = LiveExchangeRates.NewCache();
        public RateFeed Feed { get; } = new();
        public ManualTimeProvider Clock { get; } = new(RungAt);
        public RateLocks Locks { get; }

        public Server() => Locks = new RateLocks(Clock);

        /// <summary>One request's rate service, over that request's own context.</summary>
        public IExchangeRateService RequestOn(ApplicationDbContext db) =>
            LiveExchangeRates.Service(db, RungAt, Cache, Feed, Locks);
    }

    [RequiresDockerFact]
    public async Task AFisIsSealedAtTheRateItsBasketWasPricedAt_HoweverTheFeedMovedSince()
    {
        var shop = await SeedAsync(netWeight: 4.26m, workmanship: 0.165m);
        var server = new Server();

        try
        {
            var opened = await PriceTheBasketAsync(server);
            await FeedSaysAsync(server, MovedRate, RungAt.AddSeconds(-1));

            var result = await CompleteUnderLockAsync(shop, server, opened.Id, PricedAtTheLock);

            // No AcceptLoss on the command: at the locked rate the label is the cost, to the kuruş.
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

            var fis = await ReadAsync(result.Value);

            Assert.Equal(LockedRate, fis.PureGoldRate);
            Assert.Equal(PureGoldRateSource.Feed, fis.PureGoldRateSource);
            Assert.Equal(3.195m, Assert.Single(fis.Tenders).FineValue);
            Assert.Equal(0.000m, Assert.Single(fis.Profits).Amount);
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>
    /// The same fiş with nothing pinned, which is what production did: sealed at the moved feed, the
    /// label sits under the new cost and the owner is asked to confirm a loss nobody made.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSameFis_SealedAtTheMovedFeed_IsTheLossTheLockExistsToPrevent()
    {
        var shop = await SeedAsync(netWeight: 4.26m, workmanship: 0.165m);
        var server = new Server();

        try
        {
            await PriceTheBasketAsync(server);
            await FeedSaysAsync(server, MovedRate, RungAt.AddSeconds(-1));

            var result = await CompleteAsync(shop, server.RequestOn, PricedAtTheLock);

            Assert.True(result.IsFailure);
            Assert.Equal("Sale.Price.BelowCostNeedsConfirmation", result.Error.Code);
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AFisWhoseLockIsUnknownOrHasExpired_IsRefused_AndNothingIsWritten()
    {
        var shop = await SeedAsync(netWeight: 4.26m, workmanship: 0.165m);
        var server = new Server();

        try
        {
            var opened = await PriceTheBasketAsync(server);

            var unknown = await CompleteUnderLockAsync(shop, server, Guid.NewGuid(), PricedAtTheLock);
            Assert.Equal(RateLockErrors.Expired, unknown.Error);

            server.Clock.Advance(TimeSpan.FromMinutes(new ExchangeRateOptions().RateLockMinutes));

            var expired = await CompleteUnderLockAsync(shop, server, opened.Id, PricedAtTheLock);
            Assert.Equal(RateLockErrors.Expired, expired.Error);

            await using var db = fixture.CreateContext();
            Assert.False(await db.SaleDocuments.AnyAsync());
            Assert.False(await db.VaultMovements.AnyAsync());
        }
        finally
        {
            await ClearAsync();
        }
    }

    /// <summary>The first request of a basket: the feed says <see cref="LockedRate"/>, and that copy is locked.</summary>
    private async Task<RateLock> PriceTheBasketAsync(Server server)
    {
        await using (var clear = fixture.CreateContext())
            await clear.ExchangeRates.ExecuteDeleteAsync();

        await FeedSaysAsync(server, LockedRate, RungAt.AddSeconds(-10));

        await using var db = fixture.CreateContext();

        return await server.RequestOn(db).OpenLockAsync();
    }

    /// <summary>The outside job writes a has altın row, and the watcher notices it.</summary>
    private async Task FeedSaysAsync(Server server, decimal hasAltin, DateTimeOffset at)
    {
        await using var db = fixture.CreateContext();

        var row = new ExchangeRate
        {
            Provider = Provider.Harem,
            CurrencyCode = CurrencyCode.HAS_ALTIN,
            BuyingPrice = hasAltin,
            SellingPrice = hasAltin + 20m,
            QueryDate = at,
            RateDate = at,
        };
        db.ExchangeRates.Add(row);
        await db.SaveChangesAsync();

        server.Feed.Advance(row.Id);
    }

    /// <summary>
    /// Rings the ring up as the pipeline does: the lock the command names is pinned first, and only then
    /// does the handler run.
    /// </summary>
    private async Task<Result<int>> CompleteUnderLockAsync(Shop shop, Server server, Guid rateLockId, decimal price)
    {
        var user = new FakeCurrentUser { UserId = shop.OwnerId };
        await using var db = fixture.CreateContext(user);

        var exchangeRates = server.RequestOn(db);
        var (handler, command) = Fis(db, user, shop, exchangeRates, price, rateLockId);

        return await new RateLockBehaviour<CompleteSaleDocumentCommand, Result<int>>(exchangeRates).Handle(
            command,
            cancellationToken => handler.Handle(command, cancellationToken),
            CancellationToken.None
        );
    }
```

- [ ] **Step 2: Testin kırıldığını gör**

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~CompleteSaleRateTests|FullyQualifiedName~RateLockIsRequiredTests|FullyQualifiedName~OpenRateLockTests|FullyQualifiedName~RateLockBehaviourTests"`
Expected: derleme hatası — `CS1739: The best overload for 'CompleteSaleDocumentCommand' does not have a parameter named 'RateLockId'`
ve `CS0234: The type or namespace name 'OpenRateLock' does not exist in the namespace 'KuyumSmart.Application.Valuables'`.

- [ ] **Step 3: Uygula**

Yeni dosya `src/backend/Application/Valuables/OpenRateLock/OpenRateLockCommand.cs`:

```csharp
namespace KuyumSmart.Application.Valuables.OpenRateLock;

/// <summary>A rate lock as the counter holds it.</summary>
/// <param name="Id">What the counter sends back with every price the basket asks for, and with the fiş.</param>
/// <param name="ExpiresAt">When the lock stops answering, on the server's clock.</param>
/// <param name="LifetimeSeconds">
/// How long the lock has left as this answer leaves, in whole seconds, rounded down. <b>What the counter
/// counts down from, on its own clock</b> — a phone's clock can be minutes out, and comparing it with
/// <paramref name="ExpiresAt"/> would expire a fresh lock at once or keep a dead one alive.
/// </param>
public sealed record RateLockDto(Guid Id, DateTimeOffset ExpiresAt, int LifetimeSeconds);

/// <summary>
/// Locks the rates a basket is about to be priced on.
/// </summary>
/// <remarks>
/// <para><b>Asked once per basket, by its first price.</b> Every price after it and the fiş itself carry
/// the id, so the label a customer was told, the floor it is held to and the rate the document is sealed
/// at are one reading — see <c>IExchangeRateService.OpenLockAsync</c>.</para>
///
/// <para><b>It carries no lock itself, deliberately.</b> A lock is opened on the live copy. A request
/// pinned to an old lock that opened a new one would renew a rate past its lifetime, and the service
/// refuses that.</para>
///
/// <para>Tenant-scoped for who may ask, not for what is held: the rates are the same for every shop and
/// the lock stores nothing of this one's.</para>
/// </remarks>
public sealed record OpenRateLockCommand : ICommand<RateLockDto>, ITenantScoped;

internal sealed class OpenRateLockCommandHandler(IExchangeRateService exchangeRates, TimeProvider timeProvider)
    : ICommandHandler<OpenRateLockCommand, RateLockDto>
{
    public async Task<Result<RateLockDto>> Handle(OpenRateLockCommand request, CancellationToken cancellationToken)
    {
        var opened = await exchangeRates.OpenLockAsync(cancellationToken);

        // Rounded down: the counter is never promised a second the lock does not have.
        var left = opened.ExpiresAt - timeProvider.GetUtcNow();

        return Result.Success(new RateLockDto(opened.Id, opened.ExpiresAt, (int)left.TotalSeconds));
    }
}
```

`src/backend/Application/Products/ScanProduct/ScanProductQuery.cs:15-19` — eski:

```csharp
/// <para><b>The ShortCode seek is the one that can leave the tenant</b>, which is what serves a
/// public label opened on a stranger's phone — and exactly why it is taken only when the caller asked
/// for that reach with <see cref="ScanCodeType.AnyTenant"/>. See <see cref="ScanCodeType"/>.</para>
/// </remarks>
public sealed record ScanProductQuery(string Code, ScanCodeType CodeType = ScanCodeType.OwnTenant) : IQuery<ProductDto>;
```

Yeni:

```csharp
/// <para><b>The ShortCode seek is the one that can leave the tenant</b>, which is what serves a
/// public label opened on a stranger's phone — and exactly why it is taken only when the caller asked
/// for that reach with <see cref="ScanCodeType.AnyTenant"/>. See <see cref="ScanCodeType"/>.</para>
///
/// <para><b>Priced live, or on a basket's rate lock.</b> The counter scans a piece into a basket and
/// sends the basket's lock, so every line of it comes off one rate copy. Without one — the product
/// list, a label opened on a stranger's phone — the price is the live one. Never cacheable.</para>
/// </remarks>
public sealed record ScanProductQuery(
    string Code,
    ScanCodeType CodeType = ScanCodeType.OwnTenant,
    Guid? RateLockId = null
) : IQuery<ProductDto>, IRateLocked;
```

`src/backend/Application/Products/GetById/GetProductByIdQuery.cs:8-12` — eski:

```csharp
/// <summary>
/// Returns full product details for the authenticated owner by product ID.
/// Applies the global tenant filter automatically — no cross-tenant access.
/// </summary>
public sealed record GetProductByIdQuery(int Id) : IQuery<ProductDto>;
```

Yeni:

```csharp
/// <summary>
/// Returns full product details for the authenticated owner by product ID.
/// Applies the global tenant filter automatically — no cross-tenant access.
/// </summary>
/// <remarks>
/// <b>Priced live, or on a basket's rate lock.</b> The product screen sends none. The counter sends its
/// basket's lock when the rate is renewed and each piece's label has to be read again on the new copy.
/// Never cacheable.
/// </remarks>
public sealed record GetProductByIdQuery(int Id, Guid? RateLockId = null) : IQuery<ProductDto>, IRateLocked;
```

`src/backend/Application/Valuables/ValueValuable/ValueValuableQuery.cs:23-41` — eski:

```csharp
/// <remarks>
/// <para>Not cacheable, deliberately: it is a live quote off a rate that moves, and a cached one
/// would pre-fill yesterday's gold price into today's fiş. <c>IExchangeRateService</c> already holds
/// its own five-second cache, which is the right place for it.</para>
///
/// <para>The same service the completing handler calls, so the price the seller was shown and the
/// rate the document records come from one door.</para>
/// </remarks>
public sealed record ValueValuableQuery(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity,
    ValuationSide Side,
    /// <summary>The money to quote in. Distinct from <paramref name="Currency"/>, which is what the
    /// cash <i>is</i> — a dollar tender quoted in lira sets both, and they are different facts.</summary>
    DisplayCurrency QuoteIn
) : IQuery<ValuationDto>, ITenantScoped
```

Yeni:

```csharp
/// <remarks>
/// <para>Not cacheable, deliberately: it is a quote off a rate that moves, and a cached one would
/// pre-fill yesterday's gold price into today's fiş — or, under a rate lock, one basket's copy into
/// another's. <c>IExchangeRateService</c> already holds its own five-second cache, which is the right
/// place for it.</para>
///
/// <para>The same service the completing handler calls, so the price the seller was shown and the
/// rate the document records come from one door — and, with the basket's rate lock on both, from one
/// copy.</para>
/// </remarks>
public sealed record ValueValuableQuery(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity,
    ValuationSide Side,
    /// <summary>The money to quote in. Distinct from <paramref name="Currency"/>, which is what the
    /// cash <i>is</i> — a dollar tender quoted in lira sets both, and they are different facts.</summary>
    DisplayCurrency QuoteIn,
    /// <summary>The basket's rate lock: the quote comes off the rate copy it holds instead of the live one.</summary>
    Guid? RateLockId = null
) : IQuery<ValuationDto>, ITenantScoped, IRateLocked
```

`src/backend/Application/Valuables/GetPriceBoard/GetPriceBoardQuery.cs:29-33` — eski:

```csharp
/// <para>Not cacheable, for <c>ValueValuableQuery</c>'s reason: it is a live quote.</para>
/// </remarks>
public sealed record GetPriceBoardQuery(ValuationSide Side, DisplayCurrency QuoteIn)
    : IQuery<IReadOnlyList<BoardPriceDto>>,
        ITenantScoped;
```

Yeni:

```csharp
/// <para>Not cacheable, for <c>ValueValuableQuery</c>'s reason: it is a quote off a rate that moves,
/// or off the copy one basket's rate lock holds.</para>
/// </remarks>
/// <param name="RateLockId">
/// The basket's rate lock: every tile is priced off the rate copy it holds, so a tap adds a line at the
/// rate the rest of the basket was priced at.
/// </param>
public sealed record GetPriceBoardQuery(ValuationSide Side, DisplayCurrency QuoteIn, Guid? RateLockId = null)
    : IQuery<IReadOnlyList<BoardPriceDto>>,
        ITenantScoped,
        IRateLocked;
```

`src/backend/Application/Valuables/GetCounterRate/GetCounterRateQuery.cs` (B1'in yazdığı hali) — eski:

```csharp
/// <para>Not cacheable: a live rate.</para>
/// </remarks>
public sealed record GetCounterRateQuery(FineMetal Metal, DisplayCurrency Currency)
    : IQuery<CounterRateDto>,
        ITenantScoped;
```

Yeni:

```csharp
/// <para><b>Under the basket's rate lock it is the basket's rate</b>, not the live one: the copy the
/// lock holds is the copy the fiş will be sealed on. A lock opened in the feed's silence is silent too
/// — the counter types a rate, and that holds until the next lock.</para>
///
/// <para>Not cacheable: a rate that moves, or one basket's copy of it.</para>
/// </remarks>
public sealed record GetCounterRateQuery(FineMetal Metal, DisplayCurrency Currency, Guid? RateLockId = null)
    : IQuery<CounterRateDto>,
        ITenantScoped,
        IRateLocked;
```

`src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs:64-65` — eski:

```csharp
    IReadOnlyList<SaleItemInput> Items,
    IReadOnlyList<SaleTenderInput> Tenders,
```

Yeni:

```csharp
    IReadOnlyList<SaleItemInput> Items,
    IReadOnlyList<SaleTenderInput> Tenders,
    /// <summary>
    /// The rate lock the basket was priced under. The fiş is sealed on that same rate copy.
    /// </summary>
    /// <remarks>
    /// <para><b>Required: there is no fiş without one.</b> Priced at one reading and sealed at another,
    /// a document's own rate does not reproduce its prices, and a piece sold at its label with no
    /// margin reports the seconds in between as a loss — and asks its owner to confirm it.</para>
    ///
    /// <para>An id and nothing else. The rates are the server's own copy; a client that could send
    /// them could choose what its sale earned.</para>
    /// </remarks>
    Guid RateLockId,
```

`CompleteSaleDocumentCommand.cs:84-89` — eski:

```csharp
) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    // The sale reports read off Products.Sold*, which step 4 below writes. Nothing caches the
    // documents themselves — a fiş list is a live thing a seller refreshes while working.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.SalesReport, CacheTags.TenantReport, CacheTags.ProfitReport];
```

Yeni:

```csharp
) : ICommand<int>, ITenantScoped, ICacheInvalidating, IRateLocked
{
    // The sale reports read off Products.Sold*, which step 4 below writes. Nothing caches the
    // documents themselves — a fiş list is a live thing a seller refreshes while working.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.SalesReport, CacheTags.TenantReport, CacheTags.ProfitReport];

    // The marker's id is optional because a price may be asked live; a fiş's is not, so the property
    // above is not nullable and this is the only place the two meet.
    Guid? IRateLocked.RateLockId => RateLockId;
```

`CompleteSaleDocumentCommand.cs:122-125` — eski:

```csharp
        // The seal: one has gram rate for the whole fiş, asked once. Every profit figure on the
        // document and on each of its lines is computed against this number, so that the item side and
        // the tender side cannot be priced off two different instants and leave the document's own
        // arithmetic not adding up.
```

Yeni:

```csharp
        // The seal: one has gram rate for the whole fiş, asked once. Every profit figure on the
        // document and on each of its lines is computed against this number, so that the item side and
        // the tender side cannot be priced off two different instants and leave the document's own
        // arithmetic not adding up.
        //
        // And it is the rate the basket was priced at. RateLockBehaviour pinned this request's rate
        // service to the copy the command's lock holds before this handler was called, so the board,
        // the standard values and a piece's cost rates below all read that copy and never a newer one.
        // Nothing here asks for the lock: reading the rates is what honours it.
```

`src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommandValidator.cs:14` — eski:

```csharp
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);
```

Yeni:

```csharp
        RuleFor(x => x.VaultId).GreaterThan(0).WithName(localizer["PropertyName.VaultId"]);

        // A body that leaves the lock out binds it as the empty id. Whether a named lock still stands is
        // RateLockBehaviour's question, asked after this one.
        RuleFor(x => x.RateLockId).NotEmpty().WithName(localizer["PropertyName.RateLockId"]);
```

Çeviri — üç dosyada `"PropertyName.Rate"` satırının (HEAD'de 211; B4'ten sonra 212) altına:

`AppTranslations.tr.json` — eski:

```json
  "PropertyName.Rate": "Kur",
```

Yeni:

```json
  "PropertyName.Rate": "Kur",
  "PropertyName.RateLockId": "Kur kilidi",
```

`AppTranslations.en.json` — eski:

```json
  "PropertyName.Rate": "Rate",
```

Yeni:

```json
  "PropertyName.Rate": "Rate",
  "PropertyName.RateLockId": "Rate lock",
```

`AppTranslations.de.json` — eski:

```json
  "PropertyName.Rate": "Kurs",
```

Yeni:

```json
  "PropertyName.Rate": "Kurs",
  "PropertyName.RateLockId": "Kurssperre",
```

`src/backend/Api/Endpoints/Valuations.cs` — dosyanın tamamı şununla değişir (B1'in düzelttiği `GetCounterRate` açıklaması
korunur, kilit cümlesi eklenir):

```csharp
using KuyumSmart.Application.Valuables.GetCounterRate;
using KuyumSmart.Application.Valuables.GetPriceBoard;
using KuyumSmart.Application.Valuables.OpenRateLock;
using KuyumSmart.Application.Valuables.ValueValuable;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// What the counter is quoted for a valuable.
/// </summary>
/// <remarks>
/// <para>Feeds the POS line before the seller argues with it. A <c>null</c> rate in the response is the
/// screen's cue that no quote exists and the operator has to type a price — sterling, or a metal the
/// rate feed cannot reach. That is deliberately not an error: refusing the tender would be wrong, and
/// quoting sterling as if it were lira would be worse.</para>
///
/// <para><b>And the lock a basket is quoted under.</b> <c>rate-locks</c> opens one; every read here
/// takes it as an optional <c>RateLockId</c> and then answers off the rate copy it holds. A lock that
/// is unknown or has run out is a 409 the counter answers by opening another.</para>
/// </remarks>
public sealed class Valuations : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(ValueValuable, string.Empty)
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<ValuationDto>(StatusCodes.Status200OK)
            // The rate lock the request named is unknown or has run out.
            .ProducesProblem(StatusCodes.Status409Conflict)
            // The rate feed is down and this valuable cannot be priced without it.
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        groupBuilder
            .MapGet(GetPriceBoard, "board")
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<IReadOnlyList<BoardPriceDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);

        groupBuilder
            .MapGet(GetCounterRate, "counter-rate")
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<CounterRateDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Every seller prices a basket, so every tenant role may lock its rates. Nothing of the shop's is
        // held: the lock is a copy of rates that are the same for everyone.
        groupBuilder
            .MapPost(OpenRateLock, "rate-locks")
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy)
            .Produces<RateLockDto>(StatusCodes.Status200OK);
    }

    /// <summary>Price one valuable at the counter's rates</summary>
    /// <remarks>
    /// Live, or with RateLockId on the rate copy that lock holds. 409 RateLock.Expired when the lock is unknown or has
    /// run out.
    /// </remarks>
    internal static async Task<IResult> ValueValuable([AsParameters] ValueValuableQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Price one unit of every valuable the counter's tiles show</summary>
    /// <remarks>
    /// Live, or with RateLockId on the rate copy that lock holds. 409 RateLock.Expired when the lock is unknown or has
    /// run out.
    /// </remarks>
    internal static async Task<IResult> GetPriceBoard([AsParameters] GetPriceBoardQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the has gram rate a fiş rung up now would be sealed at</summary>
    /// <remarks>
    /// The market's has rate, which is what the completing handler seals from. The shop's own has fiyatı counts its
    /// stock and never a fiş, so it is not this rate. A null rate means the feed is silent and the counter types one;
    /// the feed's last-known reading comes with it as a suggestion. With RateLockId the rate is the one the lock
    /// holds, which is the rate the basket's fiş will be sealed at; 409 RateLock.Expired when the lock is unknown or
    /// has run out.
    /// </remarks>
    internal static async Task<IResult> GetCounterRate([AsParameters] GetCounterRateQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Lock the rates a basket is priced on</summary>
    /// <remarks>
    /// Holds the current rate copy for a fixed time and answers with its id. Send the id with every price the basket
    /// asks for and with the fiş itself, and all of them read that one copy. lifetimeSeconds is how long the lock has
    /// left as the answer leaves: count it down on the device's own clock rather than comparing expiresAt with it.
    /// </remarks>
    internal static async Task<IResult> OpenRateLock(ISender sender)
    {
        var result = await sender.Send(new OpenRateLockCommand());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
```

`src/backend/Api/Endpoints/Products.cs:36-42` — eski:

```csharp
        groupBuilder
            .MapGet(ScanProduct, "scan/{code:maxlength(50)}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.PublicScan);
```

Yeni:

```csharp
        groupBuilder
            .MapGet(ScanProduct, "scan/{code:maxlength(50)}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // The rate lock the request named is unknown or has run out.
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.PublicScan);
```

`Products.cs:67-70` — eski:

```csharp
        authenticated
            .MapGet(GetProductById, "{id:int}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);
```

Yeni:

```csharp
        authenticated
            .MapGet(GetProductById, "{id:int}")
            .Produces<ProductDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // The rate lock the request named is unknown or has run out.
            .ProducesProblem(StatusCodes.Status409Conflict);
```

`Products.cs:163-178` — eski:

```csharp
    /// <summary>Scan barcode — unified ShortCode / CustomBarcode / ProductCode lookup</summary>
    /// <remarks>
    /// Resolves a ShortCode, a CustomBarcode or a product Code alike. codeType sets how far the lookup reaches, not how
    /// the value is read: OwnTenant (default) stays inside the caller's own stock, and AnyTenant additionally resolves
    /// another tenant's publicly visible product by ShortCode — which is what the public product page needs and no
    /// authenticated stock screen should ask for.
    /// </remarks>
    internal static async Task<IResult> ScanProduct(
        ISender sender,
        string code,
        ScanCodeType codeType = ScanCodeType.OwnTenant
    )
    {
        var result = await sender.Send(new ScanProductQuery(code, codeType));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
```

Yeni:

```csharp
    /// <summary>Scan barcode — unified ShortCode / CustomBarcode / ProductCode lookup</summary>
    /// <remarks>
    /// Resolves a ShortCode, a CustomBarcode or a product Code alike. codeType sets how far the lookup reaches, not how
    /// the value is read: OwnTenant (default) stays inside the caller's own stock, and AnyTenant additionally resolves
    /// another tenant's publicly visible product by ShortCode — which is what the public product page needs and no
    /// authenticated stock screen should ask for. rateLockId prices the product on the rate copy that lock holds
    /// instead of the live one, which is how every line of one basket comes off one reading; 409 RateLock.Expired when
    /// the lock is unknown or has run out.
    /// </remarks>
    internal static async Task<IResult> ScanProduct(
        ISender sender,
        string code,
        ScanCodeType codeType = ScanCodeType.OwnTenant,
        Guid? rateLockId = null
    )
    {
        var result = await sender.Send(new ScanProductQuery(code, codeType, rateLockId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
```

`Products.cs:216-221` — eski:

```csharp
    /// <summary>Get product details by ID</summary>
    internal static async Task<IResult> GetProductById(ISender sender, int id)
    {
        var result = await sender.Send(new GetProductByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
```

Yeni:

```csharp
    /// <summary>Get product details by ID</summary>
    /// <remarks>
    /// rateLockId prices the product on the rate copy that lock holds instead of the live one — what the counter asks
    /// when a basket's rate is renewed. 409 RateLock.Expired when the lock is unknown or has run out.
    /// </remarks>
    internal static async Task<IResult> GetProductById(ISender sender, int id, Guid? rateLockId = null)
    {
        var result = await sender.Send(new GetProductByIdQuery(id, rateLockId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }
```

`src/backend/Api/Endpoints/Sales.cs:63-70` — eski:

```csharp
        counter
            .MapPost(CompleteSale, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Not enough in the drawer, a piece already sold, or another seller moved the drawer
            // first. All three are retryable states, not bad requests.
            .ProducesProblem(StatusCodes.Status409Conflict);
```

Yeni:

```csharp
        counter
            .MapPost(CompleteSale, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // Not enough in the drawer, a piece already sold, another seller moved the drawer first, or
            // the basket's rate lock ran out (RateLock.Expired). All of them are retryable states, not
            // bad requests.
            .ProducesProblem(StatusCodes.Status409Conflict);
```

`Sales.cs:164-170` — eski:

```csharp
    /// <summary>Close a fiş — items out, tenders in, the rest on account</summary>
    internal static async Task<IResult> CompleteSale(CompleteSaleDocumentCommand command, ISender sender)
    {
        var result = await sender.Send(command);

        return result.Match(id => Results.Created($"/api/Sales/{id}", id), CustomResults.Problem);
    }
```

Yeni:

```csharp
    /// <summary>Close a fiş — items out, tenders in, the rest on account</summary>
    /// <remarks>
    /// Sealed on the rate copy rateLockId names, the one the basket was priced on, so the rate on the fiş is the rate
    /// its prices came from. 409 RateLock.Expired when that lock is unknown or has run out: open a new one, price the
    /// basket again and resend.
    /// </remarks>
    internal static async Task<IResult> CompleteSale(CompleteSaleDocumentCommand command, ISender sender)
    {
        var result = await sender.Send(command);

        return result.Match(id => Results.Created($"/api/Sales/{id}", id), CustomResults.Problem);
    }
```

Kırılan beş çağrı yeri (hepsi testte; üretim kodunda komut yalnız gövdeden bağlanır, `Sales.cs:165`). Hiçbirinin önünde
`RateLockBehaviour` yok, yani kimlik hiçbir şeyi sabitlemez; yalnız kaydın zorunlu alanını doldurur.

1) `src/backend/Tests/Sales/CompleteSaleTransactionTests.cs:231-233` — eski:

```csharp
                ],
                AcceptLoss: true
            ),
```

Yeni:

```csharp
                ],
                RateLockId: Guid.NewGuid(),
                AcceptLoss: true
            ),
```

2) `src/backend/Tests/Sales/CompleteSaleMixedKindsTests.cs:116-118` — eski:

```csharp
                ),
            ]
        );
```

Yeni:

```csharp
                ),
            ],
            RateLockId: Guid.NewGuid()
        );
```

3) `src/backend/Tests/Sales/SaleProfitTests.cs:642` — eski:

```csharp
    ) => new(2, 5, DisplayCurrency.TRY, residualUnit, null, null, items, tenders);
```

Yeni:

```csharp
    ) => new(2, 5, DisplayCurrency.TRY, residualUnit, null, null, items, tenders, Guid.NewGuid());
```

4) `src/backend/Tests/Vaults/TypedRateIsBoundedTests.cs:37-39` — eski:

```csharp
            Items: [],
            Tenders: [],
            AcceptLoss: false,
```

Yeni:

```csharp
            Items: [],
            Tenders: [],
            RateLockId: Guid.NewGuid(),
            AcceptLoss: false,
```

5) `src/backend/Tests/Vaults/SterlingCannotEnterADrawerTests.cs:167-169` — eski:

```csharp
                ),
            ]
        );
```

Yeni:

```csharp
                ),
            ],
            RateLockId: Guid.NewGuid()
        );
```

(4) için not: `AFis_TakesARealRate` ve `AFis_NeedsNoRateAtAll` `ShouldNotHaveAnyValidationErrors` diyor; boş kimlik yeni
kuralı tetiklerdi, o yüzden gerçek bir kimlik şart.

- [ ] **Step 4: Testin geçtiğini gör**

Run: `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt`
Expected: `Build succeeded`, 0 error.

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~CompleteSaleRateTests|FullyQualifiedName~RateLockIsRequiredTests|FullyQualifiedName~OpenRateLockTests|FullyQualifiedName~RateLockBehaviourTests"`
Expected: 19 passed (4 + 2 + 2 + 11), 0 failed, 0 skipped.

Sonra tüm paket (beş çağrı yeri ve çeviri eşliği dahil):

Run: `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt`
Expected: 0 failed, 0 skipped. Atlanan test varsa Docker kapalıdır: aç, tekrar çalıştır.

Sözleşme değişti (`rateLockId`, `RateLockId`, `POST rate-locks`, `rateLockId` gövdede zorunlu). API istemcisini yeniden
üretmek ön yüz planının ilk işidir; bu commit `src/angular/src/app/core/api/` altına dokunmaz.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/Valuables/OpenRateLock/OpenRateLockCommand.cs src/backend/Application/Products/ScanProduct/ScanProductQuery.cs src/backend/Application/Products/GetById/GetProductByIdQuery.cs src/backend/Application/Valuables/ValueValuable/ValueValuableQuery.cs src/backend/Application/Valuables/GetPriceBoard/GetPriceBoardQuery.cs src/backend/Application/Valuables/GetCounterRate/GetCounterRateQuery.cs src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommandValidator.cs src/backend/Api/Endpoints/Valuations.cs src/backend/Api/Endpoints/Products.cs src/backend/Api/Endpoints/Sales.cs src/backend/Api/Resources/Localization/AppTranslations.tr.json src/backend/Api/Resources/Localization/AppTranslations.en.json src/backend/Api/Resources/Localization/AppTranslations.de.json src/backend/Tests/Valuables/OpenRateLockTests.cs src/backend/Tests/Sales/RateLockIsRequiredTests.cs src/backend/Tests/Common/RateLockBehaviourTests.cs src/backend/Tests/Sales/CompleteSaleRateTests.cs src/backend/Tests/Sales/CompleteSaleTransactionTests.cs src/backend/Tests/Sales/CompleteSaleMixedKindsTests.cs src/backend/Tests/Sales/SaleProfitTests.cs src/backend/Tests/Vaults/TypedRateIsBoundedTests.cs src/backend/Tests/Vaults/SterlingCannotEnterADrawerTests.cs
git commit -m "fix(sales): a fiş is sealed on the rate its prices were quoted at" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---


### Görev 6: API istemcisini yeni sözleşmeden üret

Üretilen istemci bu görevde commit'lenmez. Yeni sözleşmede `CompleteSaleDocumentCommand.rateLockId` zorunlu
olduğu ve `getProductById` ikinci argüman olarak `params` aldığı için üç çağrı bu andan itibaren derlenmez
(`completeSale`'i çağıran iki yer ve `ai-studio.ts`); Görev F0 onları derlenir hale getirir ve üretilen
dosyaları kendi commit'ine alır. Böylece hiçbir commit kırık bir ön yüz bırakmaz.

**Files:**
- Regenerate: `src/angular/src/app/core/api/**` (Orval; elle düzenlenmez)
- Create, sonra sil: `src/angular/orval.alt.config.ts`

**Interfaces:**
- Consumes: Görev B5'in bıraktığı backend sözleşmesi.
- Produces (Görev F0–F5 bunlara dayanır):
  - `ValuationsService.openRateLock(options?): Observable<RateLockDto>`;
    `RateLockDto { id: string; expiresAt: string; lifetimeSeconds: number }`
  - `ScanProductParams { codeType?: ScanCodeType; rateLockId?: string }`
  - `ProductsService.getProductById(id: number, params?: GetProductByIdParams, options?)`;
    `GetProductByIdParams { rateLockId?: string }`
  - `ValueValuableParams`, `GetPriceBoardParams`, `GetCounterRateParams`: `RateLockId?: string`
  - `CompleteSaleDocumentCommand.rateLockId: string` (zorunlu)

- [ ] **Step 1: Backend'i yan klasöre derle**

```powershell
dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt
```

Beklenen: `Build succeeded` ve `0 Error(s)`.

- [ ] **Step 2: Yeni backend'i 5123'te aç (arka planda)**

5122'deki örnek kullanıcının; eski sözleşmeyi sunuyor ve durdurulmaz. Ortam değişkeni olmadan açılan örnek
Production'da prod veritabanına bağlanır.

```powershell
cd src/backend/Api
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5123'
dotnet ..\Tests\bin\alt\bin\Api\debug\KuyumSmart.Api.dll
```

Beklenen log satırları, ikisi de görülmeden devam edilmez:
`Hosting environment: Development` ve `Now listening on: http://localhost:5123`.

- [ ] **Step 3: Yeni sözleşmenin OpenAPI'de olduğunu gör**

```powershell
(Invoke-WebRequest http://localhost:5123/openapi/v1.json).Content |
  Select-String -Pattern 'rate-locks', 'rateLockId', 'RateLockId' -AllMatches |
  ForEach-Object { $_.Matches.Value } | Group-Object | Select-Object Name, Count
```

Beklenen: üç adın üçü de en az bir kez.

- [ ] **Step 4: Geçici Orval ayarını yaz**

`src/angular/orval.alt.config.ts`:

```ts
import { defineConfig } from 'orval';

import base from './orval.config';

// Throwaway. The checked-in config reads the backend on 5122, which is the user's running instance
// and still serves the old contract; this reads the same document from the new build on 5123.
const { kuyumsmart } = base as { kuyumsmart: { input: object; output: object } };

export default defineConfig({
  kuyumsmart: { ...kuyumsmart, input: { target: 'http://localhost:5123/openapi/v1.json' } },
});
```

- [ ] **Step 5: İstemciyi üret**

`clean: true` klasörü belgeyi çekmeden önce siler ve `npx orval` `preapi` kancasını çalıştırmaz. 5123
dinlemiyorsa klasör boş kalır; Step 2'nin logu görülmeden bu adım çalıştırılmaz.

```powershell
cd src/angular
npx orval --config orval.alt.config.ts
```

Beklenen: `kuyumsmart` için hatasız bitiş.

- [ ] **Step 6: Üretilen sözleşmeyi doğrula**

```powershell
cd src/angular
Select-String -Path src/app/core/api/valuations/valuations.service.ts -Pattern 'openRateLock'
Select-String -Path src/app/core/api/models/completeSaleDocumentCommand.ts -Pattern 'rateLockId'
Select-String -Path src/app/core/api/models/scanProductParams.ts, src/app/core/api/models/getProductByIdParams.ts -Pattern 'rateLockId'
Select-String -Path src/app/core/api/models/valueValuableParams.ts, src/app/core/api/models/getPriceBoardParams.ts, src/app/core/api/models/getCounterRateParams.ts -Pattern 'RateLockId'
```

Beklenen: her satır en az bir eşleşme; `completeSaleDocumentCommand.ts`'te `rateLockId: string;` (soru işareti
yok).

- [ ] **Step 7: Geçici ayarı sil, 5123'ü kapat**

```powershell
Remove-Item src/angular/orval.alt.config.ts
```

5123'teki süreci durdur. `git status --short` yalnız `src/angular/src/app/core/api/` altını (ve kullanıcının
`product-form-dialog` dosyalarını) göstermeli; `orval.alt.config.ts` görünmemeli.

- [ ] **Step 8: Commit yok**

Üretilen dosyalar Görev F0'ın commit'ine girer.

---

### Görev F0: Tamamla anında kilit: yeniden üretilen istemci derlensin

Görev 6 istemciyi yeniden üretti ve commit'lemedi. O andan beri üç çağrı derlenmiyor: `completeSale`'i çağıran
iki yer (`rateLockId` zorunlu) ve `getProductById`'ye ikinci argüman olarak seçenek veren bir yer (ikinci
argüman artık `params`). Bu görev en küçük gerçek davranışla derlemeyi düzeltir: iki satış yolu da fişi
göndermeden hemen önce bir kilit açar. Fiş bugünkü gibi tamamlama anının kurundan mühürlenir; sepetin kilidi
F2 ve F4'te gelir.

**Files:**
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.ts:1384-1408` (`complete()`)
- Modify: `src/angular/src/app/features/products/quick-sale-dialog/quick-sale-dialog.ts:21-23, 99-103, 240-285` (`send()`)
- Modify: `src/angular/src/app/features/ai-studio/ai-studio.ts:285`
- Commit'e girer, düzenlenmez: `src/angular/src/app/core/api/**` (Görev 6 Step 8)
- Test: yok (aşağıda)

**Interfaces:**
- Consumes: `ValuationsService.openRateLock(options?): Observable<RateLockDto>`;
  `RateLockDto { id: string; expiresAt: string; lifetimeSeconds: number }`;
  `CompleteSaleDocumentCommand.rateLockId: string`;
  `ProductsService.getProductById(id: number, params?: GetProductByIdParams, options?)`.
- Produces: yok (yeni dışa açık imza yok).

- [ ] **Step 1: Failing spec'i yaz**

Yazılacak spec yok. `pos-screen` ve `quick-sale-dialog` için spec dosyası bulunmuyor
(`src/angular/src/app/features/pos/pos-screen/` altında yalnız `pure-gold-rate.spec.ts`,
`quick-sale-dialog/` altında yalnız `.ts` ve `.html`), komutu kuran ya da `openRateLock`'u taklit eden bir
spec de yok: `ValuationsService`'i taklit eden iki spec (`counter-tray.spec.ts:110`,
`pure-gold-rate.spec.ts:121`) `useValue` ile yalnız kendi çağırdıkları metodu veriyor ve derlenmeye devam
ediyor. Bu görevin kırmızısı derlemenin kendisidir.

- [ ] **Step 2: Kırıldığını gör**

```powershell
cd src/angular
npx ng build --output-path <scratch>/ngbuild
```

Beklenen: derleme başarısız, tam üç hata:
- `pos-screen.ts`: `TS2741: Property 'rateLockId' is missing in type … but required in type 'CompleteSaleDocumentCommand'`
- `quick-sale-dialog.ts`: aynı hata
- `ai-studio.ts`: `TS2559: Type '{ context: HttpContext; }' has no properties in common with type 'GetProductByIdParams'`

Başka bir dosyada hata çıkarsa dur ve raporla: sözleşme bu planın varsaydığından farklı üretilmiştir.

- [ ] **Step 3: Uygula**

`pos-screen.ts`, `complete()` içinde şunu (1384-1388):

```ts
    // A plain await, not a resource: a resource aborts its in-flight load when its injection context
    // dies, so navigating away mid-save would cancel the write with the server state unknown.
    try {
      const command: CompleteSaleDocumentCommand = {
        vaultId: this.draft.vaultId()!,
```

şununla değiştir:

```ts
    // A plain await, not a resource: a resource aborts its in-flight load when its injection context
    // dies, so navigating away mid-save would cancel the write with the server state unknown.
    try {
      // The rate snapshot this fiş is sealed on, opened as it is sent — the server refuses a fiş that
      // names none. Inside the `try`, so an open that fails leaves the basket as it was and the
      // button usable again; the interceptor has already said why.
      const rateLock = await lastValueFrom(this.valuations.openRateLock());

      const command: CompleteSaleDocumentCommand = {
        vaultId: this.draft.vaultId()!,
```

Aynı nesnenin sonunda şunu (1404-1408):

```ts
        enteredPureGoldRates:
          this.enteredPureGoldRate() === null
            ? null
            : [{ currency: this.draft.currency(), rate: this.enteredPureGoldRate()! }],
      };
```

şununla değiştir:

```ts
        enteredPureGoldRates:
          this.enteredPureGoldRate() === null
            ? null
            : [{ currency: this.draft.currency(), rate: this.enteredPureGoldRate()! }],
        // An id, never a rate: the figures are the server's own copy.
        rateLockId: rateLock.id,
      };
```

`this.valuations` zaten enjekte (`pos-screen.ts:275`); `catch` bloğuna dokunulmaz: açılış başarısız olursa
`isCompleting` orada kapanır, hata kodu tanınmadığı için başka dal çalışmaz.

`quick-sale-dialog.ts`, import'larda şunu (21-23):

```ts
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
```

şununla değiştir:

```ts
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
```

Şunu (99-101):

```ts
  private readonly sales = inject(SalesService);
  private readonly products = inject(ProductsService);
  private readonly vaultsApi = inject(VaultsService);
```

şununla değiştir:

```ts
  private readonly sales = inject(SalesService);
  private readonly products = inject(ProductsService);
  private readonly valuations = inject(ValuationsService);
  private readonly vaultsApi = inject(VaultsService);
```

`send()` içinde şunu (240-285):

```ts
    // Non-null: the sell button is disabled without a drawer, and `submit()` touches the tree
    // before it reads the price's validity.
    const vaultId = this.vaultId()!;
    const price = this.sale().salePrice!;
    const currency = this.currency();

    const command: CompleteSaleDocumentCommand = {
      vaultId,
      customerId: this.customer()?.id ?? null,
      currency,
      currentAccountUnit: null,
      occurredAt: null,
      notes: null,
      items: [
        {
          productId: this.productId(),
          kind: null,
          currency: null,
          purity: null,
          goldCoinId: null,
          quantity: 1,
          basis: 'PerUnit',
          price,
          description: null,
        },
      ],
      tenders: [
        {
          tenderKind: 'Cash',
          currency,
          purity: null,
          goldCoinId: null,
          quantity: price,
          basis: 'PerUnit',
          price: 1,
          card: null,
          settlementVaultId: null,
          description: null,
        },
      ],
      acceptLoss,
    };

    if (acceptLoss) this.resending.set(true);

    let losses: BelowCostLine[] | null = null;
```

şununla değiştir:

```ts
    // Non-null: the sell button is disabled without a drawer, and `submit()` touches the tree
    // before it reads the price's validity.
    const vaultId = this.vaultId()!;
    const price = this.sale().salePrice!;
    const currency = this.currency();

    if (acceptLoss) this.resending.set(true);

    // The rate snapshot this fiş is sealed on, opened as it is sent — the server refuses a fiş that
    // names none.
    let rateLockId: string;
    try {
      rateLockId = (await lastValueFrom(this.valuations.openRateLock())).id;
    } catch {
      // Reported by the interceptor. Empty rather than an error on the form, for `submitToApi`'s own
      // reason: an error would leave the form invalid and the next press of "Nakit Sat" dead.
      this.resending.set(false);
      return [];
    }

    const command: CompleteSaleDocumentCommand = {
      vaultId,
      customerId: this.customer()?.id ?? null,
      currency,
      currentAccountUnit: null,
      occurredAt: null,
      notes: null,
      items: [
        {
          productId: this.productId(),
          kind: null,
          currency: null,
          purity: null,
          goldCoinId: null,
          quantity: 1,
          basis: 'PerUnit',
          price,
          description: null,
        },
      ],
      tenders: [
        {
          tenderKind: 'Cash',
          currency,
          purity: null,
          goldCoinId: null,
          quantity: price,
          basis: 'PerUnit',
          price: 1,
          card: null,
          settlementVaultId: null,
          description: null,
        },
      ],
      acceptLoss,
      // An id, never a rate: the figures are the server's own copy.
      rateLockId,
    };

    let losses: BelowCostLine[] | null = null;
```

`resending` artık kilit açılmadan önce kuruluyor: zarar onayı açıkken yeniden gönderim sırasında dört çıkış da
kilit açılırken kilitli kalsın.

`ai-studio.ts:285`, şunu:

```ts
    stream: ({ params }) => this.productsClient.getProductById(params, suppressErrors()),
```

şununla değiştir:

```ts
    stream: ({ params }) => this.productsClient.getProductById(params, undefined, suppressErrors()),
```

- [ ] **Step 4: Geçtiğini gör**

```powershell
cd src/angular
npx ng test --watch=false
npm run lint
npx ng build --output-path <scratch>/ngbuild
```

Beklenen: testler yeşil (sayı Görev 6 öncesiyle aynı; bu görev test eklemez), lint'te yeni uyarı yok, derleme
başarılı.

- [ ] **Step 5: Commit**

Üretilen istemci bu commit'e girer (Görev 6 Step 8). Kullanıcının `product-form-dialog` dosyaları girmez.

```bash
git add src/angular/src/app/core/api src/angular/src/app/features/pos/pos-screen/pos-screen.ts src/angular/src/app/features/products/quick-sale-dialog/quick-sale-dialog.ts src/angular/src/app/features/ai-studio/ai-studio.ts
git commit -m "feat(sales): the till opens a rate lock as it completes a fiş, on the regenerated client" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev F1: Kilit sepetin: tutma kuralları ve `SaleDraft`

Bir kur kilidini tutmanın kuralı tek yerde yazılır (`RateLockHolder`): kasa sepeti ve hızlı satış dialogu
aynı kuralı kullanır, bu yüzden `shared/pricing/` altındadır (iki özellik tüketiyor). `SaleDraft` bir tane
tutar ve iki kuralı kendisi söyler: boş sepette her fiyatlama eylemi yeni kilit, dolu sepette mevcut kilit.
Bu görevden sonra davranış değişmez: `complete()` hâlâ F0'daki gibi kendi kilidini açar.

**Files:**
- Create: `src/angular/src/app/shared/pricing/rate-lock.ts`
- Create: `src/angular/src/app/shared/pricing/rate-lock.spec.ts`
- Modify: `src/angular/src/app/features/pos/shared/sale-draft.ts:9-25, 159-177, 252-254, 606-619`
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.ts:2-16, 293-310, 552`
- Test: `src/angular/src/app/features/pos/shared/sale-draft.spec.ts:1-9, 206-207, 285-286, 371, 462, 853, 972, 1108, 1233` ve dosya sonu

**Interfaces:**
- Consumes: `RateLockDto` (`@core/api/models`), `apiProblem` (`@core/interceptors/error/http-utils`).
- Produces (`@shared/pricing/rate-lock`):
  - `const RATE_LOCK_EXPIRED = 'RateLock.Expired'`, `const RATE_LOCK_MARGIN_MS = 5_000`
  - `interface HeldRateLock { readonly id: string; readonly deadline: number }`
  - `heldLockOf(lock: RateLockDto, receivedAt: number): HeldRateLock`
  - `class RateLockLapsed extends Error`
  - `isRateLockExpired(error: unknown): boolean`
  - `class RateLockHolder { constructor(open: () => Promise<RateLockDto>); readonly id: Signal<string | null>; readonly deadline: Signal<number | null>; readonly expired: Signal<boolean>; readonly liveId: Signal<string | null>; ensure(): Promise<string>; renew(): Promise<string>; refuse(id: string): void; release(): void }`
  - `reportingRefusal<T>(refuse: (id: string) => void, id: string | null | undefined): MonoTypeOperatorFunction<T>`
  - `recordLapse(lock: RateLockHolder, id: string | null, error: unknown): boolean`
- Produces (`SaleDraft`):
  - `constructor(currency: Signal<DisplayCurrency>, vaults: () => readonly VaultSummaryDto[], openRateLock: () => Promise<RateLockDto>, remembered?: () => number | null)`
  - `readonly rateLock: RateLockHolder`
  - `lockForPricing(): Promise<string>`
  - `readonly rateStale: Signal<boolean>`

- [ ] **Step 1: Failing spec'i yaz**

`src/angular/src/app/shared/pricing/rate-lock.spec.ts`:

```ts
import { HttpErrorResponse } from '@angular/common/http';
import type { RateLockDto } from '@core/api/models';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  heldLockOf,
  isRateLockExpired,
  RATE_LOCK_EXPIRED,
  RateLockHolder,
  RateLockLapsed,
  recordLapse,
} from './rate-lock';

/** Ten minutes, as the server grants them. */
const LIFETIME_SECONDS = 600;

/** How long the holder itself counts: the lifetime, less the margin it keeps from the server. */
const HELD_FOR_MS = LIFETIME_SECONDS * 1_000 - 5_000;

const NOW = new Date('2026-10-03T09:00:00Z');

/** `expiresAt` an hour in the past on purpose: nothing on this side may read it. */
function lock(id: string): RateLockDto {
  return { id, expiresAt: '2026-10-03T08:00:00Z', lifetimeSeconds: LIFETIME_SECONDS };
}

/** A server that hands out lock-1, lock-2, … and counts how often it is asked. */
function server() {
  let opened = 0;

  return vi.fn(async (): Promise<RateLockDto> => lock(`lock-${++opened}`));
}

/** A server that answers each ask in turn — an answer, a failure, or one held back by the test. */
function scripted(...answers: (() => Promise<RateLockDto>)[]) {
  return vi.fn(() => answers.shift()!());
}

const refusal = (code: string, status = 409) => new HttpErrorResponse({ status, error: { code } });

describe('heldLockOf', () => {
  it('counts the lifetime on this device, five seconds short of the server', () => {
    const received = NOW.getTime();

    expect(heldLockOf(lock('a'), received)).toEqual({ id: 'a', deadline: received + HELD_FOR_MS });
  });

  it('never reads the server clock: a phone an hour out still gets its ten minutes', () => {
    // `expiresAt` says the lock ended an hour before it was received.
    expect(heldLockOf(lock('a'), NOW.getTime()).deadline).toBeGreaterThan(NOW.getTime());
  });
});

describe('isRateLockExpired', () => {
  it('knows the server refusing a lock, and this side lapsing one', () => {
    expect(isRateLockExpired(refusal(RATE_LOCK_EXPIRED))).toBe(true);
    expect(isRateLockExpired(new RateLockLapsed())).toBe(true);
  });

  it('leaves every other failure alone', () => {
    // A 409 is also "kasada bu kadar yok" and "başka biri önce davrandı".
    expect(isRateLockExpired(refusal('Vault.InsufficientQuantity'))).toBe(false);
    expect(isRateLockExpired(refusal('Products.NotFound', 404))).toBe(false);
    expect(isRateLockExpired(new Error('offline'))).toBe(false);
    expect(isRateLockExpired(undefined)).toBe(false);
  });
});

describe('RateLockHolder', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(NOW);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('opens a lock when it holds none, and then keeps it', async () => {
    const open = server();
    const holder = new RateLockHolder(open);

    expect(await holder.ensure()).toBe('lock-1');
    expect(await holder.ensure()).toBe('lock-1');

    expect(open).toHaveBeenCalledTimes(1);
    expect(holder.liveId()).toBe('lock-1');
    expect(holder.deadline()).toBe(NOW.getTime() + HELD_FOR_MS);
  });

  it('shares one open between everyone who asks while it is in flight', async () => {
    let land!: (answer: RateLockDto) => void;
    const open = scripted(() => new Promise((resolve) => (land = resolve)));
    const holder = new RateLockHolder(open);

    // Two pricing actions a moment apart — a tray opening while a piece is being scanned.
    const first = holder.ensure();
    const second = holder.renew();
    land(lock('lock-1'));

    expect(await first).toBe('lock-1');
    expect(await second).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('takes a new lock on renew, and prices nothing on the old one meanwhile', async () => {
    let land!: (answer: RateLockDto) => void;
    const open = scripted(
      async () => lock('lock-1'),
      () => new Promise((resolve) => (land = resolve)),
    );
    const holder = new RateLockHolder(open);
    await holder.ensure();

    const renewing = holder.renew();

    // A price read on lock-1 now could enter a basket that is about to be on lock-2.
    expect(holder.liveId()).toBeNull();
    // The read-out goes on showing what the basket was priced at until the new one is here.
    expect(holder.id()).toBe('lock-1');

    land(lock('lock-2'));

    expect(await renewing).toBe('lock-2');
    expect(holder.liveId()).toBe('lock-2');
  });

  it('lapses at its own deadline, and asks the server nothing', async () => {
    const open = server();
    const holder = new RateLockHolder(open);
    await holder.ensure();

    vi.advanceTimersByTime(HELD_FOR_MS - 1);
    expect(holder.expired()).toBe(false);

    vi.advanceTimersByTime(1);

    expect(holder.expired()).toBe(true);
    expect(holder.liveId()).toBeNull();
    // Still held: the basket was priced on it, and its rate read-out stays on it.
    expect(holder.id()).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('refuses to hand out a lapsed lock, and does not quietly open another', async () => {
    const open = server();
    const holder = new RateLockHolder(open);
    await holder.ensure();
    vi.advanceTimersByTime(HELD_FOR_MS);

    await expect(holder.ensure()).rejects.toBeInstanceOf(RateLockLapsed);
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('asks the clock as well as the timer', async () => {
    // A tab the browser put to sleep: the clock moved on and the timer never ran.
    const open = server();
    const holder = new RateLockHolder(open);
    await holder.ensure();

    vi.setSystemTime(NOW.getTime() + HELD_FOR_MS);

    await expect(holder.ensure()).rejects.toBeInstanceOf(RateLockLapsed);
    expect(holder.expired()).toBe(true);
  });

  it('lapses the lock the server refused, and no other', async () => {
    const holder = new RateLockHolder(server());
    await holder.ensure();

    // A late answer about a lock this basket has already left behind.
    holder.refuse('lock-0');
    expect(holder.expired()).toBe(false);

    holder.refuse('lock-1');
    expect(holder.expired()).toBe(true);
  });

  it('is live again once a lapsed lock is renewed', async () => {
    const holder = new RateLockHolder(server());
    await holder.ensure();
    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(await holder.renew()).toBe('lock-2');

    expect(holder.expired()).toBe(false);
    expect(holder.liveId()).toBe('lock-2');
  });

  it('keeps what it held when a renewal fails — a lapsed lock stays lapsed', async () => {
    const open = scripted(
      async () => lock('lock-1'),
      () => Promise.reject(new Error('offline')),
    );
    const holder = new RateLockHolder(open);
    await holder.ensure();
    vi.advanceTimersByTime(HELD_FOR_MS);

    await expect(holder.renew()).rejects.toThrow('offline');

    // Dropped instead, the basket would look as if it had never been priced, and a fiş could be
    // sealed on a fresh lock without its prices ever being read again.
    expect(holder.id()).toBe('lock-1');
    expect(holder.expired()).toBe(true);
  });

  it('opens again after a first open that failed', async () => {
    const open = scripted(
      () => Promise.reject(new Error('offline')),
      async () => lock('lock-1'),
    );
    const holder = new RateLockHolder(open);

    await expect(holder.ensure()).rejects.toThrow('offline');

    expect(await holder.ensure()).toBe('lock-1');
  });

  it('forgets everything on release, the timer included', async () => {
    const holder = new RateLockHolder(server());
    await holder.ensure();

    holder.release();
    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(holder.id()).toBeNull();
    expect(holder.expired()).toBe(false);
  });

  it('does not hold a lock that lands after it was released', async () => {
    let land!: (answer: RateLockDto) => void;
    const holder = new RateLockHolder(scripted(() => new Promise((resolve) => (land = resolve))));

    const opening = holder.ensure();
    // The fiş was completed, or the screen left, while the answer was on its way.
    holder.release();
    land(lock('lock-1'));
    await opening;

    expect(holder.id()).toBeNull();
  });
});

describe('recordLapse', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('marks the lock the server refused, and says the failure was a lapse', async () => {
    const holder = new RateLockHolder(server());
    const id = await holder.ensure();

    expect(recordLapse(holder, id, refusal(RATE_LOCK_EXPIRED))).toBe(true);
    expect(holder.expired()).toBe(true);
  });

  it('says so for a lapse found on this side, where there is no id to mark', () => {
    const holder = new RateLockHolder(server());

    expect(recordLapse(holder, null, new RateLockLapsed())).toBe(true);
  });

  it('touches nothing for any other failure', async () => {
    const holder = new RateLockHolder(server());
    const id = await holder.ensure();

    expect(recordLapse(holder, id, refusal('Vault.InsufficientQuantity'))).toBe(false);
    expect(holder.expired()).toBe(false);
  });
});
```

`sale-draft.spec.ts`, dosyanın başında şunu (1-9):

```ts
import {
  TenderKind,
  ValuableKind,
  type DisplayCurrency,
  type VaultSummaryDto,
} from '@core/api/models';
import { signal } from '@angular/core';
import { kindIcon, type ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
```

şununla değiştir:

```ts
import { HttpErrorResponse } from '@angular/common/http';
import {
  TenderKind,
  ValuableKind,
  type DisplayCurrency,
  type RateLockDto,
  type VaultSummaryDto,
} from '@core/api/models';
import { signal } from '@angular/core';
import { RateLockLapsed, recordLapse } from '@shared/pricing/rate-lock';
import { kindIcon, type ValuableRef } from '@shared/valuables/valuable';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
```

`from './sale-draft';` satırının (24) hemen altına ekle:

```ts

/**
 * For the baskets below that price nothing: lines, drawers and kinds. A basket that did ask would
 * fail loudly here rather than run on a lock nobody meant it to have.
 */
const noLock = (): Promise<RateLockDto> => Promise.reject(new Error('this spec opens no rate lock'));
```

Mevcut sepet kurucularını yeni imzaya çevir. Şunu (206-207):

```ts
  const draftOver = (vaults: () => VaultSummaryDto[]) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), vaults);
```

şununla:

```ts
  const draftOver = (vaults: () => VaultSummaryDto[]) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), vaults, noLock);
```

Şunu (285-286):

```ts
  const draftOver = (vaults: () => VaultSummaryDto[], remembered: number | null = null) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), vaults, () => remembered);
```

şununla:

```ts
  const draftOver = (vaults: () => VaultSummaryDto[], remembered: number | null = null) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), vaults, noLock, () => remembered);
```

Ve altı yerde harfi harfine aynı olan şu satırı (371, 462, 853, 972, 1108, 1233):

```ts
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => []);
```

altısında da şununla:

```ts
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);
```

Dosyanın sonuna ekle:

```ts

/**
 * The basket's rate lock: one snapshot of the rates for everything priced into one fiş.
 *
 * <p>Prod fiş 2026-00001 was priced when the ring was scanned and sealed when "Tamamla" was tapped;
 * the rate had moved by 1,29 ₺ in between and a 0%-margin sale reported a loss. What is pinned here
 * is which lock a pricing action runs on, because that is the whole of the fix on this side.</p>
 */
describe('SaleDraft rate lock', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  /** The holder's own count: ten minutes, less its five-second margin. */
  const HELD_FOR_MS = 595_000;

  /** A server handing out lock-1, lock-2, … for ten minutes each. */
  const server = () => {
    let opened = 0;

    return vi.fn(
      async (): Promise<RateLockDto> => ({
        id: `lock-${++opened}`,
        expiresAt: '2026-10-03T09:10:00Z',
        lifetimeSeconds: 600,
      }),
    );
  };

  const draftOn = (open: () => Promise<RateLockDto>) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], open);

  const ring: DraftItem = {
    productId: 7,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    price: 21_233.14,
    labelPrice: 21_233.14,
    productKind: 'Gold',
    description: null,
    label: 'YZK-00007',
  };

  it('opens a lock for the first pricing action of an empty basket', async () => {
    const basket = draftOn(server());

    expect(await basket.lockForPricing()).toBe('lock-1');
    expect(basket.rateLock.liveId()).toBe('lock-1');
  });

  it('opens a new one for every pricing action while the basket stays empty', async () => {
    // A dialog opened and closed again; minutes later a piece is scanned. Nothing was priced on the
    // first lock, so the next customer is not priced at a rate from minutes ago.
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();

    expect(await basket.lockForPricing()).toBe('lock-2');
    expect(open).toHaveBeenCalledTimes(2);
  });

  it('puts two pricing actions that overlap on one lock', async () => {
    const open = server();
    const basket = draftOn(open);

    const [first, second] = await Promise.all([basket.lockForPricing(), basket.lockForPricing()]);

    expect(first).toBe('lock-1');
    expect(second).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('keeps its lock once a line is in the basket', async () => {
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();
    basket.addItem(ring);

    // The second piece, twenty seconds later: the same snapshot, whatever the market did since.
    expect(await basket.lockForPricing()).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('is stale once the lock lapses under a line, and prices nothing more on it', async () => {
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();
    basket.addItem(ring);

    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(basket.rateStale()).toBe(true);
    // Not a new lock: the ring was priced on the old one, and only a renewal may re-read it.
    await expect(basket.lockForPricing()).rejects.toBeInstanceOf(RateLockLapsed);
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('is never stale while it is empty, and simply takes the next lock', async () => {
    const basket = draftOn(server());
    await basket.lockForPricing();

    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(basket.rateStale()).toBe(false);
    expect(await basket.lockForPricing()).toBe('lock-2');
  });

  it('is stale when the server refuses its lock, with every line where it was', async () => {
    // The server restarted and forgot the lock, or its ten minutes ran out while "Tamamla" was on
    // its way. The basket is the seller's work; none of it may be lost to that.
    const basket = draftOn(server());
    const id = await basket.lockForPricing();
    basket.addItem(ring);

    const refused = new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } });

    expect(recordLapse(basket.rateLock, id, refused)).toBe(true);
    expect(basket.rateStale()).toBe(true);
    expect(basket.items()).toEqual([ring]);
  });

  it('forgets the lock with the rest of the basket', async () => {
    const basket = draftOn(server());
    await basket.lockForPricing();
    basket.addItem(ring);

    basket.reset();

    expect(basket.rateLock.id()).toBeNull();
    expect(basket.rateStale()).toBe(false);
  });
});
```

- [ ] **Step 2: Kırıldığını gör**

```powershell
cd src/angular
npx ng test --watch=false --include=src/app/shared/pricing --include=src/app/features/pos/shared
```

Beklenen: derleme hatası: `Cannot find module './rate-lock'`, `Cannot find module '@shared/pricing/rate-lock'`
ve `SaleDraft` kurucusunda `Expected 2-3 arguments, but got …` / `Property 'rateLock' does not exist`.

- [ ] **Step 3: Uygula**

`src/angular/src/app/shared/pricing/rate-lock.ts`:

```ts
import { computed, signal } from '@angular/core';
import type { RateLockDto } from '@core/api/models';
import { apiProblem } from '@core/interceptors/error/http-utils';
import type { MonoTypeOperatorFunction } from 'rxjs';
import { tap } from 'rxjs/operators';

/**
 * The code a priced call is refused with — 409 — when the lock it names is unknown to the server or
 * past its time there. `RateLockErrors.Expired`.
 *
 * <p>Unknown and lapsed are one answer on purpose: the locks live in the server's memory, so a
 * restart forgets every open one, and to a basket that is the same thing as running out of time —
 * renew, and carry on.</p>
 */
export const RATE_LOCK_EXPIRED = 'RateLock.Expired';

/**
 * How much sooner than the server this side calls a lock lapsed.
 *
 * <p>The deadline is counted from the moment the answer <i>arrived</i>, which is later than the
 * moment the server started its own count by however long the answer took to travel. Five seconds
 * is that journey with room to spare: a fiş sent in the lock's last second would otherwise be
 * refused by a server whose count ran out first.</p>
 */
export const RATE_LOCK_MARGIN_MS = 5_000;

/** A lock as this device holds it: the id it sends, and the moment it stops sending it. */
export interface HeldRateLock {
  readonly id: string;
  /** Milliseconds on this device's own clock — `Date.now()` — never the server's. */
  readonly deadline: number;
}

/**
 * Turns the server's answer into a lock held here.
 *
 * <p><b>`lifetimeSeconds`, never `expiresAt`.</b> A phone's clock is wrong by minutes more often
 * than anyone checks, and comparing the server's timestamp against it would end a lock early on one
 * counter and never on the next. A duration measured on one clock needs no agreement between
 * two.</p>
 */
export function heldLockOf(lock: RateLockDto, receivedAt: number): HeldRateLock {
  return {
    id: lock.id,
    deadline: receivedAt + lock.lifetimeSeconds * 1_000 - RATE_LOCK_MARGIN_MS,
  };
}

/**
 * Raised here, without asking the server, when a held lock is past its deadline.
 *
 * <p>An error rather than a null, so that both ways a lock ends — this side's clock and the server's
 * refusal — land in one `catch` and are recognised by one predicate, {@link isRateLockExpired}.</p>
 */
export class RateLockLapsed extends Error {
  constructor() {
    super('The rate lock has lapsed');
    this.name = 'RateLockLapsed';
  }
}

/** Whether this failure is a rate lock running out — on this device's clock or on the server's. */
export function isRateLockExpired(error: unknown): boolean {
  return error instanceof RateLockLapsed || apiProblem(error)?.code === RATE_LOCK_EXPIRED;
}

/**
 * One rate lock, held for as long as what was priced on it is still on screen.
 *
 * <p><b>Why a lock at all.</b> A price is worked out from the gold rate of one moment and a fiş is
 * sealed at the rate of another; a few seconds of market between the two is a profit or a loss
 * nobody made. The server keeps the snapshot a price was read from under an id for ten minutes, and
 * everything priced or sealed with that id reads the same snapshot. This side never holds a rate —
 * only the id, and how long it is good for.</p>
 *
 * <p><b>A plain class, not a service.</b> A lock belongs to one basket: the till's `SaleDraft` owns
 * one, the product screen's quick sale another. Whoever owns it calls {@link release} when the
 * basket goes.</p>
 *
 * <p><b>Nothing here asks the server on a clock.</b> The timer flips {@link expired} and that is
 * all. A lapsed lock is renewed when somebody taps — a tab left open overnight asks for nothing.</p>
 */
export class RateLockHolder {
  readonly #held = signal<HeldRateLock | null>(null);
  readonly #lapsed = signal(false);
  readonly #opening = signal(false);

  /** The open in flight, shared by everyone who asks while it is. */
  #pending: Promise<string> | null = null;
  #timer: ReturnType<typeof setTimeout> | undefined;
  /** Moved by {@link release}: an answer that lands after it belongs to a basket that is gone. */
  #epoch = 0;

  /** @param open Asks the server for a new lock — `ValuationsService.openRateLock`, awaited. */
  constructor(private readonly open: () => Promise<RateLockDto>) {}

  /**
   * The lock held, live or lapsed, or null while there is none.
   *
   * <p>What a read-out of the basket's own rate is asked on. It does not change when the lock
   * lapses: the basket was still priced on it, and swapping the figure at that instant would be a
   * request made by a clock.</p>
   */
  readonly id = computed(() => this.#held()?.id ?? null);

  /** When the held lock stops being sent, on this device's clock — what a countdown counts to. */
  readonly deadline = computed(() => this.#held()?.deadline ?? null);

  /** A lock is held and its time is up — by this device's count, or because the server said so. */
  readonly expired = computed(() => this.#held() !== null && this.#lapsed());

  /**
   * The id a pricing request may carry right now, or null: none held, the held one lapsed, or a new
   * one on its way.
   *
   * <p><b>Null while a new one is opening, even over a lock that is still good.</b> A price read on
   * the old one in that moment could enter a basket that is about to be on the new one, which is the
   * mismatch the lock exists to end.</p>
   */
  readonly liveId = computed(() => (this.#opening() || this.#lapsed() ? null : this.id()));

  /**
   * The held lock while it is live, or a new one when none is held.
   *
   * <p>Rejects with {@link RateLockLapsed} when the held one is past its time. It does not open
   * another by itself: whatever was priced on the old one has to be read again first, and that is
   * the owner's to do — see {@link renew}.</p>
   */
  ensure(): Promise<string> {
    if (this.#pending !== null) return this.#pending;

    const held = this.#held();
    if (held === null) return this.renew();

    // The clock as well as the timer: a tab the browser put to sleep may not have run it yet.
    if (this.#lapsed() || Date.now() >= held.deadline) {
      this.#lapse();
      return Promise.reject(new RateLockLapsed());
    }

    return Promise.resolve(held.id);
  }

  /**
   * Opens a new lock in place of whatever is held.
   *
   * <p><b>One open at a time.</b> Whoever asks while one is in flight is handed that one — two
   * pricing actions a moment apart end up on one lock instead of each opening its own.</p>
   *
   * <p><b>What is held stays held until the new one is here.</b> If the open fails, a lapsed lock is
   * still a lapsed lock: dropped instead, the basket would look as if it had never been priced, and a
   * fiş could be sealed on a fresh lock without its prices ever being read again.</p>
   */
  renew(): Promise<string> {
    if (this.#pending !== null) return this.#pending;

    const epoch = this.#epoch;
    this.#opening.set(true);

    const pending = this.open()
      .then((lock) => {
        if (epoch === this.#epoch) this.#hold(heldLockOf(lock, Date.now()));

        return lock.id;
      })
      .finally(() => {
        if (this.#pending === pending) {
          this.#pending = null;
          this.#opening.set(false);
        }
      });

    this.#pending = pending;
    return pending;
  }

  /**
   * The server no longer knows this lock.
   *
   * <p>By id, because an answer can arrive late: a refusal of a lock the basket has already left
   * behind must not end the one it has taken since.</p>
   */
  refuse(id: string): void {
    if (this.#held()?.id === id) this.#lapse();
  }

  /** Forgets the lock — the basket it belonged to is gone. */
  release(): void {
    this.#epoch++;
    this.#pending = null;
    this.#opening.set(false);
    this.#drop();
  }

  #hold(lock: HeldRateLock): void {
    clearTimeout(this.#timer);
    this.#held.set(lock);
    this.#lapsed.set(false);
    // Flips what the screen shows and nothing else — see the class note.
    this.#timer = setTimeout(() => this.#lapsed.set(true), Math.max(0, lock.deadline - Date.now()));
  }

  #lapse(): void {
    clearTimeout(this.#timer);
    this.#lapsed.set(true);
  }

  #drop(): void {
    clearTimeout(this.#timer);
    this.#held.set(null);
    this.#lapsed.set(false);
  }
}

/**
 * Tells `refuse` when a priced request fails because the server no longer knows the lock it was
 * asked on, and lets the failure through untouched.
 *
 * <p>For the requests a resource makes — a quote, the board, the rate read-out — whose failure
 * nobody is awaiting. `id` is the one the request carried, so a late answer names the right lock.</p>
 */
export function reportingRefusal<T>(
  refuse: (id: string) => void,
  id: string | null | undefined,
): MonoTypeOperatorFunction<T> {
  return tap({
    error: (error: unknown) => {
      if (id != null && isRateLockExpired(error)) refuse(id);
    },
  });
}

/**
 * Whether an awaited call failed because its rate lock ran out — and, when it was the server that
 * said so, marks `lock` lapsed.
 *
 * <p>`id` is the lock the call carried, or null when it never got as far as carrying one: the lapse
 * was found on this side, and the holder has already marked itself.</p>
 */
export function recordLapse(lock: RateLockHolder, id: string | null, error: unknown): boolean {
  if (!isRateLockExpired(error)) return false;

  if (id !== null) lock.refuse(id);
  return true;
}
```

`sale-draft.ts`, import'larda şunu (9-25):

```ts
import type {
  CommissionBearer,
  CounterpartyOptionDto,
  DisplayCurrency,
  PriceBasis,
  SaleItemInput,
  SaleKind,
  SaleTenderInput,
  SettlementUnit,
  TenderKind,
  ValuableKind,
  VaultSummaryDto,
} from '@core/api/models';
import type { ScanSource } from '@core/scanning';
import { fineUnitOf } from '@shared/legs/leg-rows';
import { roundAwayFromZero, UNIT_PRICE_DECIMALS } from '@shared/money';
import { defaultDrawerId } from '@shared/valuables/default-drawer';
```

şununla değiştir:

```ts
import type {
  CommissionBearer,
  CounterpartyOptionDto,
  DisplayCurrency,
  PriceBasis,
  RateLockDto,
  SaleItemInput,
  SaleKind,
  SaleTenderInput,
  SettlementUnit,
  TenderKind,
  ValuableKind,
  VaultSummaryDto,
} from '@core/api/models';
import type { ScanSource } from '@core/scanning';
import { fineUnitOf } from '@shared/legs/leg-rows';
import { roundAwayFromZero, UNIT_PRICE_DECIMALS } from '@shared/money';
import { RateLockHolder } from '@shared/pricing/rate-lock';
import { defaultDrawerId } from '@shared/valuables/default-drawer';
```

Kurucuyu, şunu (159-177):

```ts
  /**
   * @param remembered The drawer this person last sold from on this device — the start for an admin
   *   whose list has no single kasa. See {@link defaultDrawerId}.
   */
  constructor(
    currency: Signal<DisplayCurrency>,
    private readonly vaults: () => readonly VaultSummaryDto[],
    private readonly remembered: () => number | null = () => null,
  ) {
    this.currency = currency;

    this.vaultId = linkedSignal<readonly VaultSummaryDto[], number | null>({
      source: vaults,
      computation: (list, previous) =>
        previous?.value != null && list.some((v) => v.id === previous.value)
          ? previous.value
          : defaultDrawerId(list, remembered()),
    });
  }
```

şununla değiştir:

```ts
  /**
   * The rate snapshot this basket is priced on, and the one its fiş will be sealed on.
   *
   * <p><b>The basket's, not the screen's.</b> Every price in a basket has to come off one snapshot,
   * or the fiş's own rate stops reproducing its prices: a ring priced when it was scanned and sealed
   * when "Tamamla" was tapped differed by a few seconds of market, and a 0%-margin sale reported
   * that as a loss. So the lock lives where the lines live, and is forgotten when they are
   * ({@link reset}).</p>
   *
   * <p>Only its id is ever sent. The figures are the server's own copy.</p>
   */
  readonly rateLock: RateLockHolder;

  /**
   * @param openRateLock Asks the server for a new rate lock. Handed in rather than injected: the
   *   basket is a plain object the screen builds, and a spec hands it a server of its own.
   * @param remembered The drawer this person last sold from on this device — the start for an admin
   *   whose list has no single kasa. See {@link defaultDrawerId}.
   */
  constructor(
    currency: Signal<DisplayCurrency>,
    private readonly vaults: () => readonly VaultSummaryDto[],
    openRateLock: () => Promise<RateLockDto>,
    private readonly remembered: () => number | null = () => null,
  ) {
    this.currency = currency;
    this.rateLock = new RateLockHolder(openRateLock);

    this.vaultId = linkedSignal<readonly VaultSummaryDto[], number | null>({
      source: vaults,
      computation: (list, previous) =>
        previous?.value != null && list.some((v) => v.id === previous.value)
          ? previous.value
          : defaultDrawerId(list, remembered()),
    });
  }
```

Şunu (254):

```ts
  readonly isEmpty = computed(() => this.items().length === 0 && this.tenders().length === 0);
```

şununla değiştir:

```ts
  readonly isEmpty = computed(() => this.items().length === 0 && this.tenders().length === 0);

  /**
   * The basket's lock has lapsed under lines priced on it: nothing more is priced and no fiş is
   * sealed until the seller renews the rate.
   *
   * <p>False on an empty basket whatever its lock says — there is nothing there to be stale, and its
   * next pricing action takes a new lock anyway ({@link lockForPricing}).</p>
   */
  readonly rateStale = computed(() => !this.isEmpty() && this.rateLock.expired());
```

Şunu (606-619):

```ts
  /** True when this exact product is already in the basket — one row is one physical piece. */
  hasProduct(productId: number): boolean {
    return this.items().some((line) => line.productId === productId);
  }

  /** Clears everything but the drawer, which the seller keeps working out of. */
  reset(): void {
    this.customer.set(null);
    this.residualInMetal.set(false);
    this.notes.set('');
    this.items.set([]);
    this.tenders.set([]);
  }
```

şununla değiştir:

```ts
  /** True when this exact product is already in the basket — one row is one physical piece. */
  hasProduct(productId: number): boolean {
    return this.items().some((line) => line.productId === productId);
  }

  /**
   * The lock a pricing action runs on — a code scanned, a tray of priced tiles or a line dialog
   * opening.
   *
   * <p><b>An empty basket takes a new one, every time.</b> Nothing was priced on the one it may
   * still be holding — a dialog opened and closed again, a piece that was refused — so there is no
   * reason to price the next customer at a rate from minutes ago. Two actions that overlap share one
   * open: see `RateLockHolder.renew`.</p>
   *
   * <p><b>A basket with a line in it keeps its own.</b> That is the point of the lock. When that one
   * has lapsed this rejects with `RateLockLapsed` rather than quietly opening another: the lines
   * already here were priced on the old one, and only a renewal — which reads them again — may move
   * the basket to a new rate.</p>
   */
  lockForPricing(): Promise<string> {
    return this.isEmpty() ? this.rateLock.renew() : this.rateLock.ensure();
  }

  /** Clears everything but the drawer, which the seller keeps working out of. */
  reset(): void {
    this.customer.set(null);
    this.residualInMetal.set(false);
    this.notes.set('');
    this.items.set([]);
    this.tenders.set([]);
    this.rateLock.release();
  }
```

`pos-screen.ts`, `@angular/core` import'unda şunu (2-16):

```ts
import {
  afterRenderEffect,
  Component,
  computed,
  DOCUMENT,
  effect,
```

şununla değiştir:

```ts
import {
  afterRenderEffect,
  Component,
  computed,
  DestroyRef,
  DOCUMENT,
  effect,
```

Şunu (293-310):

```ts
  /**
   * The basket, denominated in the shop's own money.
   *
   * <p>`preferredCurrency` is passed in rather than defaulted inside {@link SaleDraft}, which is what
   * it used to be: a `signal('TRY')` nothing ever wrote to. Every fiş a USD or EUR shop completed was
   * therefore written to the ledger as lira — `CompleteSaleDocumentCommand.currency` is read straight
   * off this — while the summary screen printed those same figures under a dollar sign.</p>
   *
   * <p>The vault list is passed as a closure rather than `this.vaults` itself: `vaults` is declared
   * further down this class, so reading the field directly here — before its own initializer has
   * run — would capture `undefined`. The closure defers that read until {@link SaleDraft.vaultId}'s
   * `linkedSignal` actually evaluates it, by which point every field is set.</p>
   */
  protected readonly draft = new SaleDraft(
    inject(LookupData).preferredCurrency,
    () => this.vaults(),
    this.rememberedDrawer.id,
  );
```

şununla değiştir:

```ts
  /**
   * The basket, denominated in the shop's own money.
   *
   * <p>`preferredCurrency` is passed in rather than defaulted inside {@link SaleDraft}, which is what
   * it used to be: a `signal('TRY')` nothing ever wrote to. Every fiş a USD or EUR shop completed was
   * therefore written to the ledger as lira — `CompleteSaleDocumentCommand.currency` is read straight
   * off this — while the summary screen printed those same figures under a dollar sign.</p>
   *
   * <p>The vault list is passed as a closure rather than `this.vaults` itself: `vaults` is declared
   * further down this class, so reading the field directly here — before its own initializer has
   * run — would capture `undefined`. The closure defers that read until {@link SaleDraft.vaultId}'s
   * `linkedSignal` actually evaluates it, by which point every field is set.</p>
   *
   * <p>The third argument is how the basket opens its rate lock. It awaits the request rather than
   * handing back an observable: the basket shares one open between everyone who asks while it is in
   * flight, and a promise is one request however many are waiting on it.</p>
   */
  protected readonly draft = new SaleDraft(
    inject(LookupData).preferredCurrency,
    () => this.vaults(),
    () => lastValueFrom(this.valuations.openRateLock()),
    this.rememberedDrawer.id,
  );
```

Şunu (552-553):

```ts
  constructor() {
    // ResizeObserver, not a signal read per row: the bar's height depends on which of several
```

şununla değiştir:

```ts
  constructor() {
    // The basket goes with the screen, and so does its lock — the timer counting it down included.
    inject(DestroyRef).onDestroy(() => this.draft.rateLock.release());

    // ResizeObserver, not a signal read per row: the bar's height depends on which of several
```

- [ ] **Step 4: Geçtiğini gör**

```powershell
cd src/angular
npx ng test --watch=false --include=src/app/shared/pricing --include=src/app/features/pos/shared
npm run lint
npx ng build --output-path <scratch>/ngbuild
```

Beklenen: `rate-lock.spec.ts` 19 test, `sale-draft.spec.ts`'teki yeni blok 8 test, hepsi geçer; mevcut testler
yeşil; lint temiz; derleme başarılı.

- [ ] **Step 5: Commit**

```bash
git add src/angular/src/app/shared/pricing/rate-lock.ts src/angular/src/app/shared/pricing/rate-lock.spec.ts src/angular/src/app/features/pos/shared/sale-draft.ts src/angular/src/app/features/pos/shared/sale-draft.spec.ts src/angular/src/app/features/pos/pos-screen/pos-screen.ts
git commit -m "feat(pos): a basket holds one rate lock, and knows when it has lapsed" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev F2: Her fiyat sepetin kilidinden okunur; değerli ve ödeme satırı etiket taşır

Sepete giren her fiyat sepetin kilidinden sorulur: okutma (`scanProduct`), satır diyaloğunun fiyatı
(`valueValuable`), tepsinin tahtası (`getPriceBoard`) ve kur okuması (`getCounterRate`). Kilit yokken tahta ve
diyalog fiyatı hiç sorulmaz: kilitsiz okunan bir fiyat, başka bir kilitten mühürlenecek sepete giremez.

Kodun söylediği bir düzeltme: bugün satırlar diyalogdan değil tepsiden giriyor (`pos-screen.ts:139-141`,
`counter-tray.ts:126-128`); bu yüzden **tepsinin açılması da bir fiyatlama eylemidir** (bkz. "Sözleşmeye
uymayanlar" 1).

Bu görevden sonra `complete()` sepetin canlı kilidini gönderir; kilit yoksa ya da dolmuşsa F0'daki gibi kendi
kilidini açar. Dolmuş kilidin "Kur eskidi" durumu ve yenileme F4'te gelir; arada fiyatlama eylemi
`rate.renewFirst` uyarısıyla reddedilir. Bu commit tek başına yayınlanmaz.

**Files:**
- Modify: `src/angular/src/app/features/pos/shared/sale-draft.ts:46-86, 537-594, 792-795`
- Modify: `src/angular/src/app/features/pos/shared/valuable-quote.ts:1-13, 31-43, 93-154, 172-183`
- Create: `src/angular/src/app/features/pos/shared/valuable-quote.spec.ts`
- Modify: `src/angular/src/app/features/pos/shared/price-board.ts:1-15, 62-68, 88-114`
- Modify: `src/angular/src/app/features/pos/shared/counter-tray/counter-tray.ts:1-11, 67-72, 104-124`
- Modify: `src/angular/src/app/features/pos/item-dialog/item-dialog.ts:101-104, 215-224, 286-297`
- Modify: `src/angular/src/app/features/pos/tender-dialog/tender-dialog.ts:168-171, 347-356, 600-625`
- Modify: `src/angular/src/app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.ts:1-26, 123-166`
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.ts:29-40, 62-70, 693-777, 869-886, 1060-1066, 1115-1141, 1171-1189, 1379-1447`
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.html:191-203, 333-345, 648-653, 742-763`
- Modify: `src/angular/public/assets/i18n/tr-TR.json:2262`, `en-US.json:2262`, `de-DE.json:2262`
- Test: `src/angular/src/app/features/pos/shared/sale-draft.spec.ts`, `valuable-quote.spec.ts`,
  `counter-tray/counter-tray.spec.ts`, `basket-lines/basket-rows.spec.ts:40-54`,
  `pos-screen/pure-gold-rate/pure-gold-rate.spec.ts`

**Interfaces:**
- Consumes: F1'in ürettikleri; `ScanProductParams.rateLockId`, `ValueValuableParams.RateLockId`,
  `GetPriceBoardParams.RateLockId`, `GetCounterRateParams.RateLockId` (Görev 6).
- Produces:
  - `DraftTender.labelPrice: number | null`
  - `isAtLabel(line: { basis: PriceBasis; price: number; labelPrice: number | null }): boolean`
  - `valuableQuery(ref: ValuableRef, side: ValuationSide, quoteIn: DisplayCurrency, rateLockId: string): ValueValuableParams`
  - `ValuableQuoteParams.rateLockId: Signal<string | null>`, `.lockRefused: (rateLockId: string) => void`
  - `PriceBoardParams.rateLockId: Signal<string | null>`, `.lockRefused: (rateLockId: string) => void`
  - `CounterTray`: `rateLockId = input.required<string | null>()`, `opened = output<void>()`, `lockRefused = output<string>()`
  - `ItemDialog`, `TenderDialog`: `rateLockId = input.required<string | null>()`, `lockRefused = output<string>()`
  - `PureGoldRate`: `rateLockId = input<string | null>(null)`, `lockRefused = output<string>()`

- [ ] **Step 1: Failing spec'i yaz**

`sale-draft.spec.ts`: `from './sale-draft'` import listesine (10-24) `isAtLabel` ekle (`fineGramsOf`'tan sonra).

`DraftTender` artık `labelPrice` ister. `sale-draft.spec.ts`'te `bankAccountLabel` geçen **dokuz** satırın
her birinin hemen altına `labelPrice: null,` ekle (bugünkü satırlar 298, 398, 474, 797, 880, 1000, 1139, 1326,
1405; `Select-String -Path src/app/features/pos/shared/sale-draft.spec.ts -Pattern 'bankAccountLabel'` tam
dokuz satır verir). Girinti, üstündeki satırın girintisidir. Örnek, şunu (294-301):

```ts
    price: 1,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    description: null,
    label: 'Nakit',
  };
```

şununla:

```ts
    price: 1,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: 'Nakit',
  };
```

`basket-rows.spec.ts`'te şunu (47-53):

```ts
  price: 10_900,
  card: null,
  settlementVaultId: null,
  bankAccountLabel: null,
  description: null,
  label: 'Yeni Çeyrek',
  ...over,
```

şununla:

```ts
  price: 10_900,
  card: null,
  settlementVaultId: null,
  bankAccountLabel: null,
  labelPrice: null,
  description: null,
  label: 'Yeni Çeyrek',
  ...over,
```

`sale-draft.spec.ts`, `describe('SaleDraft palette entries', …)` bloğunun içine, `'steps a taken line the same
way'` testinden sonra ekle:

```ts

  it('carries the board price as the label of a line it opens, on either side', () => {
    // What a renewal reads: a line still at this figure was never argued, and may move with the rate.
    const basket = draft();

    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');
    basket.enterTender(typed(bar22, 10), 6_200, '22K Gram Altın');

    expect(basket.items()[0].labelPrice).toBe(11_250);
    expect(basket.tenders()[0].labelPrice).toBe(6_200);
  });

  it('gives money in the fiş’s own currency no label — its face is its price', () => {
    const basket = draft();

    basket.enterTender(typed(lira, 500), 1, 'TL');

    expect(basket.tenders()[0].labelPrice).toBeNull();
  });
```

Dosyanın sonuna ekle:

```ts

/**
 * Whether a line still stands at the shop's own price — the one question a rate renewal asks of it.
 * At its label it may move to the new one; argued, it is left exactly where the counter put it.
 */
describe('isAtLabel', () => {
  const line = (over: Partial<Pick<DraftItem, 'basis' | 'price' | 'labelPrice'>>) => ({
    basis: 'PerUnit' as const,
    price: 11_250,
    labelPrice: 11_250 as number | null,
    ...over,
  });

  it('is at its label while the price is the shop’s own', () => {
    expect(isAtLabel(line({}))).toBe(true);
  });

  it('is not once a kuruş has been argued off it', () => {
    expect(isAtLabel(line({ price: 11_249.99 }))).toBe(false);
  });

  it('is not when there is no label to stand at', () => {
    expect(isAtLabel(line({ labelPrice: null }))).toBe(false);
  });

  it('is never at its label as a lot — a lot price is a figure somebody agreed', () => {
    // The box means the whole line under `Lot`, so it could only match a unit price by accident.
    expect(isAtLabel(line({ basis: 'Lot' }))).toBe(false);
  });
});
```

`src/angular/src/app/features/pos/shared/valuable-quote.spec.ts`:

```ts
import type { ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import { valuableQuery } from './valuable-quote';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const scrap22: ValuableRef = { kind: 'ScrapGold', currency: null, purity: '22K', goldCoinId: null };
const dollar: ValuableRef = { kind: 'Cash', currency: 'USD', purity: null, goldCoinId: null };

/**
 * The question asked of `GET /api/Valuations` for one unit of a valuable. One function, because the
 * line dialogs ask it while a line is being built and a rate renewal asks it again for every line
 * in the basket — and the two have to get the same answer for the same valuable.
 */
describe('valuableQuery', () => {
  it('names a coin by its id and nothing else', () => {
    expect(valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-1')).toEqual({
      Kind: 'GoldCoin',
      GoldCoinId: 3,
      Quantity: 1,
      Side: 'Sell',
      QuoteIn: 'TRY',
      RateLockId: 'lock-1',
    });
  });

  it('names weighed metal by its karat, in the numeric form the query binder reads', () => {
    // "22", not "22K": query binding goes through `Enum.TryParse` — see `Karat.cs`.
    expect(valuableQuery(scrap22, 'Buy', 'TRY', 'lock-1')).toEqual({
      Kind: 'ScrapGold',
      Purity: '22',
      Quantity: 1,
      Side: 'Buy',
      QuoteIn: 'TRY',
      RateLockId: 'lock-1',
    });
  });

  it('names a banknote by its currency, priced in the fiş’s own', () => {
    expect(valuableQuery(dollar, 'Buy', 'TRY', 'lock-1')).toEqual({
      Kind: 'Cash',
      Currency: 'USD',
      Quantity: 1,
      Side: 'Buy',
      QuoteIn: 'TRY',
      RateLockId: 'lock-1',
    });
  });

  it('carries the lock it is asked on', () => {
    expect(valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-2').RateLockId).toBe('lock-2');
  });
});
```

`counter-tray.spec.ts`, import'larda şunu (1-3):

```ts
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { BoardPriceDto, GoldCoinDto, TenderKind } from '@core/api/models';
```

şununla değiştir:

```ts
import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type {
  BoardPriceDto,
  GetPriceBoardParams,
  GoldCoinDto,
  TenderKind,
} from '@core/api/models';
```

Şunu (38-39):

```ts
/** How many times the board has been asked. */
let boardAsks = 0;
```

şununla değiştir:

```ts
/** How many times the board has been asked. */
let boardAsks = 0;

/** What each ask carried, in order. */
let boardAsked: GetPriceBoardParams[] = [];
```

Şunu (55-76):

```ts
@Component({
  imports: [CounterTray],
  template: `<app-counter-tray
    [buttons]="buttons()"
    side="Buy"
    currency="TRY"
    [added]="added"
    idPrefix="test"
    [admits]="admits"
    (entered)="entries.push($event)"
    (dialogPicked)="dialogs.push($event)"
    (holdingChange)="holding = $event"
  />`,
})
class HostComponent {
  readonly buttons = signal([button('GoldCoin'), button('SilverBar'), button('CreditCard')]);
  readonly added: ValuableStock = { quantityOf: () => 0 };
  readonly admits = (kind: string) => kind !== 'SilverBar';
  readonly entries: PricedEntry[] = [];
  readonly dialogs: TenderKind[] = [];
  holding = false;
}
```

şununla değiştir:

```ts
@Component({
  imports: [CounterTray],
  template: `<app-counter-tray
    [buttons]="buttons()"
    side="Buy"
    currency="TRY"
    [added]="added"
    idPrefix="test"
    [admits]="admits"
    [rateLockId]="lockId()"
    (entered)="entries.push($event)"
    (dialogPicked)="dialogs.push($event)"
    (holdingChange)="holding = $event"
    (opened)="opens = opens + 1"
    (lockRefused)="refused.push($event)"
  />`,
})
class HostComponent {
  readonly buttons = signal([button('GoldCoin'), button('SilverBar'), button('CreditCard')]);
  readonly added: ValuableStock = { quantityOf: () => 0 };
  readonly admits = (kind: string) => kind !== 'SilverBar';
  readonly entries: PricedEntry[] = [];
  readonly dialogs: TenderKind[] = [];
  holding = false;

  /** The basket's live rate lock: the board is asked on it, and not at all without one. */
  readonly lockId = signal<string | null>('lock-1');
  readonly refused: string[] = [];
  opens = 0;
}
```

`beforeEach` içinde şunu (101-102):

```ts
    boardAnswer = () => of(BOARD);
    boardAsks = 0;
```

şununla:

```ts
    boardAnswer = () => of(BOARD);
    boardAsks = 0;
    boardAsked = [];
```

Şunu (112-115):

```ts
            getPriceBoard: () => {
              boardAsks++;
              return boardAnswer();
            },
```

şununla:

```ts
            getPriceBoard: (params: GetPriceBoardParams) => {
              boardAsks++;
              boardAsked.push(params);
              return boardAnswer();
            },
```

`describe('CounterTray', …)` bloğunun sonuna, son testten sonra ekle:

```ts

  it('says when a tray opens — and not again as it moves to another kind', async () => {
    host.buttons.set([button('GoldCoin'), button('Cash')]);
    await settle();

    await press('GoldCoin');
    expect(host.opens).toBe(1);

    // The board on screen prices every kind: moving between them shows no price that was not
    // already there, so it is not a new pricing.
    await press('Cash');
    expect(host.opens).toBe(1);

    await press('Cash');
    await press('Cash');
    expect(host.opens).toBe(2);
  });

  it('asks the board on the basket’s lock, and again when the basket takes a new one', async () => {
    expect(boardAsked.at(-1)).toEqual({ Side: 'Buy', QuoteIn: 'TRY', RateLockId: 'lock-1' });

    host.lockId.set('lock-2');
    await settle();

    expect(boardAsks).toBe(2);
    expect(boardAsked.at(-1)).toEqual({ Side: 'Buy', QuoteIn: 'TRY', RateLockId: 'lock-2' });
  });

  it('asks nothing and prices no tap while the basket has no live lock', async () => {
    // Lapsed, or a new one still on its way. A price read now could enter a basket that is sealed
    // on another snapshot.
    host.lockId.set(null);
    await settle();
    await press('GoldCoin');

    tile('GoldCoin:3')!.click();
    await settle();

    // One ask: the one made on lock-1 as the counter opened.
    expect(boardAsks).toBe(1);
    expect(host.entries.at(-1)?.price).toBeNull();
  });

  it('reports a lock the server no longer knows', async () => {
    boardAnswer = () =>
      throwError(
        () => new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }),
      );

    host.lockId.set('lock-2');
    await settle();

    expect(host.refused).toEqual(['lock-2']);
  });
```

`pure-gold-rate.spec.ts`, import'larda şunu (1-9):

```ts
import { Component, computed, signal, viewChild } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { CounterRateDto, DisplayCurrency } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { LanguageManager } from '@core/i18n';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { formatMoney } from '@shared/money';
import { providePrimeNG } from 'primeng/config';
import { BehaviorSubject, NEVER, of, switchMap, throwError, timer, type Observable } from 'rxjs';
```

şununla değiştir:

```ts
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, signal, viewChild } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { CounterRateDto, DisplayCurrency, GetCounterRateParams } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { LanguageManager } from '@core/i18n';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { formatMoney } from '@shared/money';
import { providePrimeNG } from 'primeng/config';
import {
  BehaviorSubject,
  NEVER,
  of,
  Subject,
  switchMap,
  throwError,
  timer,
  type Observable,
} from 'rxjs';
```

Şunu (81-126):

```ts
@Component({
  imports: [PureGoldRate],
  template: `<app-pure-gold-rate
    [currency]="currency()"
    [(enteredRate)]="enteredRate"
    (rateInForceChange)="rateInForce.set($event)"
  />`,
})
class HostComponent {
  /** The control itself: `refresh()` is what a parent calls after a refusal, and what these drive. */
  readonly rate = viewChild.required(PureGoldRate);

  readonly currency = signal<DisplayCurrency>('TRY');
  readonly enteredRate = signal<number | null>(null);
  /**
   * What the control last reported. `undefined` until it reports at all, so a control that never
   * reports fails every assertion below rather than passing the "none in force" ones by default.
   */
  readonly rateInForce = signal<number | null | undefined>(undefined);

  /** Whether the fiş has a rate to be sealed at, as the POS reads it off the report. */
  readonly satisfied = computed(() => {
    const rate = this.rateInForce();
    return rate === undefined ? null : rate !== null;
  });
}

/** Configures `HostComponent` against a stubbed feed serving `stream`. Does not render yet — the
 *  loading-window spec needs to assert *before* the request settles, so rendering is the caller's
 *  own step. */
async function configure(stream: Observable<CounterRateDto>): Promise<void> {
  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: LanguageManager, useValue: STUB_LANGUAGE },
      // A stub rather than provideHttpClientTesting: nothing here tests the request itself, only
      // what the component does with the answer.
      {
        provide: ValuationsService,
        useValue: { getCounterRate: () => stream } as unknown as ValuationsService,
      },
    ],
  }).compileComponents();
}
```

şununla değiştir:

```ts
@Component({
  imports: [PureGoldRate],
  template: `<app-pure-gold-rate
    [currency]="currency()"
    [(enteredRate)]="enteredRate"
    [rateLockId]="lockId()"
    (rateInForceChange)="rateInForce.set($event)"
    (lockRefused)="refused.push($event)"
  />`,
})
class HostComponent {
  /** The control itself: `refresh()` is what a parent calls after a refusal, and what these drive. */
  readonly rate = viewChild.required(PureGoldRate);

  readonly currency = signal<DisplayCurrency>('TRY');
  readonly enteredRate = signal<number | null>(null);
  /**
   * What the control last reported. `undefined` until it reports at all, so a control that never
   * reports fails every assertion below rather than passing the "none in force" ones by default.
   */
  readonly rateInForce = signal<number | null | undefined>(undefined);

  /** Whether the fiş has a rate to be sealed at, as the POS reads it off the report. */
  readonly satisfied = computed(() => {
    const rate = this.rateInForce();
    return rate === undefined ? null : rate !== null;
  });

  /** The lock the basket holds, as the POS hands it down. Null while it holds none. */
  readonly lockId = signal<string | null>(null);
  readonly refused: string[] = [];
}

/** Every question the control has put to the counter-rate endpoint, in order. */
let asked: GetCounterRateParams[] = [];

/** Configures `HostComponent` against a stubbed endpoint that answers each question with `answer`.
 *  Does not render yet — the loading-window spec needs to assert *before* the request settles, so
 *  rendering is the caller's own step. */
async function configureWith(
  answer: (params: GetCounterRateParams) => Observable<CounterRateDto>,
): Promise<void> {
  asked = [];

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: LanguageManager, useValue: STUB_LANGUAGE },
      // A stub rather than provideHttpClientTesting: nothing here tests the request itself, only
      // what the component does with the answer.
      {
        provide: ValuationsService,
        useValue: {
          getCounterRate: (params: GetCounterRateParams) => {
            asked.push(params);
            return answer(params);
          },
        } as unknown as ValuationsService,
      },
    ],
  }).compileComponents();
}

/** {@link configureWith}, for a feed that answers every question the same way. */
async function configure(stream: Observable<CounterRateDto>): Promise<void> {
  await configureWith(() => stream);
}
```

Dosyanın sonuna ekle:

```ts

/** The feed answering, as a lock opened over it would carry it. */
const FEED: CounterRateDto = {
  gramRate: 7000,
  source: 'Feed',
  asOf: null,
  lastKnown: 7000,
  lastKnownAsOf: null,
};

describe('PureGoldRate — the basket’s lock', () => {
  it('asks the rate on the lock once the basket has one', async () => {
    const fixture = await renderResolved(FEED);
    expect(asked.at(-1)?.RateLockId).toBeUndefined();

    fixture.componentInstance.lockId.set('lock-1');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(asked.at(-1)).toEqual({ Metal: 'Gold', Currency: 'TRY', RateLockId: 'lock-1' });
  });

  // "Besleme sessizken açılan kilit de sessizdir": the counter typed a rate, then scanned a piece.
  // The lock arriving re-asks the rate on it — a fresh request by Angular's count — and that must
  // neither take the field out from under the seller nor drop the figure in it.
  it('keeps the field and the typed figure when a lock opens over a silent feed', async () => {
    const onLock = new Subject<CounterRateDto>();
    await configureWith((params) => (params.RateLockId ? onLock : of(SILENT)));

    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    fixture.componentInstance.enteredRate.set(7100);
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance.lockId.set('lock-1');
    // Not `whenStable`: the ask on the lock is pending, and it would wait on it for good.
    fixture.detectChanges();
    fixture.detectChanges();

    const input = () => (fixture.nativeElement as HTMLElement).querySelector('#pureGoldRateRate');
    expect(textOf(fixture)).not.toContain('rate.loading');
    expect(input()).not.toBeNull();
    expect(fixture.componentInstance.enteredRate()).toBe(7100);
    expect(fixture.componentInstance.satisfied()).toBe(true);

    onLock.next(SILENT);
    onLock.complete();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(input()).not.toBeNull();
    expect(fixture.componentInstance.enteredRate()).toBe(7100);
  });

  it('drops what was typed when the lock’s snapshot has a rate of its own', async () => {
    // Typed in an outage that ended before the basket was priced: the lock carries the feed's
    // figure, and the server would ignore a declared one.
    await configureWith((params) => of(params.RateLockId ? FEED : SILENT));

    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    fixture.componentInstance.enteredRate.set(7100);
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance.lockId.set('lock-1');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.componentInstance.enteredRate()).toBeNull();
    expect(fixture.componentInstance.rateInForce()).toBe(7000);
  });

  it('reports a lock the server no longer knows', async () => {
    await configureWith((params) =>
      params.RateLockId
        ? throwError(
            () => new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }),
          )
        : of(FEED),
    );

    const fixture = TestBed.createComponent(HostComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance.lockId.set('lock-1');
    fixture.detectChanges();
    await fixture.whenStable();

    expect(fixture.componentInstance.refused).toEqual(['lock-1']);
  });
});
```

- [ ] **Step 2: Kırıldığını gör**

```powershell
cd src/angular
npx ng test --watch=false --include=src/app/features/pos
```

Beklenen: derleme hatası: `isAtLabel` ve `valuableQuery` dışa aktarılmıyor; `'labelPrice' does not exist in
type 'DraftTender'`; şablonlarda `Can't bind to 'rateLockId' since it isn't a known property of
'app-counter-tray'` / `'app-pure-gold-rate'`.

- [ ] **Step 3: Uygula**

**(a) `sale-draft.ts`: etiket.** Şunu (46-86):

```ts
export interface DraftItem extends SaleItemInput {
  readonly label: string;

  /**
   * What the shop was asking for this piece, before anyone negotiated.
   *
   * <p>Kept beside `price` rather than read back off it: `price` becomes whatever the counter
   * settled on the moment it is edited, and the figure a seller's floor is measured against is the
   * one that was on the label. Null for a valuable — a çeyrek is priced off a live quote and has no
   * label to be under; its own limit is a ceiling on the buying side.</p>
   *
   * <p>Display and guardrail only. The fiş is written from `price`, and `toItemInput` in
   * `pos-screen` leaves this behind, the same way `label` is.</p>
   */
  readonly labelPrice: number | null;

  /**
   * What a barcoded piece requires of the fiş — read off its pricing mode and metal when it was
   * scanned, since the basket has no other way to know a watch from a ring. Null on a valuable line,
   * whose `kind` already says it, and on a piece whose card names no metal.
   *
   * <p>Guardrail only, like {@link labelPrice}: the server reads the product again and classifies the
   * fiş itself.</p>
   */
  readonly productKind: SaleKind | null;
}

export interface DraftTender extends SaleTenderInput {
  readonly label: string;

  /**
   * What to call the account this line settles into — "Garanti TL". Null on anything the drawer
   * takes physically.
   *
   * <p>Carried for the same reason {@link DraftItem.label} is: the basket would otherwise have to
   * resolve an id against a list it does not own, on every render, and print nothing until that list
   * arrived. Display only — the fiş is written from `settlementVaultId`, and `toTenderInput` in
   * `pos-screen` leaves this behind before the command is posted.</p>
   */
  readonly bankAccountLabel: string | null;
}
```

şununla değiştir:

```ts
export interface DraftItem extends SaleItemInput {
  readonly label: string;

  /**
   * What the shop itself asks for one unit of this, on the basket's rate lock: a piece's label, a
   * çeyrek's price on the board, a gram's.
   *
   * <p>Kept beside `price` rather than read back off it: `price` becomes whatever the counter
   * settled on the moment it is edited. Two things are measured against this figure instead. A
   * seller's floor is the label less the shop's latitude. And when the rate is renewed, a line still
   * standing at its label ({@link isAtLabel}) may move to the new one, while a price somebody argued
   * is never touched.</p>
   *
   * <p>Null where there is no such figure: money in the fiş's own currency, whose price is its face,
   * and a line nothing quoted when it was added.</p>
   *
   * <p>Display and guardrail only. The fiş is written from `price`, and `toItemInput` in
   * `pos-screen` leaves this behind, the same way `label` is.</p>
   */
  readonly labelPrice: number | null;

  /**
   * What a barcoded piece requires of the fiş — read off its pricing mode and metal when it was
   * scanned, since the basket has no other way to know a watch from a ring. Null on a valuable line,
   * whose `kind` already says it, and on a piece whose card names no metal.
   *
   * <p>Guardrail only, like {@link labelPrice}: the server reads the product again and classifies the
   * fiş itself.</p>
   */
  readonly productKind: SaleKind | null;
}

export interface DraftTender extends SaleTenderInput {
  readonly label: string;

  /**
   * What the shop itself pays for one unit of this, on the basket's rate lock — its standard buying
   * price. {@link DraftItem.labelPrice} from the other side of the counter, on the same terms: null
   * for money in the fiş's own currency, and never on the wire (`toTenderInput`).
   */
  readonly labelPrice: number | null;

  /**
   * What to call the account this line settles into — "Garanti TL". Null on anything the drawer
   * takes physically.
   *
   * <p>Carried for the same reason {@link DraftItem.label} is: the basket would otherwise have to
   * resolve an id against a list it does not own, on every render, and print nothing until that list
   * arrived. Display only — the fiş is written from `settlementVaultId`, and `toTenderInput` in
   * `pos-screen` leaves this behind before the command is posted.</p>
   */
  readonly bankAccountLabel: string | null;
}
```

`enterItem` içinde şunu (548-558):

```ts
    this.addItem({
      productId: null,
      ...entry.ref,
      quantity: entry.quantity,
      basis: 'PerUnit',
      price,
      labelPrice: null,
      productKind: null,
      description: null,
      label,
    });
```

şununla değiştir:

```ts
    this.addItem({
      productId: null,
      ...entry.ref,
      quantity: entry.quantity,
      basis: 'PerUnit',
      price,
      labelPrice: this.labelOf(entry.ref, price),
      productKind: null,
      description: null,
      label,
    });
```

`enterTender` içinde şunu (580-591):

```ts
    this.addTender({
      tenderKind: entry.ref.kind,
      ...entry.ref,
      quantity: entry.quantity,
      basis: 'PerUnit',
      price,
      card: null,
      settlementVaultId: null,
      bankAccountLabel: null,
      description: null,
      label,
    });
```

şununla değiştir:

```ts
    this.addTender({
      tenderKind: entry.ref.kind,
      ...entry.ref,
      quantity: entry.quantity,
      basis: 'PerUnit',
      price,
      labelPrice: this.labelOf(entry.ref, price),
      card: null,
      settlementVaultId: null,
      bankAccountLabel: null,
      description: null,
      label,
    });
```

`enterTender` metodunun kapanışından hemen sonra (594), `stepItem`'ın docblock'undan önce ekle:

```ts

  /**
   * The label a line entered from the palette carries: the board's price for one unit, which is the
   * shop's own — and none for money in the fiş's own currency, whose price is its face and never
   * moves with a rate.
   */
  private labelOf(ref: ValuableRef, price: number): number | null {
    return isPricedAtPar(ref.kind, ref.currency, this.currency()) ? null : price;
  }
```

Şunu (792-795):

```ts
/** The kind of fiş a tender forces — read off what it is made of, not the button that was pressed. */
export function kindOfTender(line: Pick<DraftTender, 'tenderKind'>): SaleKind | null {
  return kindOfValuable(tenderValuableKind(line.tenderKind));
}
```

şununla değiştir:

```ts
/** The kind of fiş a tender forces — read off what it is made of, not the button that was pressed. */
export function kindOfTender(line: Pick<DraftTender, 'tenderKind'>): SaleKind | null {
  return kindOfValuable(tenderValuableKind(line.tenderKind));
}

/**
 * Whether a line still stands at the shop's own price, on either side of the counter.
 *
 * <p>What a rate renewal asks of every line: one at its label may move to the new label, and one
 * somebody argued is left exactly where the counter put it.</p>
 *
 * <p><b>Never a lot.</b> Under `Lot` the price is the whole line's money, a figure somebody agreed,
 * and it could only equal a unit price by accident. A barcoded piece is always `PerUnit`.</p>
 *
 * <p>Compared exactly, with no tolerance: both figures are the same number from the same answer, or
 * the seller typed one of them.</p>
 */
export function isAtLabel(line: {
  basis: PriceBasis;
  price: number;
  labelPrice: number | null;
}): boolean {
  return line.labelPrice !== null && line.basis === 'PerUnit' && line.price === line.labelPrice;
}
```

**(b) `valuable-quote.ts`: sorgu tek yerde, kilitle.** Şunu (1-13):

```ts
import { computed, effect, inject, untracked, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { DisplayCurrency, Karat, SettlementUnit, ValuableKind } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { reloadWhile } from '@core/utils/reload-while';
import { valueOr } from '@core/utils/resource-value';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import {
  isPricedAtPar,
  isSameValuable,
  needsCoin,
  needsCurrency,
} from '@shared/valuables/valuable';
```

şununla değiştir:

```ts
import { computed, effect, inject, untracked, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type {
  DisplayCurrency,
  Karat,
  SettlementUnit,
  ValuableKind,
  ValuationDto,
  ValuationSide,
  ValueValuableParams,
} from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { reloadWhile } from '@core/utils/reload-while';
import { valueOr } from '@core/utils/resource-value';
import { reportingRefusal } from '@shared/pricing/rate-lock';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import {
  isPricedAtPar,
  isSameValuable,
  needsCoin,
  needsCurrency,
  type ValuableRef,
} from '@shared/valuables/valuable';
```

Şunu (39-43):

```ts
  /** Which way the metal is moving: the shop sells an item and buys a tender. */
  readonly side: 'Buy' | 'Sell';
  /** The currency the document is written in. */
  readonly quoteIn: Signal<DisplayCurrency>;
}
```

şununla değiştir:

```ts
  /** Which way the metal is moving: the shop sells an item and buys a tender. */
  readonly side: ValuationSide;
  /** The currency the document is written in. */
  readonly quoteIn: Signal<DisplayCurrency>;

  /**
   * The basket's live rate lock, or null while it has none to price on — none opened yet, one on
   * its way, or one that has lapsed.
   *
   * <p><b>No lock, no quote.</b> A price read off the market of this moment would go into a basket
   * that is sealed on another snapshot, which is the mismatch the lock exists to end. The dialog
   * waits; the seller can still type a price.</p>
   */
  readonly rateLockId: Signal<string | null>;

  /** Told when the server no longer knows the lock a quote was asked on. */
  readonly lockRefused: (rateLockId: string) => void;
}
```

`injectValuableQuote`'un docblock'undan hemen önce (93. satırın üstüne) ekle:

```ts
/**
 * The question asked for one unit of a valuable, on a rate lock.
 *
 * <p>One spelling of it, because two callers ask: a line dialog while the line is being built, and
 * a rate renewal for every line already in the basket. Asked differently, the same çeyrek would
 * have one shop price in its dialog and another when the rate was renewed.</p>
 *
 * <p>Always for a quantity of 1, so the caller multiplies by its own — asking per keystroke would
 * refetch on every digit of a weight.</p>
 */
export function valuableQuery(
  ref: ValuableRef,
  side: ValuationSide,
  quoteIn: DisplayCurrency,
  rateLockId: string,
): ValueValuableParams {
  const { kind, currency, purity, goldCoinId } = ref;

  return {
    Kind: kind,
    Currency: needsCurrency(kind) ? (currency ?? undefined) : undefined,
    // Numeric on the query string: query binding goes through `Enum.TryParse`, not the JSON
    // converter, so it wants "22" where every response body says "22K" — see `Karat.cs`.
    Purity: needsCurrency(kind) || needsCoin(kind) ? undefined : toKaratQueryValue(purity),
    GoldCoinId: needsCoin(kind) ? (goldCoinId ?? undefined) : undefined,
    Quantity: 1,
    Side: side,
    QuoteIn: quoteIn,
    RateLockId: rateLockId,
  };
}

```

Şunu (127-154):

```ts
  const quote = rxResource({
    params: () => {
      if (!params.visible()) return undefined;

      // A lira against a lira is 1, every time. Asking the server was a round trip per open on the
      // commonest line there is, for an answer arithmetic already has.
      if (pricedAtPar()) return undefined;

      const { kind, currency, purity, goldCoinId } = asset();

      // A coin nobody has picked yet has no price. Returning undefined is what keeps the request from
      // going out at all — a null parameter is a valid value and would be sent.
      if (needsCoin(kind) && goldCoinId === null) return undefined;

      return {
        Kind: kind,
        Currency: needsCurrency(kind) ? currency : undefined,
        // Numeric on the query string: query binding goes through `Enum.TryParse`, not the JSON
        // converter, so it wants "22" where every response body says "22K" — see `Karat.cs`.
        Purity: needsCurrency(kind) || needsCoin(kind) ? undefined : toKaratQueryValue(purity),
        GoldCoinId: needsCoin(kind) ? (goldCoinId ?? undefined) : undefined,
        Quantity: 1,
        Side: params.side,
        QuoteIn: params.quoteIn(),
      };
    },
    stream: ({ params: query }) => valuations.valueValuable(query),
  });
```

şununla değiştir:

```ts
  const quote = rxResource({
    params: () => {
      if (!params.visible()) return undefined;

      // A lira against a lira is 1, every time. Asking the server was a round trip per open on the
      // commonest line there is, for an answer arithmetic already has.
      if (pricedAtPar()) return undefined;

      const valuable = asset();

      // A coin nobody has picked yet has no price. Returning undefined is what keeps the request from
      // going out at all — a null parameter is a valid value and would be sent.
      if (needsCoin(valuable.kind) && valuable.goldCoinId === null) return undefined;

      // No live lock, no quote — see `ValuableQuoteParams.rateLockId`.
      const rateLockId = params.rateLockId();
      if (rateLockId === null) return undefined;

      return valuableQuery(valuable, params.side, params.quoteIn(), rateLockId);
    },
    stream: ({ params: query }) =>
      valuations
        .valueValuable(query)
        .pipe(reportingRefusal<ValuationDto>(params.lockRefused, query.RateLockId)),
  });
```

Şunu (172-183):

```ts
  /*
   * Keeps the quote fresh while a dialog sits open on one selection — and only then: the POS keeps
   * both dialogs mounted between opens.
   *
   * `reload`, not a new request. The tick used to be read inside `params`, so every fifteenth second
   * was a fresh request — status `loading`, which by contract carries no value. Everything derived
   * from the quote blinked out and back on a form somebody was reading: the standard price under the
   * box and the gain beside it, once a quarter-minute, over an answer that had not changed.
   * `reloading` holds the previous value while the next one is fetched, so nothing on screen moves
   * unless the number itself does.
   */
  reloadWhile(params.visible, quote, QUOTE_REFRESH_MS);
```

şununla değiştir:

```ts
  /*
   * Keeps the quote fresh while a dialog sits open on one selection — and only then: the POS keeps
   * both dialogs mounted between opens.
   *
   * `reload`, not a new request. The tick used to be read inside `params`, so every fifteenth second
   * was a fresh request — status `loading`, which by contract carries no value. Everything derived
   * from the quote blinked out and back on a form somebody was reading: the standard price under the
   * box and the gain beside it, once a quarter-minute, over an answer that had not changed.
   * `reloading` holds the previous value while the next one is fetched, so nothing on screen moves
   * unless the number itself does.
   *
   * On a rate lock the number cannot move — every answer comes off one snapshot. What the refresh
   * still does is notice a lock the server has given up while the dialog sat open, and say so.
   */
  reloadWhile(params.visible, quote, QUOTE_REFRESH_MS);
```

**(c) `price-board.ts`: tahta kilitten.** Şunu (1-15):

```ts
import { computed, inject, linkedSignal, type ResourceStatus, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { BoardPriceDto, DisplayCurrency, ValuationSide } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { suppressErrors } from '@core/interceptors';
import { reloadWhile } from '@core/utils/reload-while';
import { valueOr } from '@core/utils/resource-value';
import {
  isPricedAtPar,
  isSameValuable,
  type ValuablePrices,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { map } from 'rxjs/operators';
import { QUOTE_REFRESH_MS } from './valuable-quote';
```

şununla değiştir:

```ts
import { computed, inject, linkedSignal, type ResourceStatus, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type {
  BoardPriceDto,
  DisplayCurrency,
  GetPriceBoardParams,
  ValuationSide,
} from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { suppressErrors } from '@core/interceptors';
import { reloadWhile } from '@core/utils/reload-while';
import { valueOr } from '@core/utils/resource-value';
import { reportingRefusal } from '@shared/pricing/rate-lock';
import {
  isPricedAtPar,
  isSameValuable,
  type ValuablePrices,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { map } from 'rxjs/operators';
import { QUOTE_REFRESH_MS } from './valuable-quote';
```

Şunu (62-68):

```ts
export interface PriceBoardParams {
  /** Which way the metal moves: the shop sells what it gives and buys what it takes. */
  readonly side: Signal<ValuationSide>;
  readonly quoteIn: Signal<DisplayCurrency>;
  /** True while a tray showing these prices is open — the only time the board is kept fresh. */
  readonly active: Signal<boolean>;
}
```

şununla değiştir:

```ts
export interface PriceBoardParams {
  /** Which way the metal moves: the shop sells what it gives and buys what it takes. */
  readonly side: Signal<ValuationSide>;
  readonly quoteIn: Signal<DisplayCurrency>;
  /** True while a tray showing these prices is open — the only time the board is kept fresh. */
  readonly active: Signal<boolean>;
  /**
   * The basket's live rate lock, or null while it has none to price on. The board is asked on it,
   * and not asked at all without one — see {@link injectPriceBoard}.
   */
  readonly rateLockId: Signal<string | null>;
  /** Told when the server no longer knows the lock the board was asked on. */
  readonly lockRefused: (rateLockId: string) => void;
}
```

Şunu (88-114):

```ts
/**
 * One side of the counter's price board, loaded with the screen and kept fresh while a tray is open.
 *
 * <p><b>Loaded at once, not on the first tap.</b> A tap adds its line immediately only if the price is
 * already here; fetching on open would put the first çeyrek of every fiş behind a round trip.</p>
 *
 * <p><b>Re-asked as a tray opens on an answer older than a refresh</b>, and every fifteen seconds
 * while it stays open, by `reload` rather than a new request, so the figures on the tiles never blink
 * out while they are re-confirmed. A tray closed and opened again a moment later keeps the answer it
 * was just given; a closed tray re-asks nothing.</p>
 *
 * <p><b>A failure is the tray's to say, not a toast's.</b> The tray shows it in place with its retry
 * ({@link PriceBoard.failed}), so the request claims its own errors — and it has to: a feed that stays
 * down would otherwise raise a fresh toast every fifteen seconds for as long as the tray is open.</p>
 *
 * <p>Call from an injection context.</p>
 */
export function injectPriceBoard(params: PriceBoardParams): PriceBoard {
  const valuations = inject(ValuationsService);

  const board = rxResource({
    params: () => ({ Side: params.side(), QuoteIn: params.quoteIn() }),
    stream: ({ params: query }) =>
      valuations
        .getPriceBoard(query, suppressErrors())
        .pipe(map((rows): BoardAnswer => ({ rows, answeredAt: Date.now() }))),
  });
```

şununla değiştir:

```ts
/**
 * One side of the counter's price board, asked on the basket's rate lock and kept while a tray is
 * open.
 *
 * <p><b>Asked on the lock, and not at all without one.</b> A tile's price goes into the basket on a
 * tap, with nobody looking at it again — so it has to come off the same snapshot the fiş will be
 * sealed on. The board loads as the basket's lock opens, which is when a tray opens on an empty
 * basket or the first piece is scanned, and loads again when the basket takes a new lock. While the
 * basket has no live lock — one on its way, or one that has lapsed — there is no answer here, every
 * tile reads no price, and a tap opens the line's dialog instead of adding at a figure from another
 * snapshot.</p>
 *
 * <p><b>Re-asked as a tray opens on an answer older than a refresh</b>, and every fifteen seconds
 * while it stays open, by `reload` rather than a new request, so the figures on the tiles never blink
 * out while they are re-confirmed. On a lock the answer cannot change; what the refresh still does is
 * notice a lock the server has given up. A closed tray re-asks nothing, and neither does a lapsed
 * lock: `reload` over a board with nothing to ask is a no-op.</p>
 *
 * <p><b>A failure is the tray's to say, not a toast's.</b> The tray shows it in place with its retry
 * ({@link PriceBoard.failed}), so the request claims its own errors — and it has to: a feed that stays
 * down would otherwise raise a fresh toast every fifteen seconds for as long as the tray is open.</p>
 *
 * <p>Call from an injection context.</p>
 */
export function injectPriceBoard(params: PriceBoardParams): PriceBoard {
  const valuations = inject(ValuationsService);

  const board = rxResource({
    params: (): GetPriceBoardParams | undefined => {
      const rateLockId = params.rateLockId();

      return rateLockId === null
        ? undefined
        : { Side: params.side(), QuoteIn: params.quoteIn(), RateLockId: rateLockId };
    },
    stream: ({ params: query }) =>
      valuations.getPriceBoard(query, suppressErrors()).pipe(
        reportingRefusal<BoardPriceDto[]>(params.lockRefused, query.RateLockId),
        map((rows): BoardAnswer => ({ rows, answeredAt: Date.now() })),
      ),
  });
```

**(d) `counter-tray.ts`.** Import'lar yeterli (`input` ve `output` zaten var). Şunu (67-72):

```ts
  readonly admits = input.required<(kind: ValuableKind) => boolean>();

  readonly entered = output<PricedEntry>();

  /** A button with no tray — the caller opens the dialog it needs. */
  readonly dialogPicked = output<T>();
```

şununla değiştir:

```ts
  readonly admits = input.required<(kind: ValuableKind) => boolean>();

  /**
   * The basket's live rate lock, or null while it has none. The tiles are priced on it — see
   * `injectPriceBoard`.
   */
  readonly rateLockId = input.required<string | null>();

  readonly entered = output<PricedEntry>();

  /** A button with no tray — the caller opens the dialog it needs. */
  readonly dialogPicked = output<T>();

  /**
   * A tray has just opened: tiles with prices on them are about to be on screen, and a tap on one
   * puts that price in the basket. The tray is the line dialog's successor, so this is the moment
   * the caller prices the basket — on an empty one, the moment it takes its lock.
   *
   * <p>Not said again as the tray moves to another kind. The board already on hand prices every
   * kind, so the move shows no price that was not already here.</p>
   */
  readonly opened = output<void>();

  /** The server no longer knows the lock the tiles were priced on. */
  readonly lockRefused = output<string>();
```

Şunu (104-124):

```ts
  protected readonly board = injectPriceBoard({
    side: this.side,
    quoteIn: this.currency,
    active: computed(() => this.openKind() !== null),
  });

  protected pick(kind: T): void {
    if (this.open() === kind) {
      this.open.set(null);
      return;
    }

    const substance = trayKindOf(kind);

    if (substance === null) {
      this.dialogPicked.emit(kind);
      return;
    }

    if (this.admits()(substance)) this.open.set(kind);
  }
```

şununla değiştir:

```ts
  protected readonly board = injectPriceBoard({
    side: this.side,
    quoteIn: this.currency,
    active: computed(() => this.openKind() !== null),
    rateLockId: this.rateLockId,
    lockRefused: (rateLockId) => this.lockRefused.emit(rateLockId),
  });

  protected pick(kind: T): void {
    if (this.open() === kind) {
      this.open.set(null);
      return;
    }

    const substance = trayKindOf(kind);

    if (substance === null) {
      this.dialogPicked.emit(kind);
      return;
    }

    if (!this.admits()(substance)) return;

    // Said before the tiles are drawn, and only as a tray opens — see `opened`.
    if (this.open() === null) this.opened.emit();
    this.open.set(kind);
  }
```

Sınıf docblock'undaki şu paragrafı (26-28):

```ts
 * <p><b>The prices come with the tray.</b> Its side of the board is loaded as the counter opens and
 * kept fresh while a tray is open, so a tap adds its line at once. Each entry leaves with the board's
 * price attached; what to do with one that has none is the basket's decision, not this one's.</p>
```

şununla değiştir:

```ts
 * <p><b>The prices come with the basket's rate lock.</b> Its side of the board is asked on that
 * lock, so a tap adds its line at once and at a price the fiş will be sealed on. Each entry leaves
 * with the board's price attached; what to do with one that has none — the lock still on its way, or
 * lapsed, or nothing quoting it — is the basket's decision, not this one's.</p>
```

**(e) Satır diyalogları.** `item-dialog.ts`'te şunu (101-104):

```ts
  readonly stock = input.required<ValuableStock>();

  /** The finished line — appended, or written back over the original, as the caller decides. */
  readonly saved = output<DraftItem>();
```

şununla değiştir:

```ts
  readonly stock = input.required<ValuableStock>();

  /**
   * The basket's live rate lock, or null while it has none. The quote is asked on it and waits for
   * it — see `ValuableQuoteParams.rateLockId`.
   */
  readonly rateLockId = input.required<string | null>();

  /** The finished line — appended, or written back over the original, as the caller decides. */
  readonly saved = output<DraftItem>();

  /** The server no longer knows the lock the quote was asked on. */
  readonly lockRefused = output<string>();
```

Şunu (215-224):

```ts
  protected readonly quote = injectValuableQuote(
    {
      visible: this.visible,
      kind: this.kind,
      currency: this.assetCurrency,
      purity: computed(() => this.draft().purity),
      goldCoinId: computed(() => this.draft().goldCoinId),
      side: 'Sell',
      quoteIn: this.currency,
    },
```

şununla değiştir:

```ts
  protected readonly quote = injectValuableQuote(
    {
      visible: this.visible,
      kind: this.kind,
      currency: this.assetCurrency,
      purity: computed(() => this.draft().purity),
      goldCoinId: computed(() => this.draft().goldCoinId),
      side: 'Sell',
      quoteIn: this.currency,
      rateLockId: this.rateLockId,
      lockRefused: (rateLockId) => this.lockRefused.emit(rateLockId),
    },
```

`saveLine()` içinde şunu (286-297):

```ts
    this.saved.emit({
      productId: null,
      ...asset,
      quantity,
      basis,
      price,
      description: description || null,
      labelPrice: null,
      // A valuable says what kind of fiş it belongs on through its own kind.
      productKind: null,
      label: this.namer.label(asset),
    });
```

şununla değiştir:

```ts
    this.saved.emit({
      productId: null,
      ...asset,
      quantity,
      basis,
      price,
      description: description || null,
      // The shop's own price for one unit on the basket's lock, as the quote has it at the moment
      // of saving — what a rate renewal later measures this line against. None for money at par,
      // whose price is its face, and none when nothing answered.
      labelPrice: this.quote.pricedAtPar() ? null : this.quote.standardUnitPrice(),
      // A valuable says what kind of fiş it belongs on through its own kind.
      productKind: null,
      label: this.namer.label(asset),
    });
```

`tender-dialog.ts`'te şunu (168-171):

```ts
  readonly suggestedQuantity = input<number | null>(null);

  /** The finished line — appended, or written back over the original, as the caller decides. */
  readonly saved = output<DraftTender>();
```

şununla değiştir:

```ts
  readonly suggestedQuantity = input<number | null>(null);

  /**
   * The basket's live rate lock, or null while it has none. The quote is asked on it and waits for
   * it — see `ValuableQuoteParams.rateLockId`.
   */
  readonly rateLockId = input.required<string | null>();

  /** The finished line — appended, or written back over the original, as the caller decides. */
  readonly saved = output<DraftTender>();

  /** The server no longer knows the lock the quote was asked on. */
  readonly lockRefused = output<string>();
```

Şunu (347-356):

```ts
  protected readonly quote = injectValuableQuote(
    {
      visible: this.visible,
      kind: this.valuableKind,
      currency: this.assetCurrency,
      purity: computed(() => this.draft().purity),
      goldCoinId: computed(() => this.draft().goldCoinId),
      side: 'Buy',
      quoteIn: this.currency,
    },
```

şununla değiştir:

```ts
  protected readonly quote = injectValuableQuote(
    {
      visible: this.visible,
      kind: this.valuableKind,
      currency: this.assetCurrency,
      purity: computed(() => this.draft().purity),
      goldCoinId: computed(() => this.draft().goldCoinId),
      side: 'Buy',
      quoteIn: this.currency,
      rateLockId: this.rateLockId,
      lockRefused: (rateLockId) => this.lockRefused.emit(rateLockId),
    },
```

`saveLine()` içinde şunu (618-625):

```ts
      settlementVaultId: this.needsBank() ? draft.settlementVaultId : null,
      description: draft.description || null,
      label: this.namer.label(asset),
      // Resolved here because here is where the list already is. The basket prints it without
      // owning a copy of the shop's banking, and a row keeps the name it was booked under even if
      // the account is closed later.
      bankAccountLabel: this.needsBank() ? this.chosenAccountLabel(draft.settlementVaultId) : null,
    });
```

şununla değiştir:

```ts
      settlementVaultId: this.needsBank() ? draft.settlementVaultId : null,
      description: draft.description || null,
      label: this.namer.label(asset),
      // What the shop itself pays for one unit on the basket's lock — see the twin in `ItemDialog`.
      labelPrice: this.quote.pricedAtPar() ? null : this.quote.standardUnitPrice(),
      // Resolved here because here is where the list already is. The basket prints it without
      // owning a copy of the shop's banking, and a row keeps the name it was booked under even if
      // the account is closed later.
      bankAccountLabel: this.needsBank() ? this.chosenAccountLabel(draft.settlementVaultId) : null,
    });
```

**(f) `pure-gold-rate.ts`: kur kilitten sorulur, yeniden sorulurken ekrandaki durur.** Şunu (1-26):

```ts
import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  model,
  untracked,
} from '@angular/core';
import { outputFromObservable, rxResource, toObservable } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { CounterRateDto, DisplayCurrency, GetCounterRateParams } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { injectT, LanguageManager } from '@core/i18n';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { valueOr } from '@core/utils/resource-value';
import {
  DEVIATION_WARNING_PERCENT,
  deviationPercent,
  formatMoney,
  SettlementPipe,
} from '@shared/money';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
```

şununla değiştir:

```ts
import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  model,
  output,
  untracked,
} from '@angular/core';
import { outputFromObservable, rxResource, toObservable } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { CounterRateDto, DisplayCurrency, GetCounterRateParams } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { injectT, LanguageManager } from '@core/i18n';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { heldValue } from '@core/utils/resource-value';
import {
  DEVIATION_WARNING_PERCENT,
  deviationPercent,
  formatMoney,
  SettlementPipe,
} from '@shared/money';
import { reportingRefusal } from '@shared/pricing/rate-lock';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { map } from 'rxjs/operators';

/** One answer, and the money it was asked in — see `PureGoldRate.quoted`. */
interface CounterRateAnswer {
  readonly dto: CounterRateDto;
  readonly currency: DisplayCurrency;
}
```

Şunu (123-166):

```ts
  readonly idPrefix = input('pureGoldRate');

  /**
   * The figure a person typed at this counter, and nothing else. `null` whenever nobody has —
   * including every moment a rate is in force, which is most of them.
   *
   * <p>This is what the POS puts on the wire, as the fiş command's `enteredPureGoldRates` entry.
   * It is never seeded from the board and never seeded from history: the last-known figure and its
   * age are drawn as a muted caption under the input, worded as history ("Son bilinen: …"), so that
   * confirming a stale number stays a deliberate act rather than a field the counter tabs past. See
   * the class docblock for what the old two-meaning model cost.</p>
   */
  readonly enteredRate = model<number | null>(null);

  /** Keeps "Son bilinen: … dakika önce" counting forward while this sits open through a sale. */
  private readonly tick = injectMinuteTick();

  private readonly quote = rxResource({
    params: (): GetCounterRateParams => ({ Metal: 'Gold', Currency: this.currency() }),
    stream: ({ params }) => this.valuations.getCounterRate(params),
  });

  /**
   * The server's answer, or `null` while it is loading or has failed.
   * `resource.value()` throws in the error state, so this — not `quote.value()` — is the only safe
   * read; see `valueOr`. A refresh keeps the previous answer (`reload()` leaves the value in place),
   * so this does not blink to `null` once a minute.
   */
  private readonly quoted = valueOr(this.quote, null);

  /**
   * Whether the <b>first</b> answer for this currency is still in flight. Angular draws that line
   * itself: `status()` is `'loading'` only while `extRequest.reload === 0`, which is a fresh request
   * — a first mount or a currency switch — and `'reloading'` for every `reload()` after it.
   *
   * <p><b>Not `isLoading() && !hasValue()`.</b> That reads correctly for a refresh over a resolved
   * answer and wrongly for a refresh over a <i>failed</i> one: reloading from `'error'` is allowed,
   * `isLoading()` covers `'reloading'`, and `hasValue()` stays false while the error stands — so both
   * terms were true and the template flipped out of `needsInput` into "Kur alınıyor…" for the length
   * of every failed request. That tears the `<p-inputnumber>` out of the DOM once a minute, taking
   * focus and the phone's keyboard with it, mid-sale, on the one screen this exists for. The typed
   * figure survived in the model; the interruption is the defect.</p>
   */
  protected readonly isLoading = computed(() => this.quote.status() === 'loading');
```

şununla değiştir:

```ts
  readonly idPrefix = input('pureGoldRate');

  /**
   * The rate lock the basket holds — live or lapsed — or null while it holds none.
   *
   * <p>With one, the rate is asked <i>on it</i>: the figure drawn is the snapshot's, the one every
   * price in the basket was worked out from and the one the fiş will be sealed at, however far the
   * market has moved since. Without one it is the rate of this moment, as it always was.</p>
   *
   * <p><b>The held id, lapsed or not.</b> A lock running out changes nothing here: the basket was
   * still priced on it, and swapping to the live rate at that instant would be a request made by a
   * clock. The basket's next rate arrives with its next lock.</p>
   *
   * <p><b>A lock opened in the feed's silence is silent too.</b> Its snapshot holds no rate, so this
   * goes on asking the counter for one, and the figure they typed stands for as long as the lock
   * does. See the effect at the foot of the class for what does clear it.</p>
   */
  readonly rateLockId = input<string | null>(null);

  /** The server no longer knows the lock this rate was asked on — the parent marks it lapsed. */
  readonly lockRefused = output<string>();

  /**
   * The figure a person typed at this counter, and nothing else. `null` whenever nobody has —
   * including every moment a rate is in force, which is most of them.
   *
   * <p>This is what the POS puts on the wire, as the fiş command's `enteredPureGoldRates` entry.
   * It is never seeded from the board and never seeded from history: the last-known figure and its
   * age are drawn as a muted caption under the input, worded as history ("Son bilinen: …"), so that
   * confirming a stale number stays a deliberate act rather than a field the counter tabs past. See
   * the class docblock for what the old two-meaning model cost.</p>
   */
  readonly enteredRate = model<number | null>(null);

  /** Keeps "Son bilinen: … dakika önce" counting forward while this sits open through a sale. */
  private readonly tick = injectMinuteTick();

  private readonly quote = rxResource({
    params: (): GetCounterRateParams => ({
      Metal: 'Gold',
      Currency: this.currency(),
      RateLockId: this.rateLockId() ?? undefined,
    }),
    stream: ({ params }) =>
      this.valuations.getCounterRate(params).pipe(
        reportingRefusal<CounterRateDto>((id) => this.lockRefused.emit(id), params.RateLockId),
        map((dto): CounterRateAnswer => ({ dto, currency: params.Currency })),
      ),
  });

  /** The last answer, still on hand while the next one is asked — see {@link quoted}. */
  private readonly held = heldValue(this.quote);

  /**
   * The server's answer for this currency, or `null` while there is none: the first ask still in
   * flight, or a failure.
   *
   * <p><b>Held through the next ask.</b> The basket's lock arriving re-asks the rate on it, and by
   * Angular's count that is a fresh request, which carries no value while it is out. Read straight
   * off the resource, the rate in force went to nothing for that moment — "Tamamla" greyed, the gram
   * preview blanked — and in the feed's silence the input the counter was typing in was torn out and
   * put back. `heldValue` keeps the previous answer until the new one lands; a failure still reads as
   * none.</p>
   *
   * <p><b>Only for the money it was asked in.</b> A lira rate must never stand in for the dollar's
   * while the dollar's is fetched, so each answer is tagged and one for another currency is not an
   * answer.</p>
   */
  private readonly quoted = computed(() => {
    const held = this.held();

    return held !== undefined && held.currency === this.currency() ? held.dto : null;
  });

  /**
   * Whether the <b>first</b> answer for this currency is still in flight. Angular draws that line
   * itself: `status()` is `'loading'` only while `extRequest.reload === 0`, which is a fresh request
   * — a first mount, a currency switch, or the basket's lock arriving — and `'reloading'` for every
   * `reload()` after it.
   *
   * <p><b>Not `isLoading() && !hasValue()`.</b> That reads correctly for a refresh over a resolved
   * answer and wrongly for a refresh over a <i>failed</i> one: reloading from `'error'` is allowed,
   * `isLoading()` covers `'reloading'`, and `hasValue()` stays false while the error stands — so both
   * terms were true and the template flipped out of `needsInput` into "Kur alınıyor…" for the length
   * of every failed request. That tears the `<p-inputnumber>` out of the DOM once a minute, taking
   * focus and the phone's keyboard with it, mid-sale, on the one screen this exists for. The typed
   * figure survived in the model; the interruption is the defect.</p>
   *
   * <p><b>And not while an answer for this currency is still on hand.</b> A lock arriving is a fresh
   * request, but there is a figure to keep showing through it ({@link quoted}) — the same
   * interruption, by another door.</p>
   */
  protected readonly isLoading = computed(
    () => this.quote.status() === 'loading' && this.quoted() === null,
  );
```

Sınıfın sonundaki effect'e (248-269) dokunulmaz: `currency` ve `boardRate`'i izlemeye devam eder. Kilit sessiz
bir beslemenin üstüne açıldığında `boardRate` `null`'dan `null`'a gider, effect çalışmaz, yazılan kur kalır;
kilidin kopyasında kur varsa `boardRate` değişir ve yazılan rakam silinir ("besleme kazanır").

**(g) `pos-screen.ts`.** Şunu (29-40):

```ts
import type {
  CompleteSaleDocumentCommand,
  SettlementUnit,
  ProductDto,
```

şununla değiştir:

```ts
import type {
  CompleteSaleDocumentCommand,
  GetCounterRateParams,
  SettlementUnit,
  ProductDto,
```

Şunu (62-70):

```ts
import {
  BelowCostDialog,
  belowCostLosses,
  type BelowCostLine,
  type BelowCostLoss,
} from '@shared/pricing';
import { VaultContentsDrawer } from '../shared/vault-contents-drawer/vault-contents-drawer';
import { kindsInStock, vaultStock } from '../shared/vault-stock';
import { isRateRefusal, PureGoldRate } from './pure-gold-rate/pure-gold-rate';
```

şununla değiştir:

```ts
import {
  BelowCostDialog,
  belowCostLosses,
  type BelowCostLine,
  type BelowCostLoss,
} from '@shared/pricing';
import { isRateLockExpired, recordLapse, reportingRefusal } from '@shared/pricing/rate-lock';
import { VaultContentsDrawer } from '../shared/vault-contents-drawer/vault-contents-drawer';
import { kindsInStock, vaultStock } from '../shared/vault-stock';
import { isRateRefusal, PureGoldRate } from './pure-gold-rate/pure-gold-rate';
```

`addProduct`'ın docblock'unun son paragrafından sonra (717-719'un altına, `*/`'dan önce) ekle:

```ts
   *
   * <p><b>The lock comes first.</b> The price that comes back is read on the basket's rate lock, so a
   * piece is priced on the same snapshot as everything already in the basket and as the fiş that
   * will seal it. On an empty basket that is a new lock; see {@link SaleDraft.lockForPricing}.</p>
```

Şunu (721-727):

```ts
  private async addProduct(code: string, source: PieceArrival): Promise<void> {
    try {
      // Suppressed: every failure below is reported here. Without it a 404 on an unknown code hits
      // the seller twice — the interceptor's toast, then this one.
      const product = await lastValueFrom(
        this.productsApi.scanProduct(code, undefined, suppressErrors()),
      );
```

şununla değiştir:

```ts
  private async addProduct(code: string, source: PieceArrival): Promise<void> {
    const rateLockId = await this.pricingLock();
    if (rateLockId === null) return;

    try {
      // Suppressed: every failure below is reported here. Without it a 404 on an unknown code hits
      // the seller twice — the interceptor's toast, then this one.
      const product = await lastValueFrom(
        this.productsApi.scanProduct(code, { rateLockId }, suppressErrors()),
      );
```

Şunu (770-776):

```ts
    } catch (error) {
      // "Bulunamadı" is only true of a 404. Saying it about a dropped tunnel or a 500 sends the
      // seller to the tray to hunt for a barcode that is fine, when the answer is to sweep again.
      const missing = error instanceof HttpErrorResponse && error.status === 404;

      this.toast.warn(this.t(missing ? 'sale.productNotFound' : 'sale.scanFailed', { code }));
    }
```

şununla değiştir:

```ts
    } catch (error) {
      // The server no longer knows the basket's lock — it restarted, or its ten minutes ran out
      // before ours did. Not a failed scan: the code stays in the box and the rate is what needs
      // doing.
      if (recordLapse(this.draft.rateLock, rateLockId, error)) {
        this.toast.warn(this.t('rate.renewFirst'));
        return;
      }

      // "Bulunamadı" is only true of a 404. Saying it about a dropped tunnel or a 500 sends the
      // seller to the tray to hunt for a barcode that is fine, when the answer is to sweep again.
      const missing = error instanceof HttpErrorResponse && error.status === 404;

      this.toast.warn(this.t(missing ? 'sale.productNotFound' : 'sale.scanFailed', { code }));
    }
```

Şunu (869-886):

```ts
  /**
   * The has gümüş gram rate, fetched only while the seller is carrying the residual in silver.
   *
   * <p><b>The rate the fiş will be sealed at</b> — the counter-rate endpoint answers off the same
   * board the completing handler seals from: the shop's own has fiyatı for today, else the feed's. The
   * gold rate needs no fetch of its own: `PureGoldRate` already holds it and reports it as
   * {@link goldRateInForce}.</p>
   *
   * <p>Still a preview — the handler reads the board again at the moment of completion, so a rate
   * that moves in between moves the figure written; only the source is guaranteed to match.</p>
   */
  private readonly silverRate = rxResource({
    params: () =>
      this.draft.currentAccountUnit() === 'PureSilverGram'
        ? { Metal: 'Silver' as const, Currency: this.draft.currency() }
        : undefined,
    stream: ({ params }) => this.valuations.getCounterRate(params),
  });
```

şununla değiştir:

```ts
  /**
   * The has gümüş gram rate, fetched only while the seller is carrying the residual in silver.
   *
   * <p><b>The rate the fiş will be sealed at</b> — asked on the basket's rate lock, the snapshot the
   * completing handler seals from. The gold rate needs no fetch of its own: `PureGoldRate` already
   * holds it and reports it as {@link goldRateInForce}.</p>
   *
   * <p>On the held lock, lapsed or not, for `PureGoldRate.rateLockId`'s reason: the figure the
   * seller read out stays the one on screen until the rate is renewed.</p>
   */
  private readonly silverRate = rxResource({
    params: (): GetCounterRateParams | undefined =>
      this.draft.currentAccountUnit() === 'PureSilverGram'
        ? {
            Metal: 'Silver',
            Currency: this.draft.currency(),
            RateLockId: this.draft.rateLock.id() ?? undefined,
          }
        : undefined,
    stream: ({ params }) =>
      this.valuations
        .getCounterRate(params)
        .pipe(reportingRefusal((id) => this.draft.rateLock.refuse(id), params.RateLockId)),
  });
```

Şunu (1060-1066):

```ts
  protected closeItemEdit(open: boolean): void {
    if (!open) this.itemEdit.set(null);
  }

  protected closeTenderEdit(open: boolean): void {
    if (!open) this.tenderEdit.set(null);
  }
```

şununla değiştir:

```ts
  protected closeItemEdit(open: boolean): void {
    if (!open) this.itemEdit.set(null);
  }

  protected closeTenderEdit(open: boolean): void {
    if (!open) this.tenderEdit.set(null);
  }

  /**
   * The lock a pricing action runs on, or null when it may not run — said to the seller here.
   *
   * <p>A lapsed lock under a filled basket is this screen's to say: nothing more is priced until
   * the rate is renewed. An open that failed has been reported by the interceptor already.</p>
   */
  private async pricingLock(): Promise<string | null> {
    try {
      return await this.draft.lockForPricing();
    } catch (error) {
      if (isRateLockExpired(error)) this.toast.warn(this.t('rate.renewFirst'));

      return null;
    }
  }

  /**
   * Starts a pricing action whose price arrives later — a tray of tiles, a line dialog — and says
   * whether it may go ahead.
   *
   * <p>Not awaited. The tray's board and the dialog's quote both wait for the lock themselves
   * (`rateLockId` is null until it is here), so the tray and the dialog open at once and their
   * prices follow. Refused only where the answer is already known: the basket's lock has lapsed.</p>
   */
  private startPricing(): boolean {
    if (this.draft.rateStale()) {
      this.toast.warn(this.t('rate.renewFirst'));
      return false;
    }

    void this.pricingLock();
    return true;
  }

  /** A tray opened — see `CounterTray.opened`. It opens either way; stale, its tiles carry no price. */
  protected onTrayOpened(): void {
    this.startPricing();
  }

  /**
   * Opens a sell-side dialog. One that quotes a price is a pricing action; a barcoded piece's is
   * not — it asks the server nothing, and its figures are already on the line.
   */
  private openItemEdit(edit: ItemEdit): void {
    if (edit.dialog === 'valuable' && !this.startPricing()) return;

    this.itemEdit.set(edit);
  }

  /** As {@link openItemEdit}: every takings dialog quotes, or books money the fiş will be sealed with. */
  private openTenderEdit(edit: TenderEdit): void {
    if (!this.startPricing()) return;

    this.tenderEdit.set(edit);
  }
```

Şunu (1115-1141):

```ts
  protected enterItem({ entry, price }: PricedEntry): void {
    const outcome = this.draft.enterItem(entry, price, this.namer.label(entry.ref));

    if (outcome === 'wrongKind') this.warnMixedKind(kindOfValuable(entry.ref.kind));
    if (outcome === 'needsPrice') {
      this.itemEdit.set({ dialog: 'valuable', kind: entry.ref.kind, index: null, start: entry });
    }
  }

  /** As {@link enterItem}, for the taking tray. */
  protected enterTender({ entry, price }: PricedEntry): void {
    const outcome = this.draft.enterTender(entry, price, this.namer.label(entry.ref));

    if (outcome === 'wrongKind') this.warnMixedKind(kindOfValuable(entry.ref.kind));
    if (outcome === 'needsPrice') {
      // Taken under the tender spelled like its substance: every valuable kind is a tender kind.
      this.tenderEdit.set({ kind: entry.ref.kind, index: null, start: entry });
    }
  }

  /**
   * A card or a wire — always its own dialog, because each names an account and a card its terms.
   * Money fits any fiş, so there is no kind to refuse here.
   */
  protected openRail(kind: TenderKind): void {
    this.tenderEdit.set({ kind, index: null, start: null });
  }
```

şununla değiştir:

```ts
  protected enterItem({ entry, price }: PricedEntry): void {
    const outcome = this.draft.enterItem(entry, price, this.namer.label(entry.ref));

    if (outcome === 'wrongKind') this.warnMixedKind(kindOfValuable(entry.ref.kind));
    if (outcome === 'needsPrice') {
      this.openItemEdit({ dialog: 'valuable', kind: entry.ref.kind, index: null, start: entry });
    }
  }

  /** As {@link enterItem}, for the taking tray. */
  protected enterTender({ entry, price }: PricedEntry): void {
    const outcome = this.draft.enterTender(entry, price, this.namer.label(entry.ref));

    if (outcome === 'wrongKind') this.warnMixedKind(kindOfValuable(entry.ref.kind));
    if (outcome === 'needsPrice') {
      // Taken under the tender spelled like its substance: every valuable kind is a tender kind.
      this.openTenderEdit({ kind: entry.ref.kind, index: null, start: entry });
    }
  }

  /**
   * A card or a wire — always its own dialog, because each names an account and a card its terms.
   * Money fits any fiş, so there is no kind to refuse here.
   */
  protected openRail(kind: TenderKind): void {
    this.openTenderEdit({ kind, index: null, start: null });
  }
```

Şunu (1171-1189):

```ts
  protected editItem(index: number): void {
    const line = this.draft.items()[index];
    if (!line) return;

    this.itemEdit.set(
      line.productId !== null
        ? { dialog: 'product', index }
        : // Non-null for any row that is not a product: the two are exclusive, and the backend
          // refuses a line that is neither. `GoldCoin` is unreachable and keeps the type honest.
          { dialog: 'valuable', kind: line.kind ?? 'GoldCoin', index, start: null },
    );
  }

  protected editTender(index: number): void {
    const line = this.draft.tenders()[index];
    if (!line) return;

    this.tenderEdit.set({ kind: line.tenderKind, index, start: null });
  }
```

şununla değiştir:

```ts
  protected editItem(index: number): void {
    const line = this.draft.items()[index];
    if (!line) return;

    this.openItemEdit(
      line.productId !== null
        ? { dialog: 'product', index }
        : // Non-null for any row that is not a product: the two are exclusive, and the backend
          // refuses a line that is neither. `GoldCoin` is unreachable and keeps the type honest.
          { dialog: 'valuable', kind: line.kind ?? 'GoldCoin', index, start: null },
    );
  }

  protected editTender(index: number): void {
    const line = this.draft.tenders()[index];
    if (!line) return;

    this.openTenderEdit({ kind: line.tenderKind, index, start: null });
  }
```

`complete()` içinde, F0'ın bıraktığı şunu:

```ts
    this.isCompleting.set(true);

    // A plain await, not a resource: a resource aborts its in-flight load when its injection context
    // dies, so navigating away mid-save would cancel the write with the server state unknown.
    try {
      // The rate snapshot this fiş is sealed on, opened as it is sent — the server refuses a fiş that
      // names none. Inside the `try`, so an open that fails leaves the basket as it was and the
      // button usable again; the interceptor has already said why.
      const rateLock = await lastValueFrom(this.valuations.openRateLock());

      const command: CompleteSaleDocumentCommand = {
```

şununla değiştir:

```ts
    this.isCompleting.set(true);

    // Outside the `try`: the `catch` has to know which lock the server refused.
    let rateLockId: string | null = null;

    // A plain await, not a resource: a resource aborts its in-flight load when its injection context
    // dies, so navigating away mid-save would cancel the write with the server state unknown.
    try {
      // The basket's own lock — the snapshot every price in it was read from — so the fiş is sealed
      // at the rate its prices were told at. One is opened here only when the basket holds none that
      // is live. Inside the `try`, so an open that fails leaves the basket as it was and the button
      // usable again; the interceptor has already said why.
      rateLockId =
        this.draft.rateLock.liveId() ??
        (await lastValueFrom(this.valuations.openRateLock())).id;

      const command: CompleteSaleDocumentCommand = {
```

Şunu:

```ts
        // An id, never a rate: the figures are the server's own copy.
        rateLockId: rateLock.id,
      };
```

şununla:

```ts
        // An id, never a rate: the figures are the server's own copy.
        rateLockId,
      };
```

`catch` bloğunda şunu (1416-1420):

```ts
    } catch (error) {
      // The interceptor has already shown what went wrong — not enough in the drawer, a piece
      // already sold, another seller ahead of us. All three leave the basket exactly as it was, so
      // the seller can fix one line rather than start over.
      this.isCompleting.set(false);
```

şununla değiştir:

```ts
    } catch (error) {
      // The interceptor has already shown what went wrong — not enough in the drawer, a piece
      // already sold, another seller ahead of us. All three leave the basket exactly as it was, so
      // the seller can fix one line rather than start over.
      this.isCompleting.set(false);

      // The basket's lock ran out — on the server, which restarted or whose ten minutes ended while
      // this was on its way. No fiş was written. Marked lapsed here, so the lock is not sent again.
      if (recordLapse(this.draft.rateLock, rateLockId, error)) return;
```

**(h) `pos-screen.html`.** İki tepside de üç bağlama eklenir. Şunu (191-203):

```html
                <app-counter-tray
                  side="Sell"
                  [buttons]="itemButtons()"
                  [currency]="draft.currency()"
                  [stock]="stock()"
                  [added]="draft.itemTally()"
                  [replaces]="draft.itemEntryLines()"
                  [suggestedAmount]="itemSuggestion()"
                  idPrefix="posItems"
                  [admits]="admitsSubstance"
                  (entered)="enterItem($event)"
                  (holdingChange)="itemsHolding.set($event)"
                />
```

şununla değiştir:

```html
                <app-counter-tray
                  side="Sell"
                  [buttons]="itemButtons()"
                  [currency]="draft.currency()"
                  [stock]="stock()"
                  [added]="draft.itemTally()"
                  [replaces]="draft.itemEntryLines()"
                  [suggestedAmount]="itemSuggestion()"
                  [rateLockId]="draft.rateLock.liveId()"
                  idPrefix="posItems"
                  [admits]="admitsSubstance"
                  (entered)="enterItem($event)"
                  (opened)="onTrayOpened()"
                  (lockRefused)="draft.rateLock.refuse($event)"
                  (holdingChange)="itemsHolding.set($event)"
                />
```

Şunu (333-345):

```html
                <app-counter-tray
                  side="Buy"
                  [buttons]="tenderButtons()"
                  [currency]="draft.currency()"
                  [added]="draft.tenderTally()"
                  [replaces]="draft.tenderEntryLines()"
                  [suggestedAmount]="tenderSuggestion()"
                  idPrefix="posTenders"
                  [admits]="admitsSubstance"
                  (entered)="enterTender($event)"
                  (dialogPicked)="openRail($event)"
                  (holdingChange)="tendersHolding.set($event)"
                />
```

şununla değiştir:

```html
                <app-counter-tray
                  side="Buy"
                  [buttons]="tenderButtons()"
                  [currency]="draft.currency()"
                  [added]="draft.tenderTally()"
                  [replaces]="draft.tenderEntryLines()"
                  [suggestedAmount]="tenderSuggestion()"
                  [rateLockId]="draft.rateLock.liveId()"
                  idPrefix="posTenders"
                  [admits]="admitsSubstance"
                  (entered)="enterTender($event)"
                  (dialogPicked)="openRail($event)"
                  (opened)="onTrayOpened()"
                  (lockRefused)="draft.rateLock.refuse($event)"
                  (holdingChange)="tendersHolding.set($event)"
                />
```

Şunu (648-653):

```html
  <app-pure-gold-rate
    [currency]="draft.currency()"
    [(enteredRate)]="enteredPureGoldRate"
    (rateInForceChange)="goldRateInForce.set($event)"
    idPrefix="posSaleRate"
  />
```

şununla değiştir:

```html
  <app-pure-gold-rate
    [currency]="draft.currency()"
    [(enteredRate)]="enteredPureGoldRate"
    [rateLockId]="draft.rateLock.id()"
    (rateInForceChange)="goldRateInForce.set($event)"
    (lockRefused)="draft.rateLock.refuse($event)"
    idPrefix="posSaleRate"
  />
```

Şunu (742-763):

```html
<app-item-dialog
  [visible]="itemDialogVisible()"
  (visibleChange)="closeItemEdit($event)"
  [kind]="activeItemKind()"
  [currency]="draft.currency()"
  [stock]="stock()"
  [editing]="editingItem()"
  [start]="itemStart()"
  [suggestedQuantity]="itemSuggestion()"
  (saved)="onItemSaved($event)"
/>

<app-tender-dialog
  [visible]="tenderDialogVisible()"
  (visibleChange)="closeTenderEdit($event)"
  [tenderKind]="activeTenderKind()"
  [currency]="draft.currency()"
  [editing]="editingTender()"
  [start]="tenderStart()"
  [suggestedQuantity]="tenderSuggestion()"
  (saved)="onTenderSaved($event)"
/>
```

şununla değiştir:

```html
<app-item-dialog
  [visible]="itemDialogVisible()"
  (visibleChange)="closeItemEdit($event)"
  [kind]="activeItemKind()"
  [currency]="draft.currency()"
  [stock]="stock()"
  [editing]="editingItem()"
  [start]="itemStart()"
  [suggestedQuantity]="itemSuggestion()"
  [rateLockId]="draft.rateLock.liveId()"
  (saved)="onItemSaved($event)"
  (lockRefused)="draft.rateLock.refuse($event)"
/>

<app-tender-dialog
  [visible]="tenderDialogVisible()"
  (visibleChange)="closeTenderEdit($event)"
  [tenderKind]="activeTenderKind()"
  [currency]="draft.currency()"
  [editing]="editingTender()"
  [start]="tenderStart()"
  [suggestedQuantity]="tenderSuggestion()"
  [rateLockId]="draft.rateLock.liveId()"
  (saved)="onTenderSaved($event)"
  (lockRefused)="draft.rateLock.refuse($event)"
/>
```

Tepsiler ve diyaloglar `liveId()` alır (fiyat isteği dolmuş kilitle atılmaz), kur okuması `id()` alır (dolmuş
kilit de sepetin kuruydu; süre dolunca istek atılmaz).

**(i) i18n.** Üç dosyada da `"rate.noneAtAll": …` satırının (2262) hemen altına bir satır eklenir.

`tr-TR.json`:

```json
  "rate.renewFirst": "Kur eskidi. Önce kuru yenile.",
```

`en-US.json`:

```json
  "rate.renewFirst": "The rate has expired. Renew it first.",
```

`de-DE.json`:

```json
  "rate.renewFirst": "Der Kurs ist abgelaufen. Bitte zuerst erneuern.",
```

- [ ] **Step 4: Geçtiğini gör**

```powershell
cd src/angular
npx ng test --watch=false --include=src/app/features/pos
npm run lint
npx ng build --output-path <scratch>/ngbuild
```

Beklenen: `sale-draft.spec.ts`'te 6 yeni test, `valuable-quote.spec.ts` 4 test, `counter-tray.spec.ts`'te 4
yeni test, `pure-gold-rate.spec.ts`'te 4 yeni test geçer; mevcut testlerin hepsi yeşil kalır; lint temiz;
derleme başarılı.

- [ ] **Step 5: Commit**

```bash
git add src/angular/src/app/features/pos/shared/sale-draft.ts src/angular/src/app/features/pos/shared/sale-draft.spec.ts src/angular/src/app/features/pos/shared/valuable-quote.ts src/angular/src/app/features/pos/shared/valuable-quote.spec.ts src/angular/src/app/features/pos/shared/price-board.ts src/angular/src/app/features/pos/shared/counter-tray/counter-tray.ts src/angular/src/app/features/pos/shared/counter-tray/counter-tray.spec.ts src/angular/src/app/features/pos/shared/basket-lines/basket-rows.spec.ts src/angular/src/app/features/pos/item-dialog/item-dialog.ts src/angular/src/app/features/pos/tender-dialog/tender-dialog.ts src/angular/src/app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.ts src/angular/src/app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.spec.ts src/angular/src/app/features/pos/pos-screen/pos-screen.ts src/angular/src/app/features/pos/pos-screen/pos-screen.html src/angular/public/assets/i18n/tr-TR.json src/angular/public/assets/i18n/en-US.json src/angular/public/assets/i18n/de-DE.json
git commit -m "feat(pos): every price the till asks for is read on the basket's rate lock" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev F3: Kur yenileme: etiket fiyatındaki satır yeni fiyata gider, elle yazılan kalır

Yenilemenin kararı şablonun dışında, saf fonksiyonlarda durur: satırların mağaza fiyatını yeni kilitten oku
(`readShopPrices`), sonucu iki sepete çevir (`renewalOf`), sepete yaz (`SaleDraft.reprice`). Ekrana F4 bağlar.

Kararlar:
- **Her satır yeniden okunur**, etiketi olsun olmasın (ürün: `getProductById`; değerli ve ödeme:
  `valueValuable`). Yalnız fişin kendi parasındaki para satırı okunmaz: fiyatı yüzüdür.
- **Etiket fiyatındaki satır** (`isAtLabel`) yeni fiyata gidebilir; elle yazılana ve toplam (Lot) fiyatına
  iki durumda da dokunulmaz, yalnız etiketi yenilenir.
- **Tek satır okunamazsa yenileme olmaz** (`LineNotRepriced`, satırın adıyla). Yarısı okunmuş bir sepet,
  satıcı görmeden "eski fiyat kalsın" demek olurdu.
- **Düğmelerdeki tutar**, etiket fiyatındaki satırların fişin kendi hesabıyla toplamıdır: verilenler eksi
  alınanlar, büyüklük olarak. Tek taraflı sepette bu o tarafın toplamıdır; takasta "üstü" (bkz. "Sözleşmeye
  uymayanlar" 4).

**Files:**
- Create: `src/angular/src/app/features/pos/shared/rate-renewal.ts`
- Create: `src/angular/src/app/features/pos/shared/rate-renewal.spec.ts`
- Modify: `src/angular/src/app/features/pos/shared/sale-draft.ts` (`reset()`'in üstü; `NetPair`'in üstü)
- Test: `src/angular/src/app/features/pos/shared/sale-draft.spec.ts` (dosya sonu)

**Interfaces:**
- Consumes: `isAtLabel`, `itemAsset`, `tenderAsset`, `lineTotal`, `tenderSettles`, `round`, `DraftItem`,
  `DraftTender` (`sale-draft.ts`); `isPricedAtPar`, `ValuableRef` (`@shared/valuables/valuable`).
- Produces (`sale-draft.ts`):
  - `interface Baskets { readonly items: readonly DraftItem[]; readonly tenders: readonly DraftTender[] }`
  - `SaleDraft.reprice(basket: Baskets): void`
- Produces (`rate-renewal.ts`):
  - `interface ShopPriceReader { product(productId: number, rateLockId: string): Promise<number>; valuable(ref: ValuableRef, side: ValuationSide, rateLockId: string): Promise<number | null> }`
  - `interface ShopPrices { readonly items: readonly (number | null)[]; readonly tenders: readonly (number | null)[] }`
  - `class LineNotRepriced extends Error { readonly line: DraftItem | DraftTender; readonly reason: unknown }`
  - `readShopPrices(basket: Baskets, currency: DisplayCurrency, rateLockId: string, reader: ShopPriceReader): Promise<ShopPrices>`
  - `interface Renewal { readonly kept: Baskets; readonly moved: Baskets; readonly keptTotal: number; readonly movedTotal: number; readonly changed: boolean }`
  - `renewalOf(basket: Baskets, prices: ShopPrices): Renewal`

- [ ] **Step 1: Failing spec'i yaz**

`src/angular/src/app/features/pos/shared/rate-renewal.spec.ts`:

```ts
import type { ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it, vi } from 'vitest';
import { LineNotRepriced, readShopPrices, renewalOf, type ShopPriceReader } from './rate-renewal';
import type { DraftItem, DraftTender } from './sale-draft';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const scrap22: ValuableRef = { kind: 'ScrapGold', currency: null, purity: '22K', goldCoinId: null };

/** A barcoded piece: at its label unless a price was argued. */
const piece = (productId: number, labelPrice: number, price = labelPrice): DraftItem => ({
  productId,
  kind: null,
  currency: null,
  purity: null,
  goldCoinId: null,
  quantity: 1,
  basis: 'PerUnit',
  price,
  labelPrice,
  productKind: 'Gold',
  description: null,
  label: `P-${productId}`,
});

/** Çeyrek handed over the counter. */
const coins = (quantity: number, labelPrice: number | null, price = labelPrice ?? 0): DraftItem => ({
  productId: null,
  ...ceyrek,
  quantity,
  basis: 'PerUnit',
  price,
  labelPrice,
  productKind: null,
  description: null,
  label: 'Yeni Çeyrek',
});

/** Hurda taken in. */
const scrap = (quantity: number, labelPrice: number, price = labelPrice): DraftTender => ({
  tenderKind: 'ScrapGold',
  currency: null,
  purity: '22K',
  goldCoinId: null,
  quantity,
  basis: 'PerUnit',
  price,
  labelPrice,
  card: null,
  settlementVaultId: null,
  bankAccountLabel: null,
  description: null,
  label: '22K Hurda Altın',
});

/** Lira taken on a lira fiş: no rate, no label, nothing to read. */
const cash = (amount: number): DraftTender => ({
  tenderKind: 'Cash',
  currency: 'TRY',
  purity: null,
  goldCoinId: null,
  quantity: amount,
  basis: 'PerUnit',
  price: 1,
  labelPrice: null,
  card: null,
  settlementVaultId: null,
  bankAccountLabel: null,
  description: null,
  label: 'TL',
});

describe('readShopPrices', () => {
  it('asks every line on the new lock — a piece by its id, a valuable by what it is and which way it moves', async () => {
    const reader: ShopPriceReader = {
      product: vi.fn(async () => 21_240.02),
      valuable: vi.fn(async (_ref, side) => (side === 'Sell' ? 11_300 : 5_905)),
    };

    const prices = await readShopPrices(
      { items: [piece(7, 21_233.14), coins(2, 11_250)], tenders: [scrap(10, 5_900), cash(500)] },
      'TRY',
      'lock-2',
      reader,
    );

    expect(prices).toEqual({ items: [21_240.02, 11_300], tenders: [5_905, null] });
    expect(reader.product).toHaveBeenCalledWith(7, 'lock-2');
    expect(reader.valuable).toHaveBeenCalledWith(ceyrek, 'Sell', 'lock-2');
    expect(reader.valuable).toHaveBeenCalledWith(scrap22, 'Buy', 'lock-2');
    // Money in the fiş's own currency has no price to read: its face is its price.
    expect(reader.valuable).toHaveBeenCalledTimes(2);
  });

  it('reads a line that never had a label too', async () => {
    // Added while nothing quoted it. A new lock may quote it, and then it has a label again.
    const reader: ShopPriceReader = {
      product: vi.fn(),
      valuable: vi.fn(async () => 11_300),
    };

    const prices = await readShopPrices(
      { items: [coins(1, null, 11_000)], tenders: [] },
      'TRY',
      'lock-2',
      reader,
    );

    expect(prices.items).toEqual([11_300]);
  });

  it('gives the whole renewal up when one line cannot be read, and names that line', async () => {
    const lost = piece(8, 9_000);
    const reader: ShopPriceReader = {
      product: vi.fn(async (productId: number) => {
        if (productId === 8) throw new Error('gone');

        return 21_240.02;
      }),
      valuable: vi.fn(),
    };

    const reading = readShopPrices(
      { items: [piece(7, 21_233.14), lost], tenders: [] },
      'TRY',
      'lock-2',
      reader,
    );

    // Half a basket re-priced is "eski fiyat kalsın" chosen for the seller, on the lines that failed.
    await expect(reading).rejects.toBeInstanceOf(LineNotRepriced);
    await expect(reading).rejects.toMatchObject({ line: lost });
  });
});

describe('renewalOf', () => {
  it('changes nothing the customer pays when the label did not move', () => {
    const renewal = renewalOf({ items: [piece(7, 21_233.14)], tenders: [cash(21_233.14)] }, {
      items: [21_233.14],
      tenders: [null],
    });

    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0]).toMatchObject({ price: 21_233.14, labelPrice: 21_233.14 });
    expect(renewal.moved.tenders[0]).toMatchObject({ price: 1, labelPrice: null });
  });

  it('moves a line at its label to the new one — "yeni fiyat"', () => {
    const renewal = renewalOf({ items: [piece(7, 21_233.14)], tenders: [] }, {
      items: [21_240.02],
      tenders: [],
    });

    expect(renewal.changed).toBe(true);
    expect(renewal.movedTotal).toBe(21_240.02);
    expect(renewal.moved.items[0]).toMatchObject({ price: 21_240.02, labelPrice: 21_240.02 });
  });

  it('keeps the price and renews only the label — "eski fiyat kalsın"', () => {
    const renewal = renewalOf({ items: [piece(7, 21_233.14)], tenders: [] }, {
      items: [21_240.02],
      tenders: [],
    });

    // The figure the seller told the customer stands; the floor and the next renewal measure
    // against the new label.
    expect(renewal.keptTotal).toBe(21_233.14);
    expect(renewal.kept.items[0]).toMatchObject({ price: 21_233.14, labelPrice: 21_240.02 });
  });

  it('never touches a price somebody argued, whichever way the seller answers', () => {
    const basket = { items: [piece(7, 21_233.14), piece(8, 15_500, 15_000)], tenders: [] };

    const renewal = renewalOf(basket, { items: [21_240.02, 15_520], tenders: [] });

    for (const side of [renewal.kept, renewal.moved]) {
      expect(side.items[1]).toMatchObject({ price: 15_000, labelPrice: 15_520 });
    }
    // The figures on the buttons are the lines at their label, and only those.
    expect(renewal.keptTotal).toBe(21_233.14);
    expect(renewal.movedTotal).toBe(21_240.02);
  });

  it('nets a trade-in the way the fiş does — given less taken', () => {
    // A ring out and hurda in, both off the gold rate: what moves for the customer is the difference.
    const renewal = renewalOf(
      { items: [piece(7, 21_233.14)], tenders: [scrap(10, 5_900)] },
      { items: [21_240.02], tenders: [5_901.9] },
    );

    expect(renewal.changed).toBe(true);
    expect(renewal.keptTotal).toBe(37_766.86);
    expect(renewal.movedTotal).toBe(37_778.98);
    expect(renewal.moved.tenders[0]).toMatchObject({ price: 5_901.9, labelPrice: 5_901.9 });
  });

  it('moves both sides without asking when what the customer pays did not change', () => {
    // +10 on the ring, +10 on the hurda: the two cancel, and there is nothing to ask.
    const renewal = renewalOf(
      { items: [piece(7, 1_000)], tenders: [scrap(1, 500)] },
      { items: [1_010], tenders: [510] },
    );

    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0].price).toBe(1_010);
    expect(renewal.moved.tenders[0].price).toBe(510);
  });

  it('never moves a lot, whose price is a figure somebody agreed', () => {
    const lot: DraftItem = { ...coins(3, 11_250), basis: 'Lot', price: 33_000 };

    const renewal = renewalOf({ items: [lot], tenders: [] }, { items: [11_300], tenders: [] });

    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0]).toMatchObject({ basis: 'Lot', price: 33_000, labelPrice: 11_300 });
  });

  it('leaves a line where it was when nothing quotes it on the new lock', () => {
    const renewal = renewalOf({ items: [coins(2, 11_250)], tenders: [] }, {
      items: [null],
      tenders: [],
    });

    // No label to move to. It keeps its price, and is no longer at one.
    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0]).toMatchObject({ price: 11_250, labelPrice: null });
  });

  it('gives a line that had no label the new one, and leaves its price alone', () => {
    const renewal = renewalOf({ items: [coins(1, null, 11_000)], tenders: [] }, {
      items: [11_300],
      tenders: [],
    });

    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0]).toMatchObject({ price: 11_000, labelPrice: 11_300 });
  });
});
```

`sale-draft.spec.ts`'in sonuna ekle:

```ts

/** What a rate renewal writes back: both baskets at once, with nothing else of the fiş disturbed. */
describe('SaleDraft reprice', () => {
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);

  const ring = (price: number, labelPrice: number): DraftItem => ({
    productId: 7,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    price,
    labelPrice,
    productKind: 'Gold',
    description: null,
    label: 'YZK-00007',
  });

  const cash = (amount: number): DraftTender => ({
    tenderKind: 'Cash',
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: amount,
    basis: 'PerUnit',
    price: 1,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: 'TL',
  });

  it('installs both baskets, and what is left to pay follows', () => {
    const basket = draft();
    basket.addItem(ring(21_233.14, 21_233.14));
    basket.addTender(cash(21_233.14));
    basket.notes.set('hediye paketi');

    basket.reprice({ items: [ring(21_240.02, 21_240.02)], tenders: [cash(21_233.14)] });

    expect(basket.items()[0]).toMatchObject({ price: 21_240.02, labelPrice: 21_240.02 });
    expect(basket.currentAccountAmount()).toBe(6.88);
    // The rest of the fiş is not the rate's to touch.
    expect(basket.notes()).toBe('hediye paketi');
  });
});
```

- [ ] **Step 2: Kırıldığını gör**

```powershell
cd src/angular
npx ng test --watch=false --include=src/app/features/pos/shared
```

Beklenen: derleme hatası: `Cannot find module './rate-renewal'` ve `Property 'reprice' does not exist on type
'SaleDraft'`.

- [ ] **Step 3: Uygula**

`sale-draft.ts`, `reset()`'in docblock'undan hemen önce ekle:

```ts
  /**
   * Installs both baskets as a rate renewal re-priced them — see `rate-renewal.ts`.
   *
   * <p>Lines only. The customer, the drawer and how the residual is carried are not the rate's to
   * touch. Folded like every other write to the baskets, so the rule that no two rows differ only in
   * quantity holds here too.</p>
   */
  reprice(basket: Baskets): void {
    this.items.set(coalesce(basket.items));
    this.tenders.set(coalesce(basket.tenders, foldableTender));
  }

```

`/** One collision, as the single row on each side that carries it. */` satırından (622) hemen önce ekle:

```ts
/** Both baskets, as one value — what a rate renewal reads and what it hands back. */
export interface Baskets {
  readonly items: readonly DraftItem[];
  readonly tenders: readonly DraftTender[];
}

```

`src/angular/src/app/features/pos/shared/rate-renewal.ts`:

```ts
import type { DisplayCurrency, ValuationSide } from '@core/api/models';
import { isPricedAtPar, type ValuableRef } from '@shared/valuables/valuable';
import {
  isAtLabel,
  itemAsset,
  lineTotal,
  round,
  tenderAsset,
  tenderSettles,
  type Baskets,
  type DraftItem,
  type DraftTender,
} from './sale-draft';

/**
 * Reads the shop's own price for one unit of something, on a named rate lock.
 *
 * <p>An interface, so the rule in this file is tested without a server: the screen answers it from
 * `getProductById` and `valueValuable`, a spec from two functions.</p>
 */
export interface ShopPriceReader {
  /** A barcoded piece's label. */
  product(productId: number, rateLockId: string): Promise<number>;
  /** One unit of a valuable on the side of the counter it moves — null when nothing quotes it. */
  valuable(ref: ValuableRef, side: ValuationSide, rateLockId: string): Promise<number | null>;
}

/** The shop's price for each line on a new lock, index for index — null where the line has none. */
export interface ShopPrices {
  readonly items: readonly (number | null)[];
  readonly tenders: readonly (number | null)[];
}

/** A line whose shop price could not be read, so the renewal it was part of did not happen. */
export class LineNotRepriced extends Error {
  constructor(
    readonly line: DraftItem | DraftTender,
    readonly reason: unknown,
  ) {
    super(`"${line.label}" could not be re-priced`);
    this.name = 'LineNotRepriced';
  }
}

/**
 * Reads every line's shop price on a new rate lock.
 *
 * <p><b>Every line, labelled or not.</b> A line added while nothing quoted it may be quoted now,
 * and then it has a label to be measured against again. Only money in the fiş's own currency is
 * skipped: its price is its face, on any lock.</p>
 *
 * <p><b>All of them, or none.</b> One line that cannot be read rejects the lot, naming the line.
 * Carrying on with the rest would seal that line at its old price on the new rate — "eski fiyat
 * kalsın", chosen for the seller, on a line they were never asked about.</p>
 */
export async function readShopPrices(
  basket: Baskets,
  currency: DisplayCurrency,
  rateLockId: string,
  reader: ShopPriceReader,
): Promise<ShopPrices> {
  const [items, tenders] = await Promise.all([
    Promise.all(
      basket.items.map((line) =>
        named(line, () => {
          if (line.productId !== null) return reader.product(line.productId, rateLockId);

          const asset = itemAsset(line);

          return asset === null || atPar(asset, currency)
            ? null
            : reader.valuable(asset, 'Sell', rateLockId);
        }),
      ),
    ),
    Promise.all(
      basket.tenders.map((line) =>
        named(line, () => {
          const asset = tenderAsset(line);

          return atPar(asset, currency) ? null : reader.valuable(asset, 'Buy', rateLockId);
        }),
      ),
    ),
  ]);

  return { items, tenders };
}

/** Asks one line's price, and puts the line's name on the failure if there is one. */
async function named(
  line: DraftItem | DraftTender,
  ask: () => Promise<number | null> | null,
): Promise<number | null> {
  try {
    return await ask();
  } catch (reason) {
    throw new LineNotRepriced(line, reason);
  }
}

function atPar(asset: ValuableRef, currency: DisplayCurrency): boolean {
  return isPricedAtPar(asset.kind, asset.currency, currency);
}

/**
 * What renewing the rate does to a basket — both answers the seller may give, worked out before
 * either is asked.
 */
export interface Renewal {
  /** Every label on the new lock, every price where it was — "eski fiyat kalsın". */
  readonly kept: Baskets;
  /** As {@link kept}, with the lines that stood at their label moved to the new one — "yeni fiyat". */
  readonly moved: Baskets;
  /**
   * What the lines at their label come to as they stand, netted the way the fiş nets them — what the
   * till gives less what it takes — and stated as a magnitude. On a sale that is the goods' total, on
   * a purchase what is paid for the metal, on a trade-in the difference.
   */
  readonly keptTotal: number;
  /** {@link keptTotal}, at the new labels. */
  readonly movedTotal: number;
  /** Whether the two totals differ — whether there is anything to ask the seller. */
  readonly changed: boolean;
}

/**
 * Works out both outcomes of a renewal from the prices read on the new lock.
 *
 * <p><b>A line at its label may move; a price somebody argued never does.</b> "At its label" is
 * {@link isAtLabel} against the label the line carried <i>before</i> — the new one is what it would
 * move to. Either way every line leaves with the new label, because a seller's floor and the next
 * renewal are both measured against it.</p>
 *
 * <p><b>Unchanged means the totals, not each line.</b> Where the lines at their label come to the
 * same money as before, they are moved without a question: what the customer pays is the same, and
 * a question with one answer is a tap spent for nothing.</p>
 */
export function renewalOf(basket: Baskets, prices: ShopPrices): Renewal {
  const items = basket.items.map((line, index) =>
    repriced(line, prices.items[index] ?? null, lineTotal),
  );
  const tenders = basket.tenders.map((line, index) =>
    repriced(line, prices.tenders[index] ?? null, tenderSettles),
  );

  const keptNet = round(
    sumOf(items, (line) => line.keptAmount) - sumOf(tenders, (line) => line.keptAmount),
  );
  const movedNet = round(
    sumOf(items, (line) => line.movedAmount) - sumOf(tenders, (line) => line.movedAmount),
  );

  return {
    kept: { items: items.map((line) => line.kept), tenders: tenders.map((line) => line.kept) },
    moved: { items: items.map((line) => line.moved), tenders: tenders.map((line) => line.moved) },
    keptTotal: Math.abs(keptNet),
    movedTotal: Math.abs(movedNet),
    changed: keptNet !== movedNet,
  };
}

/** One line, both ways, and what it counts for in the totals — nothing unless it may move. */
interface Repriced<T> {
  readonly kept: T;
  readonly moved: T;
  readonly keptAmount: number;
  readonly movedAmount: number;
}

function repriced<T extends DraftItem | DraftTender>(
  line: T,
  fresh: number | null,
  amountOf: (line: T) => number,
): Repriced<T> {
  const kept: T = { ...line, labelPrice: fresh };

  if (fresh === null || !isAtLabel(line)) {
    return { kept, moved: kept, keptAmount: 0, movedAmount: 0 };
  }

  const moved: T = { ...kept, price: fresh };

  return { kept, moved, keptAmount: amountOf(line), movedAmount: amountOf(moved) };
}

function sumOf<T>(lines: readonly T[], amountOf: (line: T) => number): number {
  return lines.reduce((total, line) => total + amountOf(line), 0);
}
```

- [ ] **Step 4: Geçtiğini gör**

```powershell
cd src/angular
npx ng test --watch=false --include=src/app/features/pos/shared
npm run lint
npx ng build --output-path <scratch>/ngbuild
```

Beklenen: `rate-renewal.spec.ts` 12 test, `sale-draft.spec.ts`'te 1 yeni test geçer; lint temiz; derleme
başarılı.

- [ ] **Step 5: Commit**

```bash
git add src/angular/src/app/features/pos/shared/rate-renewal.ts src/angular/src/app/features/pos/shared/rate-renewal.spec.ts src/angular/src/app/features/pos/shared/sale-draft.ts src/angular/src/app/features/pos/shared/sale-draft.spec.ts
git commit -m "feat(pos): renewing the rate re-prices the lines still at their label" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev F4: Ekran: "Sepet kuru", kalan süre, "Kur eskidi", iki seçenek

Kilit tutulurken kur okuması "Sepet kuru"dur, kalan süreyi gösterir ve yanında "Kuru yenile" durur. Süre
dolunca (yerel sayaç ya da sunucunun reddi) Tamamla'nın yerinde "Kur eskidi" ve "Kuru yenile" çıkar; dokunuş
yeni kilit açar, satırları yeniden okur ve toplam değiştiyse iki seçeneği rakamlarıyla sunar. Saat yalnız
ekran durumunu çevirir: süre dolduğunda hiçbir istek atılmaz (kur okuması tutulan kimlikte kalır, tahta ve
diyalog fiyatı susar).

`complete()` artık yalnız sepetin kilidinden mühürler (`lockForSealing`): dolmuş kilitle fiş gönderilmez.
`addProduct()`'taki `RateLock.Expired` işlemesi F2'de, çağrı yeri yeniden yazılırken yapıldı; burada
`complete()` tamamlanır.

"Eski fiyat kalsın"dan sonra Tamamla'da bugünkü sunucu kuralları aynen işler (sahibe zarar onayı, personele
taban reddi): `complete()`'in `belowCostLosses` dalı ve interceptor'ın uyarısı. Yeni mantık yok.

İki seçenek sepetin o anki haline sorulur: satıcı yanıtlamadan sepete dokunursa soru geri çekilir. Etiketler
sorudan önce yenilendiği için geri çekilmiş soru "eski fiyat kalsın" demektir ve sepet tutarlı kalır.

**Files:**
- Modify: `src/angular/src/app/features/pos/shared/sale-draft.ts` (`lockForPricing`'in altı)
- Modify: `src/angular/src/app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.ts` (import'lar, girişler, bileşen `imports`'u)
- Modify: `src/angular/src/app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.html:1-5, 37-47`
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.ts:101-114, 157-161, 1275-1276, 1313-1319`, `complete()`
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.html:647-654, 727-738`
- Modify: `src/angular/public/assets/i18n/tr-TR.json`, `en-US.json`, `de-DE.json` (`rate.renewFirst`'in altı)
- Test: `src/angular/src/app/features/pos/shared/sale-draft.spec.ts`, `pos-screen/pure-gold-rate/pure-gold-rate.spec.ts`

**Interfaces:**
- Consumes: F1–F3'ün ürettikleri; `ProductsService.getProductById(id, { rateLockId }, options)`,
  `ValuationsService.valueValuable(params, options)`.
- Produces:
  - `SaleDraft.lockForSealing(): Promise<string>`
  - `formatCountdown(msLeft: number): string` (`pure-gold-rate.ts`)
  - `PureGoldRate`: `lockDeadline = input<number | null>(null)`, `lockExpired = input(false)`,
    `renewing = input(false)`, `renewRequested = output<void>()`
  - `PosScreen` (şablona açık): `isRenewing: Signal<boolean>`, `rateOfferAmounts: Signal<{ moved: string; kept: string } | null>`,
    `renewRate(): Promise<void>`, `acceptNewPrices(): void`, `keepOldPrices(): void`

- [ ] **Step 1: Failing spec'i yaz**

`sale-draft.spec.ts`, `describe('SaleDraft rate lock', …)` bloğunun sonuna, `'forgets the lock with the rest
of the basket'` testinden sonra ekle:

```ts

  it('seals on the lock its prices were read on', async () => {
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();
    basket.addItem(ring);

    expect(await basket.lockForSealing()).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('is given a lock as it is sealed when nothing in it was ever priced', async () => {
    // A basket whose only pricing action failed to open one: its lines were priced by hand.
    const basket = draftOn(server());
    basket.addItem(ring);

    expect(await basket.lockForSealing()).toBe('lock-1');
  });

  it('is not sealed on a fresh lock once its own has lapsed', async () => {
    // The fiş would carry the old prices at the new rate without the seller ever being asked.
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();
    basket.addItem(ring);
    vi.advanceTimersByTime(HELD_FOR_MS);

    await expect(basket.lockForSealing()).rejects.toBeInstanceOf(RateLockLapsed);
    expect(open).toHaveBeenCalledTimes(1);
    expect(basket.items()).toEqual([ring]);
  });
```

`pure-gold-rate.spec.ts`: import satırını değiştir, şunu:

```ts
import { needsEntry, PureGoldRate } from './pure-gold-rate';
```

şununla:

```ts
import { formatCountdown, needsEntry, PureGoldRate } from './pure-gold-rate';
```

`HostComponent`'te (F2'nin bıraktığı) şunu:

```ts
  template: `<app-pure-gold-rate
    [currency]="currency()"
    [(enteredRate)]="enteredRate"
    [rateLockId]="lockId()"
    (rateInForceChange)="rateInForce.set($event)"
    (lockRefused)="refused.push($event)"
  />`,
```

şununla değiştir:

```ts
  template: `<app-pure-gold-rate
    [currency]="currency()"
    [(enteredRate)]="enteredRate"
    [rateLockId]="lockId()"
    [lockDeadline]="deadline()"
    [lockExpired]="expired()"
    (rateInForceChange)="rateInForce.set($event)"
    (lockRefused)="refused.push($event)"
    (renewRequested)="renews = renews + 1"
  />`,
```

Ve şunu:

```ts
  /** The lock the basket holds, as the POS hands it down. Null while it holds none. */
  readonly lockId = signal<string | null>(null);
  readonly refused: string[] = [];
}
```

şununla değiştir:

```ts
  /** The lock the basket holds, as the POS hands it down. Null while it holds none. */
  readonly lockId = signal<string | null>(null);
  readonly refused: string[] = [];

  /** When that lock stops being sent, on this device's clock. */
  readonly deadline = signal<number | null>(null);
  readonly expired = signal(false);
  renews = 0;
}
```

Dosyanın sonuna ekle:

```ts

describe('formatCountdown', () => {
  it.each([
    [570_000, '9:30'],
    [60_000, '1:00'],
    [7_000, '0:07'],
    // A second that has started is a second still left: 0:01 until the lock is really out.
    [200, '0:01'],
    [0, '0:00'],
    [-3_000, '0:00'],
  ])('reads %d ms as %s', (msLeft, expected) => {
    expect(formatCountdown(msLeft)).toBe(expected);
  });
});

describe('PureGoldRate — "Sepet kuru"', () => {
  const renewButton = (fixture: ComponentFixture<HostComponent>) =>
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
      'button[aria-label="rate.renew"]',
    );

  /** Renders the feed answering, with the basket holding a lock that has `msLeft` to run. */
  async function renderLocked(msLeft: number): Promise<ComponentFixture<HostComponent>> {
    const fixture = await renderResolved(FEED);

    fixture.componentInstance.lockId.set('lock-1');
    fixture.componentInstance.deadline.set(Date.now() + msLeft);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture;
  }

  it('is the plain transaction rate while the basket holds no lock', async () => {
    const fixture = await renderResolved(FEED);

    expect(textOf(fixture)).toContain('rate.transaction');
    expect(textOf(fixture)).not.toContain('rate.basket');
    expect(renewButton(fixture)).toBeNull();
  });

  it('is captioned as the basket’s own, with the time left and a way to renew it', async () => {
    const fixture = await renderLocked(9 * 60_000);

    expect(textOf(fixture)).toContain('rate.basket');
    expect(textOf(fixture)).not.toContain('rate.transaction');
    expect(textOf(fixture)).toMatch(/[89]:\d\d/);
    expect(renewButton(fixture)).not.toBeNull();
  });

  it('asks for a renewal and does nothing else about it', async () => {
    // Re-pricing a basket is not this control's to do: it has no basket.
    const fixture = await renderLocked(9 * 60_000);

    renewButton(fixture)!.click();
    fixture.detectChanges();

    expect(fixture.componentInstance.renews).toBe(1);
  });

  it('drops the countdown and its action once the lock has lapsed, and keeps the figure', async () => {
    const fixture = await renderLocked(9 * 60_000);

    fixture.componentInstance.expired.set(true);
    fixture.detectChanges();

    expect(textOf(fixture)).toContain('rate.basket');
    expect(textOf(fixture)).toContain(formatMoney(7000, 'en-US', 'TRY'));
    expect(textOf(fixture)).not.toMatch(/\d:\d\d/);
    // The screen's own "Kuru yenile" takes over, in place of "Tamamla".
    expect(renewButton(fixture)).toBeNull();
  });

  it('counts the lock down on this device’s clock', async () => {
    vi.useFakeTimers();

    try {
      await configure(of(FEED));

      const fixture = TestBed.createComponent(HostComponent);
      fixture.componentInstance.lockId.set('lock-1');
      fixture.componentInstance.deadline.set(Date.now() + 90_000);
      fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(0);
      fixture.detectChanges();

      expect(textOf(fixture)).toContain('1:30');

      await vi.advanceTimersByTimeAsync(30_000);
      fixture.detectChanges();

      expect(textOf(fixture)).toContain('1:00');
    } finally {
      vi.useRealTimers();
    }
  });
});
```

- [ ] **Step 2: Kırıldığını gör**

```powershell
cd src/angular
npx ng test --watch=false --include=src/app/features/pos
```

Beklenen: derleme hatası: `Property 'lockForSealing' does not exist on type 'SaleDraft'`, `formatCountdown`
dışa aktarılmıyor, `Can't bind to 'lockDeadline' since it isn't a known property of 'app-pure-gold-rate'`.

- [ ] **Step 3: Uygula**

**(a) `sale-draft.ts`.** `lockForPricing()` metodunun kapanışından hemen sonra ekle:

```ts

  /**
   * The lock a fiş of this basket is sealed on: the one its prices were read on.
   *
   * <p>Opened here only for a basket that holds none at all — nothing in it was ever priced on a
   * lock, so there is no snapshot to disagree with. Rejects with `RateLockLapsed` when the basket's
   * own has run out: a fresh one would seal the old prices at a new rate without the seller ever
   * being asked, which is the question a renewal exists to put.</p>
   */
  lockForSealing(): Promise<string> {
    return this.rateLock.ensure();
  }
```

**(b) `pure-gold-rate.ts`.** F2'nin bıraktığı import'larda şunu:

```ts
import { outputFromObservable, rxResource, toObservable } from '@angular/core/rxjs-interop';
```

şununla:

```ts
import {
  outputFromObservable,
  rxResource,
  toObservable,
  toSignal,
} from '@angular/core/rxjs-interop';
```

Şunu:

```ts
import { reportingRefusal } from '@shared/pricing/rate-lock';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { map } from 'rxjs/operators';
```

şununla:

```ts
import { reportingRefusal } from '@shared/pricing/rate-lock';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { interval } from 'rxjs';
import { map } from 'rxjs/operators';
```

`isRateRefusal` fonksiyonundan (63-66) hemen sonra ekle:

```ts

/**
 * What is left of a rate lock, as `m:ss` — "9:30", "0:07" — and never below zero.
 *
 * <p>Rounded up to the whole second: a second that has started is a second still left, so the
 * read-out says 0:01 until the lock is really out rather than 0:00 for the length of one.</p>
 */
export function formatCountdown(msLeft: number): string {
  const seconds = Math.max(0, Math.ceil(msLeft / 1_000));

  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
}
```

Bileşen dekoratöründe şunu (104):

```ts
  imports: [FormsModule, FloatLabel, InputNumber, Message, SettlementPipe],
```

şununla:

```ts
  imports: [ButtonDirective, FormsModule, FloatLabel, InputNumber, Message, SettlementPipe],
```

F2'nin eklediği şunu:

```ts
  /** The server no longer knows the lock this rate was asked on — the parent marks it lapsed. */
  readonly lockRefused = output<string>();
```

şununla değiştir:

```ts
  /** The server no longer knows the lock this rate was asked on — the parent marks it lapsed. */
  readonly lockRefused = output<string>();

  /** When the held lock stops being sent, on this device's clock; null while none is held. */
  readonly lockDeadline = input<number | null>(null);

  /** The held lock is past that moment, or the server said so first. */
  readonly lockExpired = input(false);

  /** A renewal is in flight: the action spins and cannot be pressed twice. */
  readonly renewing = input(false);

  /**
   * The seller asked for a new rate. The parent renews: re-pricing a basket is not this control's
   * to do, and it has no basket.
   */
  readonly renewRequested = output<void>();

  /**
   * This device's clock, once a second. It turns what the screen says and asks the server nothing —
   * and it is read only while a lock is counting down, so it re-renders nothing otherwise.
   */
  private readonly now = toSignal(interval(1_000).pipe(map(() => Date.now())), {
    initialValue: Date.now(),
  });

  /** What is left of the held lock, or null: none held, or it has lapsed. */
  protected readonly timeLeft = computed(() => {
    const deadline = this.lockDeadline();

    return deadline === null || this.lockExpired() ? null : formatCountdown(deadline - this.now());
  });

  /** "Sepet kuru" while the figure is a lock's, "İşlem kuru" while it is the moment's. */
  protected readonly captionKey = computed(() =>
    this.rateLockId() === null ? 'rate.transaction' : 'rate.basket',
  );
```

**(c) `pure-gold-rate.html`.** Şunu (1-6):

```html
@if (isLoading()) {
  <div class="flex items-center justify-between gap-3">
    <span class="text-muted-color text-sm">{{ t('rate.transaction') }}</span>
    <span class="text-muted-color text-sm">{{ t('rate.loading') }}</span>
  </div>
} @else if (needsInput()) {
```

şununla değiştir:

```html
@if (isLoading()) {
  <div class="flex min-h-7 items-center justify-between gap-3">
    <span class="text-muted-color text-sm">{{ t(captionKey()) }}</span>
    <span class="text-muted-color text-sm">{{ t('rate.loading') }}</span>
  </div>
} @else if (needsInput()) {
```

Şunu (37-48):

```html
} @else {
  <div class="flex items-center justify-between gap-3">
    <span class="text-muted-color text-sm">{{ t('rate.transaction') }}</span>
    <span class="text-sm tabular-nums">
      {{ boardRate() | settlement: currency() }}
      <span class="text-muted-color">{{ t('rate.perGram') }}</span>
      @if (isShopRate()) {
        <span class="text-muted-color">· {{ t('rate.shopRate') }}</span>
      }
    </span>
  </div>
}
```

şununla değiştir:

```html
} @else {
  <!-- One row at 375 px: the caption, the figure, what is left of the lock and the way to renew it.
       `min-h-7` is the small icon button's own height, so the row — and the phone's bar under it —
       does not grow by a few pixels the moment a lock opens. The figures wrap under the caption
       rather than push the page sideways. -->
  <div class="flex min-h-7 items-center justify-between gap-3">
    <span class="text-muted-color shrink-0 text-sm">{{ t(captionKey()) }}</span>
    <span class="flex min-w-0 flex-wrap items-center justify-end gap-x-1.5 text-sm tabular-nums">
      <!-- Muted once the lock has lapsed: still the rate the basket was priced at, no longer one a
           fiş can be sealed at. The screen says "Kur eskidi" where "Tamamla" was. -->
      <span [class.text-muted-color]="lockExpired()">{{ boardRate() | settlement: currency() }}</span>
      <span class="text-muted-color">{{ t('rate.perGram') }}</span>
      @if (timeLeft(); as time) {
        <!-- The figure for the eye, the sentence for a screen reader: "8:42" read aloud is a time
             of day. -->
        <span class="text-muted-color" aria-hidden="true">· {{ time }}</span>
        <span class="sr-only">{{ t('rate.lockTimeLeft', { time }) }}</span>
        <!-- Icon-only: the row has no room for the words at 375 px, so they are the button's name. -->
        <button
          pButton
          type="button"
          severity="secondary"
          [text]="true"
          size="small"
          iconOnly
          [disabled]="renewing()"
          [attr.aria-label]="t('rate.renew')"
          (click)="renewRequested.emit()"
        >
          <i
            [class]="renewing() ? 'pi pi-spin pi-spinner' : 'pi pi-refresh'"
            aria-hidden="true"
          ></i>
        </button>
      }
    </span>
  </div>
}
```

`needsInput()` dalına dokunulmaz: besleme sessizken açılan kilit de sessizdir ve kasa kuru bugünkü gibi yazar.

**(c2) Ölü kalan "mağaza fiyatı" dalı silinir.** Görev B1'den beri `counter-rate` yalnız piyasayı cevaplar:
`source` ya `Feed` ya `null`, hiçbir zaman `Shop`. Yukarıdaki yeni şablonda `isShopRate()` dalı bu yüzden yok;
geride kalanlar da gider.

`pure-gold-rate.ts`'te şunu (174-175) sil:

```ts
  /** Whether the figure in force is the shop's own, which the read-out names. */
  protected readonly isShopRate = computed(() => this.quoted()?.source === 'Shop');
```

`pure-gold-rate.spec.ts`'te şunu (292-311):

```ts
describe('PureGoldRate — the rate the fiş is sealed at, not the feed alone', () => {
  // The finding this pins: the till read the feed while the fiş was sealed at the shop's own has
  // fiyatı, so "kalan ≈ x has" was worked out at one rate and written at another.
  it("reports the shop's own has fiyatı as the rate in force, and says whose it is", async () => {
    const fixture = await renderResolved({
      gramRate: 6800,
      source: 'Shop',
      asOf: null,
      lastKnown: null,
      lastKnownAsOf: null,
    });

    expect(fixture.componentInstance.rateInForce()).toBe(6800);
    expect(textOf(fixture)).toContain(formatMoney(6800, 'en-US', 'TRY'));
    expect(textOf(fixture)).toContain('rate.shopRate');
    // A figure in force needs no hand: the counter is not asked to type a rate the server ignores.
    expect(textOf(fixture)).not.toContain('rate.feedDown');
  });

  it('reports what the counter typed as the rate in force while nothing else is', async () => {
```

şununla değiştir:

```ts
describe('PureGoldRate — the rate in force', () => {
  it('reports what the counter typed as the rate in force while nothing else is', async () => {
```

`formatMoney` içe aktarımı dosyada başka bir testte kullanılmıyorsa o da silinir (`npm run lint` söyler).

Üç dil dosyasından `rate.shopRate` satırını sil (her birinde 2254. satır; tr metni ayrıca "dükkân" diyordu):

```json
  "rate.shopRate": "dükkân fiyatı",
```

```json
  "rate.shopRate": "the shop's price",
```

```json
  "rate.shopRate": "Ladenpreis",
```

Silindiğini gör:

```powershell
Select-String -Path src/angular/src/app -Pattern 'isShopRate', 'rate\.shopRate' -Recurse
Select-String -Path src/angular/public/assets/i18n/*.json -Pattern 'rate\.shopRate'
```

Beklenen: iki komutta da eşleşme yok.

**(d) `pos-screen.ts`.** Şunu (101-114):

```ts
import {
  type DraftItem,
  type DraftTender,
  fineGramsOf,
  kindOfItem,
  kindOfTender,
  type PieceArrival,
  tenderIcon,
  tenderTone,
  SaleDraft,
  settlesAtABank,
  TENDER_ORDER,
} from '../shared/sale-draft';
import { kindOfProduct, kindOfValuable } from '../shared/sale-kind';
```

şununla değiştir:

```ts
import {
  type Baskets,
  type DraftItem,
  type DraftTender,
  fineGramsOf,
  kindOfItem,
  kindOfTender,
  type PieceArrival,
  tenderIcon,
  tenderTone,
  SaleDraft,
  settlesAtABank,
  TENDER_ORDER,
} from '../shared/sale-draft';
import {
  LineNotRepriced,
  readShopPrices,
  renewalOf,
  type Renewal,
  type ShopPriceReader,
} from '../shared/rate-renewal';
import { kindOfProduct, kindOfValuable } from '../shared/sale-kind';
import { valuableQuery } from '../shared/valuable-quote';
```

`TenderEdit` arayüzünden (157-161) hemen sonra ekle:

```ts

/**
 * The question a rate renewal left open, and the basket it was asked about — both arrays exactly as
 * they stood when it was asked.
 */
interface PendingOffer extends Baskets {
  readonly renewal: Renewal;
}
```

Şunu (1275-1276):

```ts
  // ── Completing ───────────────────────────────────────────────────────
  protected readonly isCompleting = signal(false);
```

şununla değiştir:

```ts
  // ── Renewing the rate ────────────────────────────────────────────────

  /** True while a renewal is in flight — its button spins, and the fiş waits for it. */
  protected readonly isRenewing = signal(false);

  private readonly pendingOffer = signal<PendingOffer | null>(null);

  /**
   * The question a renewal left open — "yeni fiyat" or "eski fiyat kalsın" — or null.
   *
   * <p><b>About one basket, exactly.</b> The offer's figures and the lines it would move were worked
   * out for the basket as it stood. A line added, dropped or corrected since makes them an answer to
   * a question nobody is asking, so the offer is withdrawn the moment either basket is written —
   * compared by identity, which is what a write changes.</p>
   *
   * <p>Withdrawn is safe: the labels were renewed before the question was put, so an unanswered
   * offer is "eski fiyat kalsın", and the basket is consistent either way.</p>
   */
  private readonly rateOffer = computed(() => {
    const pending = this.pendingOffer();

    return pending !== null &&
      pending.items === this.draft.items() &&
      pending.tenders === this.draft.tenders()
      ? pending.renewal
      : null;
  });

  /** The two figures the offer's buttons carry, in the fiş's own money. */
  protected readonly rateOfferAmounts = computed(() => {
    const offer = this.rateOffer();

    return offer === null
      ? null
      : {
          moved: formatSettlement(offer.movedTotal, this.locale, this.draft.currency()),
          kept: formatSettlement(offer.keptTotal, this.locale, this.draft.currency()),
        };
  });

  /**
   * Reads the shop's own price for a line on a named lock — what a renewal re-prices the basket
   * from. Suppressed: a renewal that fails says so once, for the line that failed, not once per
   * request.
   */
  private readonly shopPrices: ShopPriceReader = {
    product: async (productId, rateLockId) =>
      (
        await lastValueFrom(
          this.productsApi.getProductById(productId, { rateLockId }, suppressErrors()),
        )
      ).price,
    valuable: async (ref, side, rateLockId) =>
      (
        await lastValueFrom(
          this.valuations.valueValuable(
            valuableQuery(ref, side, this.draft.currency(), rateLockId),
            suppressErrors(),
          ),
        )
      ).unitPrice,
  };

  /**
   * Renews the basket's rate: a new lock, every line's shop price read again on it, and the lines
   * still at their label either moved or asked about.
   *
   * <p><b>On a tap, never on a clock.</b> The lock lapsing turns the screen and asks the server
   * nothing; this is the only thing that does, and somebody pressed it.</p>
   *
   * <p><b>Nothing to ask where nothing moved.</b> If the lines at their label come to the same money
   * on the new lock, they are written back and "Tamamla" returns. Only a different total is a
   * question — the seller told the customer a figure, and whether it stands is theirs to say.</p>
   *
   * <p><b>The labels are renewed before the question is put.</b> So the basket is consistent while
   * the offer waits, and an offer that is withdrawn — see {@link rateOffer} — has already been
   * answered "eski fiyat kalsın".</p>
   *
   * <p><b>All or nothing.</b> A line that could not be read, or a basket that changed while its
   * prices were on their way, gives the new lock up again: the screen is back at "Kur eskidi" and the
   * same button is the way through. A renewal half done would seal old prices at a new rate without
   * anybody having been asked.</p>
   */
  protected async renewRate(): Promise<void> {
    if (this.isRenewing() || this.isCompleting()) return;

    this.isRenewing.set(true);
    this.pendingOffer.set(null);

    // Known once the new lock is in hand: a failure after that gives the lock up again.
    let rateLockId: string | null = null;

    try {
      rateLockId = await this.draft.rateLock.renew();

      const basket: Baskets = { items: this.draft.items(), tenders: this.draft.tenders() };
      const prices = await readShopPrices(
        basket,
        this.draft.currency(),
        rateLockId,
        this.shopPrices,
      );

      // The basket the prices were read for has to be the basket they are written to.
      if (basket.items !== this.draft.items() || basket.tenders !== this.draft.tenders()) {
        this.draft.rateLock.refuse(rateLockId);
        return;
      }

      const renewal = renewalOf(basket, prices);

      if (!renewal.changed) {
        this.draft.reprice(renewal.moved);
        return;
      }

      this.draft.reprice(renewal.kept);
      this.pendingOffer.set({
        renewal,
        items: this.draft.items(),
        tenders: this.draft.tenders(),
      });
    } catch (error) {
      if (rateLockId !== null) this.draft.rateLock.refuse(rateLockId);

      // The requests were suppressed, so this is the one report. A lock that would not open was
      // reported by the interceptor, and the basket is still "kur eskidi" — nothing was dropped.
      if (error instanceof LineNotRepriced) {
        this.toast.warn(this.t('rate.renewFailed', { line: error.line.label }));
      }
    } finally {
      this.isRenewing.set(false);
    }
  }

  /** "Yeni fiyat": the lines that stood at their label move to the new one. */
  protected acceptNewPrices(): void {
    const offer = this.rateOffer();
    if (offer === null) return;

    this.draft.reprice(offer.moved);
    this.pendingOffer.set(null);
  }

  /**
   * "Eski fiyat kalsın": nothing to write — the labels were renewed with the question. From here the
   * server's own price rules decide: a loss is asked of the owner, the floor refuses staff.
   */
  protected keepOldPrices(): void {
    this.pendingOffer.set(null);
  }

  // ── Completing ───────────────────────────────────────────────────────
  protected readonly isCompleting = signal(false);
```

Şunu (1313-1319):

```ts
  protected readonly canComplete = computed(
    () =>
      this.rateSatisfied() &&
      !this.residualUnpriceable() &&
      !this.entryPending() &&
      this.draft.canComplete(),
  );
```

şununla değiştir:

```ts
  protected readonly canComplete = computed(
    () =>
      this.rateSatisfied() &&
      !this.residualUnpriceable() &&
      !this.entryPending() &&
      // The rate first: a lapsed lock, a renewal in flight or an offer still unanswered each put
      // their own control where the button is, and none of them is a fiş that may be sealed.
      !this.draft.rateStale() &&
      !this.isRenewing() &&
      this.rateOffer() === null &&
      this.draft.canComplete(),
  );
```

`complete()` içinde, F2'nin bıraktığı şunu:

```ts
      // The basket's own lock — the snapshot every price in it was read from — so the fiş is sealed
      // at the rate its prices were told at. One is opened here only when the basket holds none that
      // is live. Inside the `try`, so an open that fails leaves the basket as it was and the button
      // usable again; the interceptor has already said why.
      rateLockId =
        this.draft.rateLock.liveId() ??
        (await lastValueFrom(this.valuations.openRateLock())).id;
```

şununla değiştir:

```ts
      // The basket's own lock — the snapshot every price in it was read from — so the fiş is sealed
      // at the rate its prices were told at. A lapsed one is not replaced here: that rejects, the
      // `catch` below sees a lapse, and the screen is already saying "Kur eskidi". Inside the `try`,
      // so an open that fails leaves the basket as it was and the button usable again.
      rateLockId = await this.draft.lockForSealing();
```

`catch` bloğundaki F2 satırı aynen kalır ve artık iki durumu da karşılar:

```ts
      if (recordLapse(this.draft.rateLock, rateLockId, error)) return;
```

Yerel süre dolumunda `rateLockId` hâlâ `null`'dır (kilit zaten işaretli); sunucu reddinde kimliği taşır ve
kilit burada işaretlenir. İki durumda da `draft.rateStale()` doğrudur, sepet aynen kalır, çift fiş oluşmaz.

**(e) `pos-screen.html`.** Şunu (F2'nin bıraktığı, 647-655):

```html
<ng-template #rate>
  <app-pure-gold-rate
    [currency]="draft.currency()"
    [(enteredRate)]="enteredPureGoldRate"
    [rateLockId]="draft.rateLock.id()"
    (rateInForceChange)="goldRateInForce.set($event)"
    (lockRefused)="draft.rateLock.refuse($event)"
    idPrefix="posSaleRate"
  />
</ng-template>
```

şununla değiştir:

```html
<ng-template #rate>
  <app-pure-gold-rate
    [currency]="draft.currency()"
    [(enteredRate)]="enteredPureGoldRate"
    [rateLockId]="draft.rateLock.id()"
    [lockDeadline]="draft.rateLock.deadline()"
    [lockExpired]="draft.rateLock.expired()"
    [renewing]="isRenewing()"
    (rateInForceChange)="goldRateInForce.set($event)"
    (lockRefused)="draft.rateLock.refuse($event)"
    (renewRequested)="renewRate()"
    idPrefix="posSaleRate"
  />
</ng-template>
```

Şunu (727-738):

```html
<ng-template #completeButton>
  <button
    pButton
    type="button"
    class="w-full"
    [disabled]="!canComplete() || isCompleting()"
    (click)="complete()"
  >
    <i [class]="isCompleting() ? 'pi pi-spin pi-spinner' : 'pi pi-check'" aria-hidden="true"></i>
    <span>{{ t('sale.complete') }}</span>
  </button>
</ng-template>
```

şununla değiştir:

```html
<!-- Where "Tamamla" is, the rate comes first: an offer still unanswered, then a lapsed lock, and
     only then the fiş. One slot, so the bar never shows a way to seal beside a reason it cannot. -->
<ng-template #completeButton>
  @if (rateOfferAmounts(); as amounts) {
    <!-- Two full-width buttons, one above the other: each carries its own figure, and
         "Eski fiyat ₺21.233,14 kalsın" does not fit half of 375 px. The new price is the filled
         one — it is the shop's own on the lock the fiş will be sealed on — and keeping the old one
         is a choice the seller makes on purpose. -->
    <div class="flex flex-col gap-2">
      <p class="text-muted-color text-sm">{{ t('rate.priceMoved') }}</p>
      <button pButton type="button" class="w-full" (click)="acceptNewPrices()">
        <i class="pi pi-refresh" aria-hidden="true"></i>
        <span class="tabular-nums">{{ t('rate.newPrice', { amount: amounts.moved }) }}</span>
      </button>
      <button
        pButton
        type="button"
        severity="secondary"
        [outlined]="true"
        class="w-full"
        (click)="keepOldPrices()"
      >
        <span class="tabular-nums">{{ t('rate.keepOldPrice', { amount: amounts.kept }) }}</span>
      </button>
    </div>
  } @else if (draft.rateStale()) {
    <!-- The reason and the way out on one row. An icon with the words: colour alone never says it. -->
    <div class="flex items-center gap-3">
      <span class="text-accent-warn flex shrink-0 items-center gap-1.5 text-sm font-medium">
        <i class="pi pi-clock" aria-hidden="true"></i>
        {{ t('rate.lockExpired') }}
      </span>
      <button
        pButton
        type="button"
        class="min-w-0 flex-1"
        [disabled]="isRenewing()"
        (click)="renewRate()"
      >
        <i
          [class]="isRenewing() ? 'pi pi-spin pi-spinner' : 'pi pi-refresh'"
          aria-hidden="true"
        ></i>
        <span>{{ t('rate.renew') }}</span>
      </button>
    </div>
  } @else {
    <button
      pButton
      type="button"
      class="w-full"
      [disabled]="!canComplete() || isCompleting()"
      (click)="complete()"
    >
      <i [class]="isCompleting() ? 'pi pi-spin pi-spinner' : 'pi pi-check'" aria-hidden="true"></i>
      <span>{{ t('sale.complete') }}</span>
    </button>
  }
</ng-template>
```

Aynı şablon telefonun sabit çubuğunda (`pos-screen.html:526`) ve masaüstündeki fiş kolonunda (419) kullanılır;
çubuğun yüksekliği `ResizeObserver`'la ölçüldüğü için (`pos-screen.ts:564-580`) iki düğmeli durum sepet
satırlarını örtmez.

**(f) i18n.** Üç dosyada da F2'nin eklediği `"rate.renewFirst": …` satırının hemen altına eklenir.

`tr-TR.json`:

```json
  "rate.basket": "Sepet kuru",
  "rate.renew": "Kuru yenile",
  "rate.lockExpired": "Kur eskidi",
  "rate.lockTimeLeft": "Kalan süre {{time}}",
  "rate.newPrice": "Yeni fiyat {{amount}}",
  "rate.keepOldPrice": "Eski fiyat {{amount}} kalsın",
  "rate.priceMoved": "Yeni kurda etiket fiyatındaki satırların toplamı değişti.",
  "rate.renewFailed": "{{line}} yeni kurdan fiyatlanamadı. Tekrar dene ya da satırı çıkar.",
```

`en-US.json`:

```json
  "rate.basket": "Basket rate",
  "rate.renew": "Renew rate",
  "rate.lockExpired": "Rate expired",
  "rate.lockTimeLeft": "Time left {{time}}",
  "rate.newPrice": "New price {{amount}}",
  "rate.keepOldPrice": "Keep old price {{amount}}",
  "rate.priceMoved": "At the new rate, the lines at their label price come to a different total.",
  "rate.renewFailed": "{{line}} could not be priced at the new rate. Try again or remove the line.",
```

`de-DE.json`:

```json
  "rate.basket": "Warenkorbkurs",
  "rate.renew": "Kurs erneuern",
  "rate.lockExpired": "Kurs abgelaufen",
  "rate.lockTimeLeft": "Verbleibende Zeit {{time}}",
  "rate.newPrice": "Neuer Preis {{amount}}",
  "rate.keepOldPrice": "Alten Preis {{amount}} behalten",
  "rate.priceMoved": "Zum neuen Kurs ergeben die Zeilen zum Etikettpreis eine andere Summe.",
  "rate.renewFailed": "{{line}} konnte zum neuen Kurs nicht bepreist werden. Erneut versuchen oder die Zeile entfernen.",
```

- [ ] **Step 4: Geçtiğini gör**

```powershell
cd src/angular
npx ng test --watch=false --include=src/app/features/pos
npm run lint
npx ng build --output-path <scratch>/ngbuild
```

Beklenen: `sale-draft.spec.ts`'te 3 yeni test, `pure-gold-rate.spec.ts`'te `formatCountdown` (6 satır) ve
"Sepet kuru" bloğu (5 test) geçer; mevcut testler yeşil; lint temiz (şablon erişilebilirlik kuralları dahil:
ikon düğmesinin adı `aria-label`'dadır); derleme başarılı. 375×667'deki görünüm Görev 14 Senaryo B'de
doğrulanır.

- [ ] **Step 5: Commit**

```bash
git add src/angular/src/app/features/pos/shared/sale-draft.ts src/angular/src/app/features/pos/shared/sale-draft.spec.ts src/angular/src/app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.ts src/angular/src/app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.html src/angular/src/app/features/pos/pos-screen/pure-gold-rate/pure-gold-rate.spec.ts src/angular/src/app/features/pos/pos-screen/pos-screen.ts src/angular/src/app/features/pos/pos-screen/pos-screen.html src/angular/public/assets/i18n/tr-TR.json src/angular/public/assets/i18n/en-US.json src/angular/public/assets/i18n/de-DE.json
git commit -m "feat(pos): the basket's rate with its time left, and a lapsed rate is renewed by a tap" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Görev F5: Hızlı satış kendi kilidinde fiyatlar ve mühürler

Dialogun kendi kilidi olur (`RateLockHolder`, F1). "Anlık fiyat" her dokunuşta yeni kilit açar ve fiyatı o
kilitle ister; `send()` aynı kimliği gönderir. Kilit yoksa (fiyat elle yazıldı) `send()` önce bir tane açar.
Kilit dolduysa (yerel sayaç ya da sunucunun reddi) dialog yeni kilit açar ve anlık fiyatı yeniden ister:
kutudaki rakam anlık fiyattıysa ve değiştiyse yeni rakam kutuya yazılır, satıcıya söylenir ve satış **onun
ikinci dokunuşunu bekler**. Elle yazılan rakama dokunulmaz.

F0'ın `send()` içine koyduğu "gönderirken kilit aç" satırları bu görevde kalkar.

**Files:**
- Modify: `src/angular/src/app/features/products/quick-sale-dialog/quick-sale-dialog.ts:1-40, 99-104, 185-209, 236-306` (F0'ın bıraktığı hal)
- Modify: `src/angular/src/app/features/products/quick-sale-dialog/quick-sale-dialog.html:50-54`
- Modify: `src/angular/public/assets/i18n/tr-TR.json:1597`, `en-US.json:1597`, `de-DE.json:1597`
- Test: yok (aşağıda)

**Interfaces:**
- Consumes: `RateLockHolder`, `recordLapse` (`@shared/pricing/rate-lock`, F1);
  `ProductsService.getProductById(id, { rateLockId })`; `ValuationsService.openRateLock()`.
- Produces: yok (bileşenin dışa açık girişi ve çıkışı değişmez).

- [ ] **Step 1: Failing spec'i yaz**

Bu dialogun spec'i yok (`quick-sale-dialog/` altında yalnız `.ts` ve `.html`) ve bu görev yenisini yazmaz:
dialogun kilit kuralı `RateLockHolder`'ındır ve F1'de testlidir (yeni kilit, paylaşılan açılış, süre dolumu,
sunucu reddi, başarısız yenilemede eski durumun korunması). Burada kalan, o kuralın üç çağrıya bağlanmasıdır;
davranış Görev 14 Senaryo D'de tarayıcıda doğrulanır.

- [ ] **Step 2: Kırıldığını gör**

Geçerli değil (yeni test yok). Başlamadan önce tabanın yeşil olduğunu gör:

```powershell
cd src/angular
npx ng test --watch=false
```

Beklenen: yeşil.

- [ ] **Step 3: Uygula**

`quick-sale-dialog.ts`, şunu (1-11):

```ts
import {
  Component,
  computed,
  inject,
  input,
  LOCALE_ID,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
```

şununla değiştir:

```ts
import {
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  LOCALE_ID,
  linkedSignal,
  model,
  output,
  signal,
  untracked,
} from '@angular/core';
```

Şunu (29-33):

```ts
import { CustomerPicker } from '@shared/customers/customer-picker/customer-picker';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { BelowCostDialog, belowCostLosses, type BelowCostLine } from '@shared/pricing';
import { AppDialog } from '@shared/ui';
import { defaultDrawerId } from '@shared/valuables/default-drawer';
```

şununla değiştir:

```ts
import { CustomerPicker } from '@shared/customers/customer-picker/customer-picker';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { formatMoney } from '@shared/money';
import { BelowCostDialog, belowCostLosses, type BelowCostLine } from '@shared/pricing';
import { RateLockHolder, recordLapse } from '@shared/pricing/rate-lock';
import { AppDialog } from '@shared/ui';
import { defaultDrawerId } from '@shared/valuables/default-drawer';
```

Şunu (F0'ın bıraktığı, 99-105):

```ts
  private readonly sales = inject(SalesService);
  private readonly products = inject(ProductsService);
  private readonly valuations = inject(ValuationsService);
  private readonly vaultsApi = inject(VaultsService);
  private readonly rememberedDrawer = inject(RememberedDrawer);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();
```

şununla değiştir:

```ts
  private readonly sales = inject(SalesService);
  private readonly products = inject(ProductsService);
  private readonly valuations = inject(ValuationsService);
  private readonly vaultsApi = inject(VaultsService);
  private readonly rememberedDrawer = inject(RememberedDrawer);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  /**
   * The rate snapshot the price in the box was read on, and the one the fiş is sealed on.
   *
   * <p>The dialog's own, for the till's reason: "anlık fiyat" used to be worked out at the rate of
   * the tap and the fiş sealed at the rate of the press, seconds of market apart. One lock for both,
   * and the piece is sold at the rate its price was told at.</p>
   *
   * <p>One opening of the dialog, one lock — released as it closes; see the constructor.</p>
   */
  private readonly rateLock = new RateLockHolder(() =>
    lastValueFrom(this.valuations.openRateLock()),
  );

  constructor() {
    // A price read for the last customer must not be what the next one is sealed on. `untracked`
    // because releasing writes the holder's own signals.
    effect(() => {
      if (!this.visible()) untracked(() => this.rateLock.release());
    });

    // The holder counts its lock down on a timer; a screen that is left takes it along.
    inject(DestroyRef).onDestroy(() => this.rateLock.release());
  }
```

Şunu (185-209):

```ts
  /** True while the live price is being fetched — the button spins and cannot be pressed twice. */
  protected readonly fetchingPrice = signal(false);

  /**
   * Fills in the list price as the server prices it right now.
   *
   * <p><b>Fetched on the tap, not taken from the page.</b> The price the product screen loaded with
   * was worked out from the rate at that moment, and a screen left open at the counter goes on showing
   * it while gold moves. A button called "anlık" has to mean now: the server prices the piece on every
   * read from its current rates, so asking again is what makes the figure live.</p>
   *
   * <p>Not suppressed: the dialog has no inline state for a failed read, so the interceptor's toast is
   * the report and the box keeps whatever it held.</p>
   */
  protected async fillLivePrice(): Promise<void> {
    this.fetchingPrice.set(true);
    try {
      const product = await lastValueFrom(this.products.getProductById(this.productId()));
      this.sale.set({ salePrice: product.price });
    } catch {
      // Reported by the interceptor; nothing to undo here.
    } finally {
      this.fetchingPrice.set(false);
    }
  }
```

şununla değiştir:

```ts
  /** True while the live price is being fetched — the button spins and cannot be pressed twice. */
  protected readonly fetchingPrice = signal(false);

  /**
   * The live price the box was last filled with, or null while the seller typed the figure
   * themselves. What tells a price the lock stands behind from one somebody agreed: only the first
   * is read again when the lock runs out.
   */
  private readonly livePrice = linkedSignal<boolean, number | null>({
    source: this.visible,
    computation: () => null,
  });

  /**
   * The new live price a lapsed lock left in the box, until the seller has acted on it — what the
   * notice under the field says. Null otherwise.
   */
  private readonly priceRenewed = linkedSignal<boolean, number | null>({
    source: this.visible,
    computation: () => null,
  });

  /** {@link priceRenewed}, in the fiş's own money — the notice's one figure. */
  protected readonly priceRenewedLabel = computed(() => {
    const price = this.priceRenewed();

    return price === null ? null : formatMoney(price, this.locale, this.currency());
  });

  /**
   * Fills in the list price as the server prices it right now.
   *
   * <p><b>Fetched on the tap, not taken from the page.</b> The price the product screen loaded with
   * was worked out from the rate at that moment, and a screen left open at the counter goes on showing
   * it while gold moves. A button called "anlık" has to mean now: every tap opens a new rate lock and
   * the price is read on it — and the fiş is then sealed on that same lock, so the piece sells at the
   * rate this figure was worked out from.</p>
   *
   * <p>Not suppressed: the dialog has no inline state for a failed read, so the interceptor's toast is
   * the report and the box keeps whatever it held.</p>
   */
  protected async fillLivePrice(): Promise<void> {
    this.fetchingPrice.set(true);
    this.priceRenewed.set(null);

    try {
      const rateLockId = await this.rateLock.renew();
      const price = await this.readLivePrice(rateLockId);

      this.livePrice.set(price);
      this.sale.set({ salePrice: price });
    } catch {
      // Reported by the interceptor; nothing to undo here.
    } finally {
      this.fetchingPrice.set(false);
    }
  }

  private async readLivePrice(rateLockId: string): Promise<number> {
    const product = await lastValueFrom(
      this.products.getProductById(this.productId(), { rateLockId }),
    );

    return product.price;
  }

  /**
   * The lock this fiş is sealed on — or null when the live price moved under a lapsed lock, and the
   * seller has to see the new figure before anything is sold.
   *
   * <p>The lock in hand while it is live. Otherwise a new one: there was none because the price was
   * typed by hand, or the one behind "anlık fiyat" has run out. In the second case the price is read
   * again on the new lock — see {@link movedOn}.</p>
   *
   * <p>All or nothing, as at the till: a price that could not be read again gives the new lock up,
   * so the next press starts over rather than selling the old figure at the new rate unasked.</p>
   */
  private async lockToSealOn(): Promise<string | null> {
    const live = this.rateLock.liveId();
    if (live !== null) return live;

    const rateLockId = await this.rateLock.renew();

    try {
      return (await this.movedOn(rateLockId)) ? null : rateLockId;
    } catch (error) {
      this.rateLock.refuse(rateLockId);
      throw error;
    }
  }

  /**
   * Reads the live price again on a new lock and, if the box held the old one and it moved, writes
   * the new figure in and says so. True when it did.
   *
   * <p><b>A figure the seller typed is theirs.</b> There is no live price behind it to read again,
   * so it is never touched — the same rule the till keeps for a price somebody argued.</p>
   */
  private async movedOn(rateLockId: string): Promise<boolean> {
    const was = this.livePrice();
    if (was === null || this.sale().salePrice !== was) return false;

    const now = await this.readLivePrice(rateLockId);
    this.livePrice.set(now);

    if (now === was) return false;

    this.sale.set({ salePrice: now });
    this.priceRenewed.set(now);
    return true;
  }
```

`send()`'in docblock'unda şunu (230-235):

```ts
  /**
   * One cash fiş for one piece, sent at most twice: plainly, then with the loss agreed to.
   *
   * <p>The cash tender is the price itself — on a money tender the quantity is the amount and the
   * unit price is 1 — so the fiş settles in full and leaves nothing on any account.</p>
   */
```

şununla değiştir:

```ts
  /**
   * One cash fiş for one piece, sent at most twice: plainly, then with the loss agreed to.
   *
   * <p>The cash tender is the price itself — on a money tender the quantity is the amount and the
   * unit price is 1 — so the fiş settles in full and leaves nothing on any account.</p>
   *
   * <p><b>Sealed on the dialog's lock</b>, the one "anlık fiyat" read its price on. When that lock
   * has run out — here, or on the server while the fiş was on its way — the price is read again on a
   * new one, and if it moved nothing is sold: the box holds the new figure, the notice says so, and
   * the seller presses again.</p>
   */
```

`send()` içinde, F0'ın bıraktığı şunu:

```ts
    if (acceptLoss) this.resending.set(true);

    // The rate snapshot this fiş is sealed on, opened as it is sent — the server refuses a fiş that
    // names none.
    let rateLockId: string;
    try {
      rateLockId = (await lastValueFrom(this.valuations.openRateLock())).id;
    } catch {
      // Reported by the interceptor. Empty rather than an error on the form, for `submitToApi`'s own
      // reason: an error would leave the form invalid and the next press of "Nakit Sat" dead.
      this.resending.set(false);
      return [];
    }

    const command: CompleteSaleDocumentCommand = {
```

şununla değiştir:

```ts
    if (acceptLoss) this.resending.set(true);
    this.priceRenewed.set(null);

    let sealOn: string | null;
    try {
      sealOn = await this.lockToSealOn();
    } catch {
      // Reported by the interceptor. Empty rather than an error on the form, for `submitToApi`'s own
      // reason: an error would leave the form invalid and the next press of "Nakit Sat" dead.
      this.resending.set(false);
      return [];
    }

    // The live price moved under a lapsed lock. The box holds the new figure now, and nothing is
    // sold until the seller has seen it and pressed again.
    if (sealOn === null) {
      this.resending.set(false);
      return [];
    }

    const rateLockId = sealOn;

    const command: CompleteSaleDocumentCommand = {
```

`price` bu noktadan önce okunmuştu (`const price = this.sale().salePrice!;`); kilit dolmuşsa satış burada
durduğu için eski rakamla komut kurulmaz, kilit canlıysa rakam değişmemiştir.

Şunu (285-298):

```ts
    let losses: BelowCostLine[] | null = null;
    const failure = await submitToApi(
      field,
      (o) => this.sales.completeSale(command, o),
      (error) => {
        const reported = belowCostLosses(error);
        if (reported && !acceptLoss) {
          losses = reported.map((loss) => ({ ...loss, label: this.productLabel() }));
        }
      },
    );

    this.resending.set(false);
    this.belowCost.set(losses);
```

şununla değiştir:

```ts
    let losses: BelowCostLine[] | null = null;
    let lapsed = false;
    const failure = await submitToApi(
      field,
      (o) => this.sales.completeSale(command, o),
      (error) => {
        // The server gave the lock up first: it restarted, or its ten minutes ran out before ours.
        // No fiş was written, and the interceptor has said why.
        if (recordLapse(this.rateLock, rateLockId, error)) {
          lapsed = true;
          return;
        }

        const reported = belowCostLosses(error);
        if (reported && !acceptLoss) {
          losses = reported.map((loss) => ({ ...loss, label: this.productLabel() }));
        }
      },
    );

    if (lapsed) {
      // Asked again at once rather than on the next press, so the seller sees what the piece costs
      // on the new lock before deciding to press at all.
      try {
        await this.lockToSealOn();
      } catch {
        // Reported by the interceptor; the next press tries again.
      }
    }

    this.resending.set(false);
    this.belowCost.set(losses);
```

`quick-sale-dialog.html`, şunu (50-54):

```html
      <app-field-error
        [field]="saleForm.salePrice"
        [label]="t('productDetail.quickSale.priceLabel')"
      />
    </div>
```

şununla değiştir:

```html
      <app-field-error
        [field]="saleForm.salePrice"
        [label]="t('productDetail.quickSale.priceLabel')"
      />

      <!-- The price in the box is not the one the seller pressed on: the lock behind it ran out and
           the piece costs something else on the new one. Said under the figure it replaced, and
           nothing is sold until they press again. -->
      @if (priceRenewedLabel(); as amount) {
        <p-message severity="warn" size="small">{{
          t('productDetail.quickSale.priceRenewed', { amount })
        }}</p-message>
      }
    </div>
```

i18n: üç dosyada da `"productDetail.quickSale.priceLabel": …` satırının (1597) hemen altına eklenir.

`tr-TR.json`:

```json
  "productDetail.quickSale.priceRenewed": "Kur yenilendi. Anlık fiyat artık {{amount}}; uygunsa yeniden sat.",
```

`en-US.json`:

```json
  "productDetail.quickSale.priceRenewed": "The rate was renewed. The live price is now {{amount}}; sell again if that is right.",
```

`de-DE.json`:

```json
  "productDetail.quickSale.priceRenewed": "Der Kurs wurde erneuert. Der aktuelle Preis ist jetzt {{amount}}; wenn er passt, erneut verkaufen.",
```

- [ ] **Step 4: Geçtiğini gör**

```powershell
cd src/angular
npx ng test --watch=false
npm run lint
npx ng build --output-path <scratch>/ngbuild
```

Beklenen: testler yeşil, lint temiz, derleme başarılı. Son kontrol, `openRateLock`'un artık yalnız iki kilit
sahibinden çağrıldığını gösterir:

```powershell
Get-ChildItem src/app -Recurse -Filter *.ts -Exclude *.spec.ts |
  Where-Object { $_.FullName -notmatch '\\core\\api\\' } |
  Select-String -Pattern '\.openRateLock\(' | Select-Object Path, LineNumber
```

Beklenen: tam iki satır: `pos-screen.ts` (`SaleDraft`'a verilen açıcı) ve `quick-sale-dialog.ts`
(`RateLockHolder`'a verilen açıcı).

- [ ] **Step 5: Commit**

```bash
git add src/angular/src/app/features/products/quick-sale-dialog/quick-sale-dialog.ts src/angular/src/app/features/products/quick-sale-dialog/quick-sale-dialog.html src/angular/public/assets/i18n/tr-TR.json src/angular/public/assets/i18n/en-US.json src/angular/public/assets/i18n/de-DE.json
git commit -m "feat(products): the quick sale prices and seals on one rate lock" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---


### Görev 13: Dokümanlar ve Değerleme Ayarları'ndaki açıklama

Kod artık şunu yapıyor: fiş piyasadan ve sepetin kilidinden mühürlenir, mağaza kuru yalnız stoku sayar.
Dokümanlar ve ayar ekranındaki üç metin hâlâ tersini söylüyor.

**Files:**
- Modify: `docs/pos/VALUABLES-AND-VALUATION.md` (§ 3b sonu, yeni § 3c, "Tenant Rates" sonu, "The shop's own has price")
- Modify: `docs/pos/POS-SALES-SYSTEM.md` ("What a fiş earned" → per-leg tablosu)
- Modify: `docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md` (has fiyatı paragrafı)
- Modify: `.claude/rules/backend.md` (pipeline sırası)
- Modify: `src/angular/public/assets/i18n/tr-TR.json`, `en-US.json`, `de-DE.json` (üç anahtar)

**Interfaces:**
- Consumes: Görev B1–F5'in bıraktığı davranış. Kod değişmez.

- [ ] **Step 1: `VALUABLES-AND-VALUATION.md` § 3b: önizleme ve yazım tek kopyadan**

Şu paragrafı (bugün satır 162–168):

```markdown
**The preview and the write read one board.** The till asks `GET /api/Valuations/counter-rate`
(`GetCounterRateQuery`), which answers off `Valuer.BoardAsync` — the board `CompleteSaleDocumentCommand`
seals from: the shop's own has fiyatı for today, else the feed's has rate. They used to come apart twice
over. First the POS previewed the conversion off a 24K *bar* quote's ask while the handler wrote it off
the *has* bid — 0.6% apart, so a 100.000 TL residual read out loud as **13,981 g** and landed in the ledger
as **14,069 g**. Then the till asked the feed alone while the fiş was sealed at the shop's own has fiyatı,
and asked the counter to type a rate in an outage that figure already covered.
```

şununla değiştir:

```markdown
**The preview and the write read one snapshot.** The till asks `GET /api/Valuations/counter-rate`
(`GetCounterRateQuery`) with its basket's rate lock, and `CompleteSaleDocumentCommand` seals on that same
lock: the feed's has rate as it stood when the basket was first priced (§ 3c). They used to come apart
three times over. First the POS previewed the conversion off a 24K *bar* quote's ask while the handler
wrote it off the *has* bid — 0.6% apart, so a 100.000 TL residual read out loud as **13,981 g** and landed
in the ledger as **14,069 g**. Then the till asked the feed alone while the fiş was sealed at the shop's
own has fiyatı. Last, the preview was worked out when the screen was drawn and the write when "Tamamla"
was tapped, seconds of market apart.
```

Ve şu paragrafı (bugün satır 174–176):

```markdown
The preview is still only a preview — the handler reads the board again at completion, because a rate the
client sent would record what the shop was *told* it was quoted. What is guaranteed is the **source**,
not the instant.
```

şununla değiştir:

```markdown
The preview and the write are now one figure, because both read the basket's rate lock. A rate the client
sent is still never accepted — it would record what the shop was *told* it was quoted. The till sends the
lock's id, and the figure is the server's own copy.
```

- [ ] **Step 2: `VALUABLES-AND-VALUATION.md`: yeni § 3c**

`### 4. Quantity is always positive` başlığının hemen üstüne ekle:

```markdown
### 3c. A basket is priced and sealed on one rate lock

**One snapshot per basket.** The first pricing action on an empty basket — a scan, a counter tray or a
line dialog opening — asks `POST /api/Valuations/rate-locks`, and the server keeps the exchange-rate snapshot that
request read under an id for `ExchangeRate:RateLockMinutes` (10). Every price the till then asks for
carries the id (`scanProduct`, `getProductById`, `valueValuable`, `getPriceBoard`, `getCounterRate`), and
so does `CompleteSaleDocumentCommand`, which is refused without one. `RateLockBehaviour` pins the request's
`IExchangeRateService` to the locked snapshot before the handler runs, so no handler knows a lock exists:
the label, the standard values, the cost, the has rates and the fixed-cost conversions all read one copy.

**Why.** A label used to be priced when the piece was scanned and the fiş sealed when "Tamamla" was
tapped. Has altın moves every few seconds: prod fiş `2026-00001` was priced at 6.645,74 and sealed at
6.647,03, so a 0%-margin sale reported −0,001 has and asked the owner to confirm a ₺4,12 loss. On one
snapshot the fiş's rate reproduces its own prices.

**The rate never comes from the client.** The till carries an id; the figures are the server's own copy.
An unknown or expired id is `RateLock.Expired` (409) — which is also what a restart looks like, since the
locks live in process memory (`RateLocks`, shaped after `PriceScreenPairings`).

**A price may be kept; a rate may not.** Past the ten minutes the till renews the lock on a tap, re-reads
the shop's prices on it and, only if the total of the lines still at their label moved, offers "Yeni
fiyat" or "Eski fiyat kalsın". Keeping the old price keeps the money; the fiş is still sealed on the new
lock, so its profit says what honouring the quote cost. Nothing in a basket re-prices by itself, and a
hand-typed price is never touched.

```

- [ ] **Step 3: `VALUABLES-AND-VALUATION.md`: çarpanın karşılaştığı iki has rakamı**

Şu paragrafı (bugün satır 536–541):

```markdown
**A çarpan meets two has figures, and the screen names both.** A **price** is always çarpan × the
feed's live has altın **alış (bid)** — `ValuationService`, never the satış, never the `KULCEALTIN` bar,
and never the shop's has fiyatı: trading at the live Harem rate is the product. The **has count** — a
fiş's has equivalent and profit, the drawer's has value — is `Valuer`'s, measured at the shop's own
günün has fiyatı when it has one: the figure the owner fixes in the morning so the evening's has
turnover does not move with the market. The sarrafiye price preview reads the feed for that reason.
```

şununla değiştir:

```markdown
**A çarpan meets two has figures, and the screen names both.** A **price** is always çarpan × the
feed's live has altın **alış (bid)** — `ValuationService`, never the satış, never the `KULCEALTIN` bar,
and never the shop's has fiyatı: trading at the live Harem rate is the product. **A fiş's has count** —
its has equivalent, its profit, its loss check — is measured at that same feed rate, on the basket's
rate lock (`Valuer.DocumentBoardAsync`). **The has value of what the shop holds** — the drawer's, and
Varlıklarım's — is `Valuer.HoldingsBoardAsync`, measured at the shop's own günün has fiyatı when it has
one. The sarrafiye price preview reads the feed for the first reason.
```

- [ ] **Step 4: `VALUABLES-AND-VALUATION.md`: mağaza kurunun kuralları**

"The shop's own has price" bölümünde şu satırları (bugün 547–553):

```markdown
`TenantFineRate` is **günün has fiyatı**: the figure the owner sets in the morning, per metal and per
currency — "bugün has 7.000". Two rules, both the owner's (2026-09):

- **It never prices anything.** Alış and satış always come off the live feed (`ValuationService`); the
  shop trades at the Harem rate, which is the product.
- **It counts the day's has.** A fiş's has equivalent, its profit and the drawer's has value are measured
  at it (`Valuer`), so the evening's "how much has did we turn" does not move with the market.
```

şununla değiştir:

```markdown
`TenantFineRate` is **günün has fiyatı**: the figure the owner sets in the morning, per metal and per
currency — "bugün has 7.000". Three rules, all the owner's (2026-09; the second reversed 2026-10-03):

- **It never prices anything.** Alış and satış always come off the live feed (`ValuationService`); the
  shop trades at the Harem rate, which is the product.
- **It never counts a fiş.** A fiş is where profit and loss are decided, so everything on it runs on one
  rate, the market's: its label, its loss check, the has its money counts for, and a debt carried in
  grams. Sealed at the shop's figure instead, a fiş's profit was the margin plus the gap between two
  rates, and the label the till printed could sit under the floor the server enforced.
- **It counts what the shop holds.** The drawer's has value (Kasa), Varlıklarım and a transfer's has are
  measured at it (`Valuer.HoldingsBoardAsync`): 100.000 ₺ in the drawer is one has figure, not a patchwork
  of whatever rate each fiş happened to be rung at.
```

- [ ] **Step 5: `VALUABLES-AND-VALUATION.md`: kaynakların sırası**

Şu satırları (bugün 566–567 ve 579–585):

```markdown
**Where it sits among the sources.** `PureGoldRateSource` names three, in order of authority for the has
count:
```

```markdown
**Composed in one place.** `FineGramRates` answers what the market said, or what the counter typed in its
silence, and knows nothing of the shop's row; `Valuer` lays the shop's board over it, where the shop's
çarpanları are already composed.

**Both registers, through one door.** `IExchangeRateService.GetMetalGramRateAsync` answers for has altın
and has gümüş alike, so `FineGramRates` covers both, and a shop that sets its own figures can still count
has during a feed outage.
```

sırasıyla şunlarla değiştir:

```markdown
**Where it sits among the sources.** `PureGoldRateSource` names three. On a fiş only `Feed` and `Entered`
ever appear; `Shop` outranks both for the has value of holdings, and nowhere else:
```

```markdown
**Composed in one place.** `FineGramRates` answers what the market said, or what the counter typed in its
silence, and knows nothing of the shop's row; `Valuer` lays the shop's board over it for holdings
(`HoldingsBoardAsync`), where the shop's çarpanları are already composed, and leaves it off for a
document (`DocumentBoardAsync`).

**Both registers, through one door.** `IExchangeRateService.GetMetalGramRateAsync` answers for has altın
and has gümüş alike, so `FineGramRates` covers both, and a shop that sets its own figures can still value
its drawer during a feed outage. A fiş cannot lean on that figure: in the feed's silence a gold fiş takes
the rate the counter types, and a silver fiş reports no profit.
```

- [ ] **Step 6: `POS-SALES-SYSTEM.md`: bacak başına has tablosu**

Şu satırı (bugün 403–404):

```markdown
**Per-leg has value** (`FineValuation`, pure — no rate fetched, no tenant read; every leg of one
document is measured against one `ValuationBoard` snapshot, read once by `Valuer`):
```

şununla değiştir:

```markdown
**Per-leg has value** (`FineValuation`, pure — no rate fetched, no tenant read; every leg of one
document is measured against one `ValuationBoard`, built by `Valuer.DocumentBoardAsync` from the basket's
rate lock — see `VALUABLES-AND-VALUATION.md` § 3c):
```

Ve tablonun şu satırını (bugün 412):

```markdown
| Cash | Amount ÷ the fiş's own metal rate — the shop's own has fiyatı where it has set one, otherwise has altın (`HAS_ALTIN`/`HAS_USD`/`HAS_EUR`) on a gold fiş and has gümüş (`GUMUS_TL`/`XAG_USD`/`XAG_EUR`) on a silver one |
```

şununla değiştir:

```markdown
| Cash | Amount ÷ the fiş's own metal rate on the basket's rate lock — has altın (`HAS_ALTIN`/`HAS_USD`/`HAS_EUR`) on a gold fiş and has gümüş (`GUMUS_TL`/`XAG_USD`/`XAG_EUR`) on a silver one. Never the shop's own has fiyatı, which counts holdings only |
```

- [ ] **Step 7: `EXCHANGE-RATE-CONTRACT.md`: has fiyatı paragrafı**

Şu paragrafı (bugün satır 61–64):

```markdown
**Dükkânın kendi has fiyatı beslemeyi geçer.** `TenantFineRate` bir satır taşıyorsa o metal ve para
birimi için besleme okunmaz; satır silinince yine beslemeye dönülür. Fişte elle girilen kur ise yalnız
beslemenin sustuğu anda geçerlidir — biri dükkân sahibinin kararı, öbürü tezgâhtaki kişinin çaresi, ve
ikisinin yetkisi aynı değil (`PureGoldRateSource`).
```

şununla değiştir:

```markdown
**Mağazanın kendi has fiyatı yalnız stoku sayar.** `TenantFineRate` bugün için bir satır taşıyorsa kasadaki
ve varlıklardaki has değeri o rakamdan hesaplanır; satır silinince ya da gün dönünce yine beslemeye
dönülür. Fiş bu rakamı hiç okumaz: her zaman beslemeden, sepetin kur kilidindeki kopyadan mühürlenir. Fişte
elle girilen kur yalnız beslemenin sustuğu anda geçerlidir (`PureGoldRateSource`).

**Kur kilidi.** `POST /api/Valuations/rate-locks` o isteğin okuduğu kur kopyasını
`ExchangeRate:RateLockMinutes` (10) dakika bir kimlik altında saklar; kimliği taşıyan istekler o kopyadan
okur, fiş o kopyadan mühürlenir. Kilitler süreç belleğindedir. Ayrıntı:
`docs/pos/VALUABLES-AND-VALUATION.md` § 3c.
```

- [ ] **Step 8: Değerleme Ayarları'ndaki üç metin, üç dilde**

`src/angular/public/assets/i18n/tr-TR.json`:

```json
  "valuationSettings.fineRowsHint": "Dolar ve euro satırları, kasandaki dolar ve euronun has karşılığında kullanılır.",
  "valuationSettings.guide.hasPriceBody": "Gün başında girdiğin sabit rakam. Kasandaki paranın ve varlıklarının has değeri bununla hesaplanır. Fişe girmez: fişin has karşılığı ve kârı her zaman canlı kurdan hesaplanır. Sadece o gün geçerlidir: ertesi gün kendiliğinden düşer, yenisini girene kadar canlı kur kullanılır.",
  "valuationSettings.hasPriceHint": "Sadece girdiğin gün geçerli; ertesi gün kendiliğinden düşer. Fiyata ve fişe girmez; kasandaki paranın has değeri bununla hesaplanır. Boşsa canlı kur kullanılır.",
```

`src/angular/public/assets/i18n/en-US.json`:

```json
  "valuationSettings.fineRowsHint": "The dollar and euro rows count the has value of the dollars and euros in your drawers.",
  "valuationSettings.guide.hasPriceBody": "A fixed figure you set at the start of the day. The has value of the cash in your drawers and of your holdings is counted at it. It never enters a fiş: a fiş's has equivalent and profit are always counted at the live rate. It holds for that day only: the next day it drops, and the live rate is used until you set a new one.",
  "valuationSettings.hasPriceHint": "Valid only on the day you set it; it drops the next day. Never enters a price or a fiş; the has value of the cash in your drawers is counted at it. Left empty, the live rate is used.",
```

`src/angular/public/assets/i18n/de-DE.json`:

```json
  "valuationSettings.fineRowsHint": "Dollar- und Euro-Zeilen gelten für den Feingoldwert von Dollar und Euro in Ihren Kassen.",
  "valuationSettings.guide.hasPriceBody": "Ein fester Wert zu Tagesbeginn. Der Feingoldwert des Geldes in Ihren Kassen und Ihrer Bestände wird damit gerechnet. In einen Beleg geht er nie ein: Feingoldwert und Gewinn eines Belegs werden immer zum Livekurs gerechnet. Er gilt nur für diesen Tag: am nächsten Tag entfällt er, bis Sie einen neuen setzen, gilt der Livekurs.",
  "valuationSettings.hasPriceHint": "Gilt nur an dem Tag, an dem Sie ihn setzen; am nächsten Tag entfällt er. Geht in keinen Preis und in keinen Beleg ein; der Feingoldwert des Geldes in Ihren Kassen wird damit gerechnet. Leer gilt der Livekurs.",
```

Her dosyada bu üç anahtarın eski değerinin yerine yazılır; anahtar eklenmez, sıra değişmez.

- [ ] **Step 9: `.claude/rules/backend.md`: pipeline sırası**

Şu cümleyi:

```markdown
**Pipeline order** (`Application/DependencyInjection.cs`): Logging → Validation → TenantValidation →
Performance → Caching → CacheInvalidation. Caching skips SuperAdmin (no TenantId to prefix the key).
```

şununla değiştir:

```markdown
**Pipeline order** (`Application/DependencyInjection.cs`): Logging → Validation → TenantValidation →
RateLock → Performance → Caching → CacheInvalidation. Caching skips SuperAdmin (no TenantId to prefix the
key). RateLock pins a request that carries a rate lock (`IRateLocked`, on the request) to that lock's rate
copy before any handler reads a rate; such a request is never `ICacheableQuery`.
```

- [ ] **Step 10: Geride yalan kalmadığını gör**

```powershell
Select-String -Path docs/pos/*.md, docs/exchange-rates/*.md -Pattern 'sealed at the shop', 'shop.s own has fiyatı where it has set one', 'Dükkânın kendi has fiyatı'
Select-String -Path src/angular/public/assets/i18n/*.json -Pattern 'fişin has karşılığı ve kârı bununla', 'profit are counted at it', 'Gewinn eines Belegs werden damit'
```

Beklenen: ilk komutta yalnız § 3b'deki tarihçe cümlesi ("Then the till asked the feed alone while the fiş
was sealed at the shop's own has fiyatı"); ikinci komutta eşleşme yok.

- [ ] **Step 11: `update-reference` becerisini çalıştır**

`docs/PROJECT-PLAN-REFERENCE.md` ve ilgili başvuru dosyaları yeni uç noktayı (`POST /api/Valuations/rate-locks`)
ve davranışı (`RateLockBehaviour`) içermeli.

- [ ] **Step 12: Commit**

```bash
git add docs/pos/VALUABLES-AND-VALUATION.md docs/pos/POS-SALES-SYSTEM.md docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md docs/PROJECT-PLAN-REFERENCE.md .claude/rules/backend.md src/angular/public/assets/i18n/tr-TR.json src/angular/public/assets/i18n/en-US.json src/angular/public/assets/i18n/de-DE.json
git commit -m "docs(sales): a fiş is counted at the market on its basket's rate lock, the shop's has price counts holdings" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

`update-reference` başka dosyalara dokunduysa onları da adlarıyla ekle.

---

### Görev 14: Bütünün doğrulanması: testler ve 375×667 tarayıcı kontrolü

Kod değişmez. Bir adım kırılırsa ait olduğu göreve dönülür; burada yama yapılmaz.

**Files:**
- Geçici, repo dışında: `<scratch>/proxy.json`, `<scratch>/login-relay.mjs`, `<scratch>/ngbuild/`

**Interfaces:**
- Consumes: Görev B1–13.

- [ ] **Step 1: Backend testlerinin tamamı, Docker açıkken**

Docker Desktop kapalıysa aç (`C:\Program Files\Docker\Docker\Docker Desktop.exe`, ~1 dk).

```powershell
dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt
```

Beklenen: `Failed: 0`. `Skipped` yalnız 7 `PayFlexTestEnvironmentTests`; başka atlanan test varsa adıyla
raporlanır ve nedeni bulunur.

- [ ] **Step 2: Ön yüz: lint, test, prod derlemesi**

```powershell
cd src/angular
npm run lint
npx ng test --watch=false
npx ng build --output-path <scratch>/ngbuild
```

Beklenen: lint'te yeni uyarı yok; testler yeşil; derleme başarılı.

- [ ] **Step 3: Yeni backend'i 5123'te, 1 dakikalık kilitle aç**

Süre dolumunu 10 dakika beklemeden görmek için kilit bu örnekte 1 dakikadır.

```powershell
dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt
cd src/backend/Api
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5123'
$env:ExchangeRate__RateLockMinutes = '1'
dotnet ..\Tests\bin\alt\bin\Api\debug\KuyumSmart.Api.dll
```

Beklenen: `Hosting environment: Development`, `Now listening on: http://localhost:5123`.

- [ ] **Step 4: Ön yüzü 4300'de, 5123'e bağlı aç**

`<scratch>/proxy.json`:

```json
{ "/api": { "target": "http://localhost:5123" } }
```

```powershell
cd src/angular
npx ng serve --configuration production --port 4300 --proxy-config <scratch>/proxy.json
```

- [ ] **Step 5: Test tarayıcısını kimlik bilgisi yazmadan oturuma sok**

`<scratch>/login-relay.mjs`:

```js
// Signs a test browser in without a credential ever entering a transcript: the browser asks this
// loopback relay for a role, the relay logs that role in on 5123 and hands back the session cookies.
import { readFileSync } from 'node:fs';
import { createServer } from 'node:http';

const env = JSON.parse(readFileSync(process.argv[2], 'utf8')).env;

const roles = {
  owner: ['KUYUMSMART_TENANTADMIN_EMAIL', 'KUYUMSMART_SHARED_PASSWORD'],
  staff: ['KUYUMSMART_STORESTAFF_EMAIL', 'KUYUMSMART_SHARED_PASSWORD'],
};

createServer(async (req, res) => {
  const role = roles[(req.url ?? '').split('/').pop()];
  if (!role) return res.writeHead(404).end();

  const login = await fetch('http://localhost:5123/api/Users/login', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ email: env[role[0]], password: env[role[1]] }),
  });

  const cookies = login.headers.getSetCookie().map((line) => {
    const pair = line.split(';')[0];
    const at = pair.indexOf('=');
    return { name: pair.slice(0, at), value: pair.slice(at + 1) };
  });

  res.writeHead(login.ok ? 200 : 502, { 'content-type': 'application/json' });
  res.end(JSON.stringify(cookies));
}).listen(4788, '127.0.0.1');
```

```powershell
node <scratch>/login-relay.mjs .claude/settings.local.json
```

Playwright MCP'de pencereyi 375×667 yap, sonra (çerezleri döndürmeden):

```js
async (page) => {
  const cookies = await (await page.request.get('http://127.0.0.1:4788/owner')).json();
  await page.context().addCookies(cookies.map((c) => ({ ...c, url: 'http://localhost:4300' })));
  await page.goto('http://localhost:4300/');
}
```

- [ ] **Step 6: Senaryo A: fiş kendi kurundan kapanır**

KuyumSmartTest'te gram bazlı bir altın ürünün kâr marjını %0 yap (eski değerini not et). Yeni Satış'ta ürünü
okut, en az 30 saniye bekle (kur oynasın), nakit ödemeyi ekle, Tamamla.

Beklenen: zarar onayı çıkmaz; fiş ekranında işlem kârı **0,000 has**. `GET /api/Sales/{id}` ile:
`pureGoldRateSource` `Feed`, ürün satırının `fineValue × pureGoldRate` değeri `lineTotal`'e kuruşuna eşit,
nakit satırının `fineValue`'su ürününkiyle aynı.

- [ ] **Step 7: Senaryo B: süre dolar, kur yenilenir, iki seçenek**

Ürünü okut, 1 dakikadan uzun bekle.

Beklenen: alttaki sabit çubukta Tamamla'nın yerinde "Kur eskidi" ve "Kuru yenile". Bu sırada ağda istek yok
(`browser_network_requests`). Dokun: toplam değiştiyse "Yeni fiyat ₺…" ve "Eski fiyat ₺… kalsın" çıkar, 375
px'de ikisi de çubuğa sığar ve sayfa yana kaymaz. İki ayrı sepette ikisini de dene:
- "Yeni fiyat": Tamamla → kâr 0,000.
- "Eski fiyat kalsın": Tamamla → kur yükseldiyse sahibe zarar onayı, onaydan sonra fişte küçük eksi kâr; kur
  düştüyse artı kâr. İki durumda da fişin `pureGoldRate`'i yeni kilidin kuru.

Her durumun ekran görüntüsünü al.

- [ ] **Step 8: Senaryo C: sepette satır varken ikinci ürün aynı kurdan**

Bir ürün okut, 20 saniye sonra ikincisini okut, Tamamla.

Beklenen: ağda tek `rate-locks` isteği; iki `scan` isteği aynı `rateLockId`'yi taşır; fişte iki satırın
`fineValue × pureGoldRate` değeri kendi `lineTotal`'ine eşit.

Sonra boş sepette bir tezgâh tepsisini aç ve bir çeyrek ekle: önce `rate-locks`, ardından `board` isteği aynı
`RateLockId` ile gider; karo fiyatı kilit gelene kadar görünmez, sonra sepete o fiyatla girer.

- [ ] **Step 9: Senaryo D: hızlı satış**

Ürün detayından hızlı satışı aç, "anlık fiyat"a dokun, sat.

Beklenen: fiş yazılır, kâr 0,000 (ürün hâlâ %0 marjlı).

- [ ] **Step 10: Senaryo E: mağaza kuru fişe girmez, kasayı sayar**

Değerleme Ayarları'nda günün has fiyatını canlı kurun %1 üstüne gir. %0 marjlı ürünü sat.

Beklenen: zarar onayı çıkmaz, kâr 0,000, fişte `pureGoldRateSource` `Feed`. Kasa ekranındaki kartta has
değeri mağaza kurundan ve kart bunu söyler. Sonra has fiyatını sil.

- [ ] **Step 11: Senaryo F: personel**

`/login/staff` ile oturum aç (çekmece personele açık değilse memory'deki `PUT /api/Vaults/17` yoluyla
ödünç ver, sonra geri al). Ürünü okut, 1 dakikadan uzun bekle, "Kuru yenile", "Eski fiyat kalsın", Tamamla.

Beklenen: kur yükseldiyse taban reddi ve mesajdaki limit; sepet aynen kalır. Personelin aldığı hiçbir
yanıtta maliyet yok: `scan` ve `rate-locks` yanıtlarını ağdan oku.

- [ ] **Step 12: Topla**

Ürünün kâr marjını eski değerine döndür, has fiyatı silinmiş olsun, çekmece ataması eski haline dönsün.
4300'deki `ng serve` sürecini PID'inin komut satırını kontrol ederek kapat; 5123'ü ve relay'i kapat.
`git status --short` yalnız kullanıcının `product-form-dialog` dosyalarını göstermeli.

- [ ] **Step 13: Rapor**

Çalıştırılan komutların çıktısı, senaryo başına sonuç ve ekran görüntüleri kullanıcıya verilir. Commit yok.

---

## İlk çalıştırmada doğrulanacaklar

Plan kod okunarak yazıldı; hiçbir komut, test ya da derleme çalıştırılmadı. Aşağıdakiler ilk çalıştırmada
sapabilir. Sapma görülürse görev durur ve fark raporlanır; beklenen çıktı plana uysun diye kod eğilmez.

**Backend**

- **Beklenen sayılar ve hata kodları.** Test sayıları (`ValuerTests` 10 → 11, `CounterRateTests` 4 → 2,
  `ExchangeRateServiceTests` 11 → 15) dosyalardaki `[RequiresDockerFact]` adedinden çıkarıldı. Derleyici hata
  numaraları (`CS1061`, `CS1503`, `CS1729`, `CS1739`, `CS0234`, `CS0117`) beklenen kodlardır; mesaj tutar,
  numara bir yanındaki olabilir.
- **`ValuerTests`'in bugünkü sıra bağımlılığı.** `SeedFineRateAsync` satırı silmeden bırakıyor; iki test aynı
  veritabanında çelişen şeyler söylüyor. Görev B1 `ClearFineRatesAsync` ile sırayı önemsiz kılar; bugün hangi
  sırayla yeşil kaldıkları çalıştırılmadan bilinmiyor.
- **`Guid?` sorgu parametresi.** `[AsParameters]` kaydına sondan eklenen `Guid? RateLockId = null`'ın isteğe
  bağlı parametre ürettiği `GetAssetsQuery(int? StoreId = null)` emsalinden çıkarıldı. Görev 6 Step 3 ve 6
  bunu OpenAPI'de ve üretilen istemcide doğrular.
- **Gövdede eksik `rateLockId`.** System.Text.Json eksik kurucu parametresini `Guid.Empty` bırakır ve
  validator yakalar diye yazıldı. Yanıtın 400 ve alan adının `rateLockId` olduğu ilk gerçek istekte görülmeli.
- **`TimeProvider`'ın DI kaydı.** Yeri bulunamadı; `PriceScreenPairings` ve `RateStore` aynı tipi kurucudan
  aldığı için çözüldüğü kesin.
- **MediatR'da kayıt sırası = çalışma sırası.** `backend.md`'deki "Pipeline order" satırına dayanıyor; sırayı
  sınayan test yok. Görev B5'teki fiş testi dolaylı kanıttır: sabitleme handler'dan önce olmasaydı fiş kilitli
  kurdan mühürlenmezdi.

**Ön yüz**

- **Üretilen istemcinin adları.** Görev 6'nın "Produces" listesinden alındı. Farklı üretilirse Görev F0 Step 2
  başka hata verir; orada dur ve raporla.
- **`ng test --include` iki kez.** İki `--include`'un birlikte kabul edildiği denenmedi; edilmezse komutlar
  `--include` olmadan çalıştırılır.
- **Görev F4'teki sahte saatli geri sayım testi.** `pure-gold-rate.spec.ts`'teki mevcut sahte saat deseni
  izlendi; `toSignal(interval(1_000))`'in o desende beklenen anda ilerlediği çalıştırılarak görülmedi.
- **PrimeNG 22.** Yeni şablonlar aynı dosyalarda duran kullanımları tekrar eder (`pButton` + `iconOnly`,
  `[text]`, `size="small"`, `p-message`). Uyhandean oturum `#primeng` MCP ile sürümü ve bu girdileri doğrular.
- **375×667.** Alt çubuktaki iki düğmeli durumun ve kur satırının sığdığı hesapla söylendi; Görev 14
  Senaryo B'de ölçülür.

**Planlanırken doğrulananlar**

- Tepsi tahtası ile tekil fiyat aynı kilitte aynı rakamı verir: ikisi de `IValuationService.ValueAsync(asset,
  1m, side, quoteIn)` çağırır (`GetPriceBoardQuery.cs:47`). Kur oynamadıysa yenileme "fiyat değişti" demez.
- `counter-rate` Görev B1'den sonra `Shop` kaynağı döndürmez; kasadaki `isShopRate` dalı Görev F4'te silinir.
