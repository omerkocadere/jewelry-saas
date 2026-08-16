# AI Studio Sistemi

Tek bir ürün fotoğrafından yaratıcı yöne (`CreativeDirection`) dayalı premium görsel varyasyonlar üreten, prepaid kredi ile satılan AI+ modülü. Kredi cüzdanı (decimal kredi), Hangfire-orkestreli render hattı, DB-seed'li **10 somut yaratıcı yön** kataloğu (+ gizli `auto`) + kanal + **plan-güdümlü composer** katmanı (`ICreativeSetPlanner` — vision LLM job başına tüm varyasyonları birlikte planlar, aynı çağrıda ürünün `jewelryType`'ını ve `metalColour`'ını da tespit eder; `DirectionComposer` deterministik olarak derler), fal.ai (Nano Banana 2) sağlayıcı entegrasyonu ve tenant kütüphanesi/export'u kapsar.

> Görsel üretim **standardı** — kanıt tabanı, model seçimi, girdi çekimi, yaratıcı kurallar (ürün tipi, yaratıcı yönler, plan-güdümlü çeşitlilik, kimlik-kilit) için: [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md). **Bu doküman o standardın implementasyonudur.**
> Ticari modelin gerekçesi ve AI+ çatı vizyonu: §14 (eski strateji dokümanının hâlâ geçerli kısmı buraya taşındı, gerisi emekli edildi).

**Hedef:** .NET 10 / C# 14 / Angular 22 · **Son güncelleme:** 2026-08-16

| tarih | değişiklik | detay |
| --- | --- | --- |
| 2026-08-16 | Planlayıcı fallback'i varsayılan KAPALI — planlama hatası işi düşürür (`ScenePlanningFailed` + iade); karar tek yerde | §5.3 |
| 2026-08-16 | Başarısız iş kuyumcunun dilinde konuşuyor: `FailureCode` + okuma anında `ILocalizer`; `FailureReason` kontrattan çıktı | §4 |
| 2026-08-16 | `RejectionKind` — satıcı **hesabı** arızası redden ayrı sınıf, iş başına tek `Critical` | §4 |
| 2026-08-15 | Ölü iş diriltilmiyor, iptal ediliyor; iki bayatlık bütçesi (`UnclaimedAfter` 2 dk / `StalledAfter` 5 dk) | §4 |
| 2026-08-15 | İkinci sağlayıcı kie.ai — tek `QueuedImageProvider` + satıcı başına `IAiImageDialect`, restart'sız geçiş | §7 |
| 2026-08-15 | Devam eden işin kurtarılması — `GET jobs/active` + `AiStudioJobSweeper` | §4 |
| 2026-07-26 | Yaratıcı yön kataloğu: 10 somut sunum yönü (+ gizli `auto`) | §5.6 |
| 2026-07-25 | `CreativeSetPlanner` — vision LLM job başına tüm varyasyonları birlikte planlar; `VariationIntent` kalktı | §5.3 |


---

## İçindekiler

- [1. Kapsam](#1-kapsam)
- [2. Mimari Genel Bakış](#2-mimari-genel-bakış)
- [3. Kredi Cüzdanı & Prepaid Paketler](#3-kredi-cüzdanı--prepaid-paketler)
- [4. Render Hattı](#4-render-hattı)
- [5. Yaratıcı Katman — Yaratıcı Yön · Kanal · Composer](#5-yaratıcı-katman--yaratıcı-yön--kanal--composer)
- [6. Kütüphane, Export, Favori & Ürüne Bağlama](#6-kütüphane-export-favori--ürüne-bağlama)
- [7. Görsel Sağlayıcı — Stub · fal.ai · kie.ai](#7-görsel-sağlayıcı--stub--falai--kieai)
- [8. Görsel Depolama & CDN](#8-görsel-depolama--cdn)
- [9. Cross-Cutting](#9-cross-cutting)
- [10. Veritabanı](#10-veritabanı)
- [11. Konfigürasyon Referansı](#11-konfigürasyon-referansı)
- [12. Kapsam Dışı Kararlar](#12-kapsam-dışı-kararlar)
- [13. Anahtar Dosya Haritası](#13-anahtar-dosya-haritası)
- [14. Ticari Model Gerekçesi & AI+ Vizyonu](#14-ticari-model-gerekçesi--ai-vizyonu)

---

## 1. Kapsam

AI Studio; upload, kalite doğrulama, yaratıcı yön seçimi, (opsiyonel) arka plan temizleme, çoklu varyasyon üretimi, export ve kredi tüketimini uçtan uca kapsar:

| Yetenek                  | Karşılık                                                                                                                |
| ------------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| Upload                    | `POST /api/ai-studio/jobs` (multipart) + frontend WebP ön-sıkıştırma (`compressImageToWebp`)                            |
| Ürün yolu ("üründen üret") | `POST /api/ai-studio/jobs/from-product` (JSON) — kaynak mevcut `ProductImage`, sunucu tarafında kopyalanır (yeniden yükleme yok); tür kategoriden otomatik |
| Iterate-edit ("Düzenle")  | `POST /api/ai-studio/jobs/edit` (JSON) — bitmiş bir varyasyon + TEK talimat → tek düzenlenmiş varyasyon; kanal/tür/ücret kaynak görselden miras |
| Print/4K ("4K Baskı")     | `POST /api/ai-studio/jobs/upscale` (JSON) — bitmiş bir varyasyon AYNEN piksel büyütülür (~4K uzun kenar, SeedVR2); asla yeniden üretim değil; sabit 1 kredi |
| Kalite doğrulama          | `AiStudioAssetService.UploadSourceAsync` (paylaşılan `ImageDecoder` validate/normalize + `WebpEncoding` Q90/EXIF-strip) |
| Yaratıcı yön seçimi       | `CreativeDirection` kataloğu (10 somut sunum yönü + gizli `auto`; düz grid) — donmuş sahne değil, modelin her üretimde yeniden yorumladığı gevşek "dünya" |
| Arka plan temizleme       | `IAiImageProvider.PrepareSourceAsync` (BiRefNet — **varsayılan KAPALI**, `Queue:SkipBackgroundRemoval=true` doğrudan-gönder) |
| Çoklu varyasyon üretimi   | `GenerateVariationsAsync` (1–4, `ICreativeSetPlanner`'ın job-başına plan-güdümlü seti), job lifecycle                    |
| Export formatları         | 6 boyut, 0 kredi (`AiStudioExportFormat`)                                                                               |
| Kredi sistemi             | Lot + ledger cüzdanı (**decimal**), FIFO tüketim/iade/expiry                                                            |

**Kapsam dışı (sonraki fazlar):** içerik/caption üretimi, batch üretim, marka kiti, kampanya motoru, reel/video.

---

## 2. Mimari Genel Bakış

Clean Architecture katmanlarına yerleşim (Domain → Application → Infrastructure → Api):

```
Domain/AiStudio/
├── Credits/          → CreditPackage, CreditLot, CreditTransaction (decimal) + enum'lar + CreditGrant + CreditErrors
└── Studio/
    ├── AiStudioJob, AiStudioJobStatus, AiStudioJobKind, AiStudioAsset, AiStudioExportFormat, AiStudioErrors
    ├── AiStudioChannel(+AiStudioChannels tablosu), AiImageTier, JewelryType
    ├── Directions/   → CreativeDirection, CreativeDirectionErrors
    └── Events/       → AiStudioAssetEvent, AiStudioAssetEventType, AiStudioAssetEventOccurred/…sOccurred

Application/
├── Common/Interfaces/AiStudio/  → IAiStudioCreditService, IAiImageProvider, IAiStudioAssetService,
│                                   IAiStudioJobQueue, ICreditExpirySweeper, ISceneComposer (composer seam),
│                                   ICreativeSetPlanner (plan seam) + IPlannerClient (provider-agnostic wire-level seam)
└── AiStudio/
    ├── Credits/      → Purchase, Grant, CreditPackages (CRUD), GetBalance, GetLedger, Common (DTO'lar)
    ├── Stats/        → GetAiStudioLikeStatsQuery (SuperAdmin beğeni analitiği)
    └── Studio/       → Create, GetJob, GetAsset, Library, Download, Delete, Link, Favorite, ProductChanged,
                        Channels, Directions (CRUD),
                        Rendering (CreativeBrief/EditBrief/RenderRecipe/RenderVariation/RenderSpec/**CreativeScenePlan**/**AngleFreedom**), Common

Infrastructure/
├── Services/AiStudio/        → CreditWalletService, AiStudioAssetService,
│                               DirectionComposer + JewelryIdentityRules (deterministik composer + kimlik kuralları),
│                               CreativeSetPlanner + AnthropicPlannerClient/OpenAiPlannerClient (vision LLM planlayıcı;
│                               provider AiStudio:Planner:Provider ile config-switchable — A/B kalite karşılaştırması için),
│                               FallbackScenePlanner + CreativeScenePlanValidator (yedek plan + plan doğrulama),
│                               StubAiImageProvider, AiStudioOptions
├── Services/AiStudio/Providers/ → QueuedImageProvider (satıcı-nötr hat) + IAiImageDialect;
│                               FalAi/{FalAiDialect, FalEditProfiles}, KieAi/{KieAiDialect, KieEditProfiles},
│                               IImageModelProfile + ImageModelCatalog (vendor-kapsamlı profil çözümü)
├── Services/Images/          → ImageDecoder, WebpEncoding, ImageErrors (product ile paylaşılan görsel çekirdeği)
├── Services/Background/      → AiStudioJobRunner + AiStudioJobQueue (Hangfire), AiStudioJobSweeper
│                               (bütçesini aşmış işleri yeniden kuyruklar; sonucu runner verir), CreditExpirySweeper
├── Data/Configurations/      → CreditPackage/Lot/Transaction + AiStudioJob/Asset/AssetEvent/CreativeDirection configs
└── Data/Seeders/             → CreditPackageSeeder, CreativeDirectionSeeder

Api/Endpoints/    → AiStudio.cs, AiStudioCredits.cs, AiStudioDirections.cs

Angular/features/ai-studio/                 → create flow (galeri-öncelikli tek akış), channel-picker, direction-picker (galeri), ai-studio-guide, store, library
Angular/features/platform/ai-studio-directions/  → SuperAdmin yön kataloğu (kapak yükle/aktif-pasif)
Angular/features/admin/subscription/subscription-view/credit-wallet/  → bakiye kartı + cüzdan (defter) + satın alma
```

### İki eksenli erişim modeli

AI Studio erişimi **iki bağımsız eksenin** kesişimidir:

1. **Modül flag'i** — `TenantModules.AiStudio = 1 << 5` ([TenantModules.cs:30](../src/backend/Domain/Subscriptions/TenantModules.cs)). Tenant'ın abonelik planının `EnabledModules`'ünde bu bayrak yoksa AI Studio'ya erişim yoktur (`CreateAiStudioJobCommand` ilk olarak `subscription.GetEffectiveModules().HasFlag(TenantModules.AiStudio)` kontrolü yapar → yoksa `AiStudio.Create.ModuleNotEnabled` / 403).
2. **Kredi bakiyesi** — modül açık olsa bile üretim için kredi gerekir (decimal: standart varyasyon **1.0**, premium 2K **1.5**, 4K upscale **1.0** kredi). Kredi cüzdanı abonelikten **tamamen bağımsızdır**.

> Modül = "AI Studio'ya erişim/görünürlük (planla açılır)". Kredi = "üretim hakkı (prepaid ayrı satılır)". İkisi de gerekir.

---

## 3. Kredi Cüzdanı & Prepaid Paketler

### Entity'ler ([Domain/AiStudio/Credits/](../src/backend/Domain/AiStudio/Credits/))

| Entity              | Tip                                                   | Sorumluluk                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| ------------------- | ----------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `CreditPackage`     | `BaseAuditableEntity<int>` (tenant'a bağlı **değil**) | Katalog şablonu. `Name`, `Credits`, `ValidityDays` (default 365), `Price` (USD, `HasPrecision(18,2)`), `IsActive`. `EffectivePricePerCredit` runtime hesaplanır (saklanmaz). SuperAdmin CRUD + soft-deactivate.                                                                                                                                                                                                                                                                                                                                                                                          |
| `CreditLot`         | `BaseAuditableEntity<int>`, `ITenantEntity`           | **Bakiyenin kaynağı.** Bir satın alma/promo/iade partisi. `InitialCredits`, `RemainingCredits` (**`decimal`, `HasPrecision(9,2)`**, asla < 0 — premium 1.5 harcaması 48.5 gibi kesirli bakiye bırakabilir), `PurchasedAt`, `ExpiresAt`, `Status`, `Source`, `PackageNameSnapshot`, `UnitPriceSnapshot`, opsiyonel `PaymentId` (satın alma lot'ları için ilgili `Payment` satırına bağ; promo/manuel/iade lot'larında null). **`RowVersion` (rowversion)** ile eşzamanlı tüketimde lost-update koruması. Davranış: `ConsumeUpTo(amount)`, `Refund(amount)`, `Expire()` — hepsi `decimal`. |
| `CreditTransaction` | `BaseAuditableEntity<int>`, `ITenantEntity`           | **Değişmez hareket defteri** (denetim izi). `LotId?`, `Type`, `Amount` (**signed `decimal(9,2)`**: + grant, − consume; premium tüketim −1.5), `Reference`, `Description`. Tüketim/iade akışlarında `Reference` **korelasyon** taşır (job id / consume-refund eşleştirmesi — bkz. `RefundConsumedAsync`); yeni-lot grant akışlarında (`CreditGrant.Create`, aşağı) bilerek `null` — `Type` + `Description` zaten nedeni anlatır, ekranda boşsa `LotId` (`#12`) fallback gösterilir. Tek mantıksal işlem birden çok lot'a dokunursa lot başına bir kayıt.                                                                                                                                                                                                                                                                                                                                    |

**Enum'lar:** `CreditLotStatus { Active, Depleted, Expired }`, `CreditSource { Purchase, Promo, ManualAdjustment, Refund }`, `CreditTransactionType { Purchase, Consumption, Refund, Expiry, PromoGrant, ManualAdjustment }`.

**Grant fabrikası — `CreditGrant.Create`** ([Domain/AiStudio/Credits/CreditGrant.cs](../src/backend/Domain/AiStudio/Credits/CreditGrant.cs)): yeni bir `CreditLot` + eşleşen `CreditTransaction`'ı birlikte üretir — hoşgeldin kredisi (`RegisterUserCommand`), SuperAdmin manuel hediye (`GrantAiStudioCreditsCommand`) ve paket satın alma (`CreateCreditPurchaseCommand`) akışlarının paylaştığı tek şekil. İkisi de `Add()` edilip **tek** `SaveChangesAsync` ile yazılır — `CreditTransaction.Lot` navigasyonu FK'yi aynı çağrıda çözer (`CreditWalletService.RefundConsumedAsync`'de zaten kullanılan desen), `lot.Id`'yi önceden okumak için ayrı bir round-trip'e gerek yok.

### Cüzdan servisi — `IAiStudioCreditService` → `CreditWalletService`

Render hattının kullandığı seam ([Infrastructure/Services/AiStudio/CreditWalletService.cs](../src/backend/Infrastructure/Services/AiStudio/CreditWalletService.cs)):

- `ConsumeAsync(tenantId, amount, reference, ct)` — **FIFO**: en erken `ExpiresAt` lot'tan başlayarak düşer; gerekirse birden çok lota yayılır; her dokunulan lot için bir ledger kaydı; tek `SaveChangesAsync` (atomik). `DbUpdateConcurrencyException` → bounded retry (reload). Yetersiz bakiye → `Credit.Consume.InsufficientBalance`.
- `RefundConsumedAsync(tenantId, consumeReference, refundReference, amount?, ct)` — **defter-otoriteli, idempotent iade.** `consumeReference` altındaki tüketimi `refundReference` altında önceden yapılmış iadelere karşı netler (signed `Amount` toplamı) ve yalnızca kalan borcu iade eder: çağıran tarafça tutulan bir miktara güvenmez, iki kez çağrılsa net 0 olur, çift iade etmez. İade edilebilir miktar hâlâ kullanılabilen bir lota geri yazılır; yoksa yeni bir refund lot mint edilir. Opsiyonel `amount` (Faz 2, varyasyon-bazlı kısmi iade) iadeyi en fazla o tutarla sınırlar — her zaman defterdeki kalan borçla (`outstanding`) cap'lenir ve aynı `refundReference` altına yazıldığı için sonradan çalışan tam-netting çağrısı yalnızca kalanı iade eder: iki yol **birleşir**, üst üste binmez; kısmi-başarılı render'da patlayan varyasyonların iadesi bu yoldan geçer. Okuma + yazma **tek retry kapsamında** koşar: eşzamanlılık çakışmasında kalan borç yeniden hesaplanır, bayat bir cap asla uygulanmaz.
- `GetBalanceAsync(tenantId, ct)` — toplam kalan kredi + en yakın expiry (`CreditBalanceDto`).

Açık DB-transaction yok; rowversion + tek-SaveChanges yeterli. Her işlem **kendi izole `DbContext`'inde** (taze DI scope, `IServiceScopeFactory`) koşar — cüzdan kendi kendine yeten bir transaction sınırıdır: `SaveChanges` yalnızca cüzdan entity'lerini yazar, çağıranın (örn. arka plan runner'ının `job`'u) izlediği entity'lere dokunmaz.

### Expiry sweep — `CreditExpirySweeper` (Hangfire recurring job)

`ICreditExpirySweeper` → `CreditExpirySweeper`: `IgnoreQueryFilters()` ile tüm tenant'larda `Status==Active && ExpiresAt<now` lot'larını bulur, `Expire()` (kalan krediler için `Expiry` ledger kaydı), `Status=Expired`. **Hangfire recurring job** olarak çalışır (`Cron.Daily`, kayıt `Program.cs` → `UseAiStudioBackgroundJobs`) — çoklu-instance'ta tek worker süpürür. Açılışta bir kez de fire-and-forget tetiklenir (down iken lapse olan lot'ları yakalar); `[DisableConcurrentExecution]` bu açılış-tetikli koşunun bir recurring run'la (veya başka bir instance'ın koşusuyla) çakışmasını engeller. `SweepAsync`, eşzamanlı `ConsumeAsync`/`RefundAsync`'in lot rowversion'ını değiştirmesine karşı bounded retry (3 deneme, `ChangeTracker.Clear()`) yapar; retry tükenirse `CreditExpirySweepConcurrencyException` fırlatıp run'ı Hangfire dashboard'da failed olarak işaretler. Sweep idempotent → Hangfire retry çift-forfeit yapamaz.

### Endpoint'ler — `/api/ai-studio/credits` ([AiStudioCredits.cs](../src/backend/Api/Endpoints/AiStudioCredits.cs))

| Method | Route                      | Policy                                           |
| ------ | --------------------------- | ------------------------------------------------- |
| GET    | `packages?activeOnly=`      | `.RequireAuthorization()`                         |
| POST   | `packages`                  | SuperAdmin                                        |
| PUT    | `packages/{id}`             | SuperAdmin                                        |
| POST   | `packages/{id}/set-active`  | SuperAdmin                                        |
| POST   | `purchases`                 | SuperAdmin (manuel kayıt, subscription-view'dan)  |
| GET    | `balance/{tenantId}`        | `CanManageStoreOrSuperAdmin` (TenantAdmin + StockOfficer + SuperAdmin — render edebilen herkes create sayfasındaki bakiyeyi okuyabilmeli; handler SuperAdmin dışındakileri kendi tenant'ına sabitler) |
| GET    | `ledger` (paged)            | TenantAdmin **veya** SuperAdmin (hareket defteri idari konu — create akışının ihtiyacı yok) |

### Seed — `CreditPackageSeeder` (düzenlenebilir)

| Ad             | Kredi | Geçerlilik | Fiyat |
| -------------- | ----- | ---------- | ----- |
| Studio Starter | 50    | 365 gün    | 25$   |
| Studio Plus    | 200   | 365 gün    | 80$   |
| Studio Pro     | 500   | 365 gün    | 175$  |

> Paket adları kullanıcı tarafından girilen DB değerleridir → lokalize edilmez. Fiyatlandırma (spec §13, 2026-07-24): standart görsel 1.0 · premium 2K 1.5 · 4K upscale 1.0 kredi. Lansman "+%50 kredi" kampanyası kod değil SuperAdmin düzenlemesidir.

### Hoş-geldin kredisi — `WelcomeCreditOptions` (`AiStudio:WelcomeCredit`)

Her yeni **trial** tenant'a tek seferlik promo lot: **100 kredi / 30 gün** (`Enabled` master anahtarı, `[Range]` doğrulamalı). Tenant provisioning transaction'ı içinde `CreditGrant.Create` ile `PromoGrant` lot'u olarak basılır (self-servis kayıt + SuperAdmin provisioning). Kısa ömür bilinçli — hediye aciliyet yaratmalı, bir yıl bilançoda durmamalı. Application katmanında yaşar (Infrastructure'da değil) çünkü `TenantProvisioningService` tüketir.

### Frontend — `credit-wallet` ([features/admin/subscription/subscription-view/credit-wallet/](../src/angular/src/app/features/admin/subscription/subscription-view/credit-wallet/))

`CreditBalanceCard` (bakiye + en yakın expiry), `CreditWallet` (hareket defteri tablosu + SuperAdmin manuel satın alma kaydı), `CreditWalletStore`. **subscription-view ekranına** entegre: Overview'daki bakiye kartı ve "AI+" sekmesi aynı `CreditWalletStore.tenantId`'yi paylaşır.

---

## 4. Render Hattı

### Uçtan uca akış (submit → render → kredi)

Kullanıcı "Üret"e bastığı andan görselin hazır olmasına kadar üç eşzamanlı katman çalışır: tarayıcı (submit + poll), senkron `createJob` (ön-kontrol + kuyruğa atma) ve arka planda Hangfire render hattı (asıl iş + **kredi tüketimi**).

> **Kredi ne zaman düşer?** Submit anında **DEĞİL.** `createJob` yalnızca bakiye **ön-kontrolü** yapar (yetmezse iş hiç başlamaz, 0 kredi gider). Asıl tüketim (`ConsumeAsync`) arka planda, arka plan silme'den sonra, render'dan hemen önce olur. Render herhangi bir adımda patlarsa kredi **iade** edilir (`RefundConsumedAsync`); varyasyonların yalnız bir kısmı patlarsa başarılılar teslim edilir ve **sadece patlayanların** kredisi iade edilir (Faz 2 kısmi başarı, §4). Export/resize **0 kredi**.

```
                          KULLANICI "ÜRET"e BASAR
                                   │
  TARAYICI (frontend)              ▼
   generate() → store.submit()
     ├─ eski poll'ü durdur · job=null · pollLost=false · isSubmitting=true
     └─ POST /api/ai-studio/jobs (görsel + ayarlar)
                                   │ HTTP
                                   ▼
  BACKEND — createJob (SENKRON, hemen döner)
     1. Modül açık mı? (AiStudio flag)
     2. Yaratıcı yön geçerli mi? (blank→gizli "auto"; recipe-reuse'da kaynaktan türetilir)
     3. ★ BAKİYE ÖN-KONTROL ★  maliyet = varyasyon × kanal_kredisi (decimal)
          bakiye < maliyet → 'InsufficientBalance' (402, iş başlamaz)
          ❗ KREDİ DÜŞMEZ — sadece "yeter mi?" diye bakılır
     4. İşi 'AwaitingSource' kaydet → id al
     5. Görseli S3'e yükle (doğrula + WebP) · 6. 'Queued' yap
     7. Hangfire'a kuyruğa at ───────────────┐
        return jobId ─────────┐               │
                              │               │
        ┌─────────────────────┘               └──────────────────┐
        ▼ (tarayıcı)                                               ▼ (sunucu, ARKA PLAN)
  startPolling(jobId)                              HANGFIRE — RunAsync → RenderAsync
   her 2sn (3sn gecikmeyle): getJob(jobId)          0. Plan kur (composer → N prompt)
   "bitti mi?" → durumu izler                       1. Validating: presigned URL
     Validating ◄───────────────────────────────── 2. Arka plan sil (RemoveBackground)
     RemovingBackground ◄──────────────────────────
     Rendering ◄──────────────────────────────────  3. ★★★ KREDİ DÜŞER ★★★ ConsumeAsync
     Completed ✅ / Failed ✗ ◄─────────────────────     → StartRendering
   terminal görünce → bakiye yeniden yüklenir       4. Görselleri üret (fal.ai) + asset kaydet
   (ekrandaki kredi güncellenir)                    5. Complete ✅
                                                     ✗ herhangi adımda hata → Fail
                                                        → kredi İADE (refund) + S3 temizliği
```

**Poll kopması ≠ render başarısız:** render arka planda tarayıcıdan bağımsız sürer. `getJob` poll'ü kalıcı koparsa (`pollLost`) UI "bağlantı koptu, kütüphaneni kontrol et" durumunu gösterir — render sunucuda yine de bitip kütüphaneye düşebilir; kullanıcı çift-tahsilatlı yeniden gönderime itilmez ([ai-studio.store.ts](../src/angular/src/app/features/ai-studio/ai-studio.store.ts)).

### Job yaşam döngüsü — `AiStudioJobStatus` ([AiStudioJobStatus.cs](../src/backend/Domain/AiStudio/Studio/AiStudioJobStatus.cs))

İleri-yönlü (forward-only); geçişler `AiStudioJob` üzerindeki korumalı metotlarla yapılır.

```
AwaitingSource(6) ──MarkQueued──▶ Queued(0) ──StartValidating──▶ Validating(1)
   └─ kaynak henüz yüklenmedi          └─ işlenebilir              └─ kaynağı indir
                                                                       │
   StartBackgroundRemoval ▶ RemovingBackground(2) ◀──────────────────┘
       │
       ├─ kredi tüketimi (ConsumeAsync) ─▶ StartRendering ─▶ Rendering(3)
       │                                                        │
       │                                          Complete ─▶ Completed(4)
       └─ herhangi bir adımda hata ─▶ Fail ─▶ Failed(5)  (defterden iade + S3 temizliği)
```

> `AwaitingSource = 6` int değeri yüksek olsa da yaşam döngüsünde `Queued`'dan **önce** gelir. Create handler işi önce `AwaitingSource` olarak ekler; kaynak S3'e yazıldıktan **sonra** `MarkQueued()` ile `Queued`'a çevirir. Böylece keyless (kaynaksız) bir `Queued` job asla oluşamaz.

### Create akışı — `CreateAiStudioJobCommand` ([dosya](../src/backend/Application/AiStudio/Studio/Create/CreateAiStudioJobCommand.cs))

`ICommand<int>, ITenantScoped, IRequiresModule`. Zorunlu alanlar: `VariationCount`, **`Channel`** (yayın kanalı → oran/tier/kredi) + **tam bir kaynak**: `Source` stream (upload yolu) **veya** `SourceProductImageId` (ürün yolu — validator tam birini zorlar). Opsiyonel: **`CreativeDirectionKey?`** (blank/null → gizli `auto` yönü), `UserDirection?` (serbest yön, ≤500), **`SourceRecipeAssetId?`** ("bu tarzda üret"). **`JewelryType` komutta artık YOK** (2026-07-25, planlayıcı v2 — manuel tip seçici kaldırıldı): tip ürün yolunda kategoriden (`JewelryTypeResolver.FromCategoryCode`) otomatik çözülür, upload yolunda `Unknown` başlar ve render sırasında planlayıcının vision tespitiyle geri-doldurulur (§5.2/§5.3). Endpoint'te `file` multipart gövdeden, kalan skalerler query-string'den (`[AsParameters] CreateAiStudioJobRequest`); ürün yolunda hepsi JSON gövdeden. Sıra:

1. **Modül gate** — `TenantModules.AiStudio` flag'i, `IRequiresModule` (yoksa 403).
2. **Yaratıcı yön çözümleme (`ResolveDirectionAsync`, iki dal):**
   - **Normal job** — `CreativeDirectionKey` (blank → `"auto"`) `CreativeDirections` kataloğunda var mı; yoksa `CreativeDirection.NotFound` (404). `auto` dışındaki bir yön pasifse `Inactive` (409). `auto`, seeder onu `IsActive=false` bastığı için aktiflik kontrolünden **muaftır** (blank seçimin varsayılanı). Sahne/ışık uyumu diye bir kavram yok — yön yalnız gevşek bir "dünya".
   - **Recipe-reuse** (`SourceRecipeAssetId` set) — yön anahtarı kaynak asset'in **`CreativeDirectionKey` kolonundan** okunur (yön sonradan pasifleşse bile çalışır; `CreativeDirectionKey` yok sayılır). Kaynak asset yoksa `AssetNotFound` (404). Yön bir FK değil, kararlı string olduğundan sonradan rename/silme job geçmişini kırmaz.
3. **Bakiye ön-kontrolü** — maliyet = `VariationCount × AiStudioChannels.CreditCost(Channel)` (**Social=1.0, Premium=1.5** decimal — tek doğruluk kaynağı `AiStudioChannels`; render'da çekilen formülün aynısı). `credits.EnsureSufficientBalanceAsync` yetmezse `InsufficientBalance` (402, fail-fast; gerçek tüketim render başında). Premium job'un Social maliyetiyle eksik-kontrol edilmesini de engeller.
4. Job'u **`AwaitingSource`** olarak ekle (`CreativeDirectionKey`/Channel/JewelryType[ürün yolunda kategoriden `JewelryTypeResolver`, upload yolunda `Unknown` — render'da planlayıcının tespiti geri-doldurur, §5.2]/UserDirection[blank→null]/SourceRecipeAssetId dahil) → SaveChanges (id'yi al; kaynak key'i job id'sini gömer).
5. `UploadSourceAsync` (validate + normalize + WebP). Başarısızsa job'u sil (orphan yok).
6. `SourceImageKey`'i yaz + `MarkQueued()` → tek SaveChanges. İş artık işlenebilir.
7. `IAiStudioJobQueue.Enqueue(job.Id)` — commit'ten **sonra** Hangfire'a kuyruğa atar (worker başka instance'ta olsa bile tam persist edilmiş satırı görür).

### Orchestration — Hangfire (SQL-backed)

Render işleri **Hangfire** ile yürütülür:

- **Enqueue:** `IAiStudioJobQueue` (Application seam) → `AiStudioJobQueue` (Infrastructure, `IBackgroundJobClient`'i sarar) → `BackgroundJob.Enqueue<IAiStudioJobRunner>(r => r.RunAsync(jobId, …))`. Application Hangfire'ı görmez.
- **Çalıştırma:** Hangfire her iş için bir DI scope açıp `AiStudioJobRunner.RunAsync(jobId, ct)`'yi çağırır (scoped `DbContext` + provider'lar). SQL storage → restart'a dayanıklı, tek-worker dequeue → çoklu-instance'ta çift-kapma yok.
- **Storage:** Hangfire kendi `[HangFire]` şemasını ilk açılışta otomatik kurar — **EF migration gerekmez.** Uygulama DB'sini paylaşır (`ProdConnection`/`TestConnection`).
- **Dashboard:** `/hangfire` — `SuperAdminDashboardAuthorizationFilter` ile sadece SuperAdmin.

#### `AiStudioJobRunner` — re-entrancy guard + retry semantiği

`[AutomaticRetry(Attempts = 0)]`: render kredi tüketir ve forward-only'dir → kör retry çift-tüketim/parça-state riski taşır. Bunun yerine `RunAsync` girişinde guard:

- Job `null` → no-op (silinmiş).
- `Completed`/`Failed` → no-op (idempotent re-delivery).
**İki teslim türü ayrı değerlendirilir** — ve fark, işi fail etmenin güvenli olup olmadığını belirler.

*Sweeper teslimi* (`redelivered: true`) yalnız **yaşa** bakılarak üretilmiştir:

- Job `IsPreQueue` **değil** (Validating/RemovingBackground/Rendering) → **hiçbir şey yapmaz**, log'lar ve çıkar. Bu iş bir worker tarafından claim edilmiştir: ya hâlâ render ediyordur (dokunulmamalı), ya da öldüyse Hangfire kendi görünmezlik zamanaşımıyla onu `redelivered: false` olarak geri getirir.
- `IsPreQueue` ve bütçe içinde → no-op (sweep ile pickup arasında yetişmiş).
- `IsPreQueue` ve bütçeyi aşmış → `Queued` ise `AiStudio.Render.NeverStarted`, `AwaitingSource` ise `AiStudio.Render.SourceUploadIncomplete` ile fail. Render etmek yanlış olurdu: kuyumcu dakikalar önce vazgeçip aynı isteği yeniden göndermiş ve **onun için ödemiştir**. Bu satırda ücret hiç çekilmediği için fail bedava.

*Normal teslim* (Hangfire'ın kendi dağıtımı — ilk pickup ya da çökme sonrası yeniden dağıtım):

- `Queued` **değil** → `AiStudio.Render.Interrupted` ile **temiz fail + (çekildiyse) iade**. Burada güvenli, çünkü yaşa değil Hangfire'ın kilit yenilemeyi bırakmış olmasına dayanıyor.
- `Queued` → normal akış.

`OperationCanceledException` (shutdown) yukarı fırlatılır → Hangfire işi yeniden kuyruğa alır → bir sonraki pickup'ta guard onu interrupted olarak kapatır. İş hataları (provider/storage) yakalanır, domain'de `Fail`+iade edilir, **yeniden fırlatılmaz** (Hangfire failed-list'i sadece gerçek altyapı hataları için temiz kalır).

#### `AiStudioJobSweeper` — kuyruk kaydı hiç oluşmamış işler ([dosya](../src/backend/Infrastructure/Services/Background/AiStudioJobSweeper.cs))

Guard yalnızca Hangfire işi **yeniden dağıttığında** çalışır. Bir pencerede kuyruk kaydı hiç oluşmaz: job satırının commit'i (`SaveChangesAsync`) ile `IAiStudioJobQueue.Enqueue` **iki ayrı yazma**, ve arada proses ölürse commit edilmiş bir job'a hiçbir kuyruk kaydı karşılık gelmez — kimse ona bir daha bakmaz, kullanıcının istediği render sessizce hiç olmaz.

`AiStudioJobSweeper` (singleton `BackgroundService`, 1 dk tick + **açılışta bir tur**, `IgnoreQueryFilters()`) bütçesini aşmış **kuyruk-öncesi** (`Queued` / `AwaitingSource`) işleri bulup **yalnızca yeniden kuyruğa atar** — fail/iade/silme yapmaz.

> **Neden yalnız bu iki durum (2026-08-16 düzeltmesi).** Sweep başta *bütün* terminal-olmayan durumları tarıyordu. `StalledAfter`'ı aşan sağlıklı bir render bu yüzden yeniden kuyruğa giriyor, runner da `Queued` olmayan her işi "kesilmiş" sayıp **hâlâ render eden worker'ın altından** işi fail edip iade ediyordu. Bozuk bir şey yoktu; iş sadece yavaştı. Yaş ancak hiçbir worker'ın işi tutamayacağı durumlarda "kayıp" demektir — bu ikisinde öyledir, diğerlerinde değil. Her iş **bir kez** yeniden teslim edilir (in-memory set); aksi halde sweep her tick'te aynı id'yi tekrar kuyruğa atıp gecikmeye sebep olan doluluğu daha da artırırdı. Yapamaz da: şemada "bu iş kuyruğa ulaştı mı" diye bir bilgi yok, elindeki tek dürüst ifade "bu satır bitmemiş ve bütçesini aşmış, buna bir daha bakılsın". Sonucu runner'ın guard'ları verir — hiç başlamamış iş ücretsiz fail, hattın ortasında kalmış olan fail+iade — böylece iade ve S3 temizliği tek nüsha (`FailJobAsync`) kalır. Çift enqueue riskini `AiStudioJob.RowVersion` claim'i kapatıyor.

Tarama tam tablo değil: `AiStudioJobConfiguration` bu sorgu için **filtreli** bir indeks tanımlar (`IX_AiStudioJobs_Created`, `HasFilter("[Status] <> 4 AND [Status] <> 5")`). Tablo hiç budanmadan büyürken "bitmemiş" geçici bir durum olduğundan indeks tasarım gereği neredeyse hep boş kalır — o an uçuşta olan birkaç satır. Tick'in bu kadar sık olabilmesinin sebebi bu. **Uyarı:** filtreli indeks yüzünden `AiStudioJobs`'a **ham SQL ile yazarken** `QUOTED_IDENTIFIER ON` gerekir (sqlcmd'de `-I`); EF her zaman ON gönderdiği için uygulama etkilenmez, harici script'ler etkilenir.

#### Devam eden işin kurtarılması (sayfa yenileme / restart)

Job id, create yanıtından sonra **yalnızca tarayıcının belleğinde** yaşıyordu ve `AiStudioStore` component-scoped: yenileme, yeni sekme ya da uygulama restart'ı store'u sıfırdan kuruyor, iş sunucuda çalışmaya devam ederken ve kredi çekilmişken ekranda üretim yapıldığına dair **hiçbir iz kalmıyordu** — spinner, durum pill'i ve iskelet kartların üçü de aynı signal'leri okuduğu için birlikte düşüyor, sayfa hiç üretim yapılmamış gibi yön galerisine dönüyordu. Kaybolan id'yi geri bulacak bir API de yoktu (`jobs/{id}` id istiyor, kütüphane yalnız bitmiş asset'leri listeliyor).

`GET jobs/active` bunu kırar. `AiStudioJobDto` bu yüzden `Id` + `Channel` + `Kind` taşıyor: id polling'i sürdürmek, kanal iskeletleri işin gerçek oranında çizmek, kind upscale/render ayrımı için — yani **kurtarılmış bir sayfa taze submit edilmiş bir sayfadan ayırt edilemez** olsun diye. `jobs/{id}` ile `jobs/active` aynı şekli döndürmek zorunda olduğundan projeksiyon ve imzalama tek yerde: `AiStudioJobProjection` ([dosya](../src/backend/Application/AiStudio/Studio/Common/AiStudioJobProjection.cs)).

Frontend tarafında `AiStudioStore.resumeActiveJob()` ([dosya](../src/angular/src/app/features/ai-studio/ai-studio.store.ts)) ctor'da bu okumayı yapar; iş dönerse `job`/`busy`/`lastSubmitted`'ı **işin kendisinden** kurup normal polling'e girer. Best-effort: hata toast'lanmaz (başarısız kurtarma zaten görülecek olan boş create ekranını bırakır) ve okuma uçarken bir submit başladıysa kurtarma atlanır — taze eylem kurtarılmışı ezer.

#### Bayatlık bütçeleri — bir iş ne zaman ölü sayılır ([dosya](../src/backend/Domain/AiStudio/Studio/AiStudioJob.cs))

Tek bir eşik yok, **iki** var, çünkü bir işin neyi beklediği durumuna göre değişiyor:

| sabit | değer | neyi bekliyor | meşru süresi |
| --- | --- | --- | --- |
| `UnclaimedAfter` | 2 dk | kuyruktan alınmayı | saniyenin altı (bildirim güdümlü kuyruk) |
| `StalledAfter` | 5 dk | render'ın kendisini | 180 sn sağlayıcı beklemesi + ~2 dk indirme/kodlama/yükleme |

Tek sayı kullanmak ikincisini birincisine rehin ediyordu: ilk saniyesinde kaybolmuş bir iş, bir render'ın tamamı kadar süre ekranda dönüyordu. Ayrım bunu kaldırır — kayıp bir iş **en kötü 3 dakikada** (2 dk bütçe + 1 dk tick) dürüst bir hata kartına döner, sağlıklı bir render'a ise dokunulmaz.

`StalledAfter`, `AiStudio:Queue:PollTimeoutSeconds` tavanından (180 sn) türer; o yüzden ikisi `AiStudioStalenessBudgetTests` ile birbirine kilitlidir — config'den poll timeout'u yükseltmek çalışan render'ları iptal ettireceği için `[Range]` tavanı da 180'de tutulur. Birini oynatırsan test hangi ikisinin çeliştiğini söyler.

Kural **tek yerde**, `AiStudioJob` üzerinde: runner yüklü varlıkta `IsPastBudget(now)`, sweeper ve `jobs/active` sorgusu ise `PastBudget(now)` / `WithinBudget(now)` expression'ları üzerinden okur. Sweeper'ın "öldü" dediği bir işi ekranın "çalışıyor" göstermesi bu yüzden mümkün değil.

#### Edit dalı (`RunAsync` → `RenderEditAsync`, `Kind=Edit`)

Iterate-edit işleri render hattının kısaltılmışıdır: yaratıcı yön çözümlenmez, reproduce recipe yoktur ve **arka plan kaldırma atlanır** (girdi zaten bitmiş bir render; `StartBackgroundRemoval` + `StartRendering` art arda, aradaki durum hiç persist edilmez — istemci yanıltıcı "arka plan kaldırılıyor" görmez). Kaynak **indirilmez** (2026-07-05): `job.SourceImageKey` (= düzenlenen asset'in kendi S3 objesi) presigned URL olarak `ProviderImageInput.Url` ile modele verilir — fal görseli doğrudan S3'ten çeker, sunucudan bayt geçmez ve base64 şişmesi yoktur; kaynak asset create-render arası silindiyse kredi çekilmeden temiz fail. Tek prompt `ISceneComposer.ComposeEdit(EditBrief)` ile kurulur (güçlü fiil + tek talimat + kimlik kilidi + "sahne/ışık/kompozisyonu aynen koru" + kısa kapanış); ücret = kanal tanımının 1 varyasyonu; persist aynı `PersistVariationsAsync` (kaynak asset'in `RecipeJson`/`CreativeDirectionKey`'i düzenlenmiş varyasyona geçer — görünüm değişmez; planlayıcı **tekrar çağrılmaz**). Tek spec olduğundan kısmi başarı bütünüyle başarı/başarısızlığa iner; başarısızlıkta `FailJobAsync` tam (tek varyasyonluk) ücreti iade eder.

#### Upscale dalı (`RunAsync` → `RenderUpscaleAsync`, `Kind=Upscale`)

Print/4K işleri üç hattın en kısasıdır: sahne yok, composer prompt'u yok, **arka plan kaldırma yok** — içerik girdiğiyle BİREBİR aynı, sadece büyük çıkmalıdır ("beğenirse upscale", asla regenerate; playbook §6). Kaynak edit dalıyla aynı şekilde **indirilmez** (2026-07-05): `job.SourceImageKey` (= kaynak asset'in S3 objesi, kopyasız) presigned URL olarak verilir; ücret **sabit `AiStudioChannels.UpscaleCreditCost` (1 kredi)** — kanal maliyetinden bağımsız, çünkü iş (tek görselin piksel büyütmesi) kanaldan bağımsız aynıdır. Provider çağrısı `IAiImageProvider.UpscaleAsync(imageUrl)`: fal implementasyonu kaynağın GERÇEK boyutunu URL'den **ranged GET ile yalnız başlık baytlarını** çekip okur (`Image.IdentifyAsync`; çok-MB'lık master sunucudan hiç geçmez) ve `upscale_factor`'ı hedefe göre hesaplar (`UpscaleTargetLongEdge`, default 4096; ×1–×4 clamp — social 1080 ve premium 2560 aynı baskı hedefine iner), SeedVR2'ye aynı URL'i `image_url` olarak gönderir, `{ image: { url } }` yanıtını **Q95** (`WebpEncoding.PrintQuality`) WebP'ye çevirir. Persist aynı `PersistVariationsAsync` — kaynak asset'in `RecipeJson`/`CreativeDirectionKey`'i 4K master'a geçer ("bu tarzda üret" 4K görselden de çalışır), `ModelId` = upscale modeli (satırın "bu bir upscale çıktısı" kaydı). Create tarafında **upscale'in upscale'i reddedilir** (`AiStudio.Upscale.AlreadyUpscaled` 409 — piksel zaten hedefte, ikinci geçiş sıfır kazanca kredi keser); FE de 4K master kartlarda butonu gizler.

#### Render adımları (`RunAsync` → `RenderAsync`)

0. **Plan kur (planlayıcı + composer):** yaratıcı yön çözümlenir — `job.CreativeDirectionKey` (blank → `"auto"`; yön create sonrası zorla silindiyse de `"auto"`'ya düşer, job hard-fail olmaz) `CreativeDirections`'tan okunur. `AiStudioChannels.Definition(job.Channel)` ile kanal reçetesi bir kez çözülür (output shape, tier, kredi maliyeti, `options.CurrentValue.FalAi.ModelForTier(tier)` canlı okuma ile per-tier model). Recipe-reuse ise (`job.SourceRecipeAssetId`) kaynak asset'in `RecipeJson`'ı `RenderRecipe.FromJson` ile yüklenir (tolerant okuyucu; `IgnoreQueryFilters` + `TenantId` re-scope; null/bozuk → normal taze render'a düşer, uyarı loglanır) — reproduce ise planlayıcı **hiç çağrılmaz**, kaynağın `Plan`+`Angle`'ı pinlenir. Aksi halde `ICreativeSetPlanner.PlanSetAsync` (kaynak görsel + yön + kanal + kullanıcı yönü ile — **`CreativeSetRequest`'te `JewelryType` YOK**, model görselden kendi tespit eder) `VariationCount` kadar `CreativeScenePlan` + set-seviyesi `jewelryType`/`metalColour` tespitini tek **`CreativeSetResult`** içinde üretir (LLM hata/timeout → **iş `AiStudio.Render.ScenePlanningFailed` ile düşer ve kredi iade edilir**; fallback yalnız `AiStudio:Planner:ThrowOnFailure=false` ile açılır, §5.3). Tip **kategori-öncelikli** çözülür: `job.JewelryType` hâlâ `Unknown` ise (upload yolu) planlayıcının tespiti job'a geri yazılır (asset'ler persist edilmeden önce, stats bozulmaz); reproduce hiç vision çağırmadığından metal rengi her zaman `Unknown` kalır (eski ürünün rengi yeni ürüne asla sızmaz, §5.2). **`CreativeBrief`** (`JobId` + yön `Key`/`DirectionSentence`/`Avoid` + kanal + adet + jewelryType + **metalColour** + userDirection + `Plans` + reproduce) → `composer.Compose(brief)` → N adet `RenderVariation{Prompt, SystemPrompt, Seed, RecipeJson}` (composer planı + kod-sahipli `AngleFreedom` bütçesini derler, §5.4). Her biri `RenderSpec`'e map'lenir (ortak `ModelId`/`Width`/`Height`/`Tier` eklenir).
1. `StartValidating` → keyless guard (boş `SourceImageKey` ise `AiStudio.Render.SourceMissing` ile temiz fail) → `storage.GetExternalDownloadUrl` ile 15 dakikalık S3 presigned URL üretilir (sunucu indirmez).
2. `StartBackgroundRemoval` → `provider.PrepareSourceAsync(sourceUrl)`. **Varsayılan `Queue:SkipBackgroundRemoval=true`** (playbook §2, doğrudan-gönder): provider cutout modelini çağırmaz ve presigned URL'i **aynen** 4. adıma taşır — indirme/yeniden kodlama yok, tek bayt sunucudan geçmez (2026-08-15; eskiden burada gereksiz bir indir+PNG encode vardı). Durum makinesi yine `RemovingBackground`'dan geçer, yalnız cutout adımı atlanır. `false` = BiRefNet cutout'u (opt-in yedek); o durumda temiz görüntü bellekte doğar ve in-memory PNG olarak taşınır — bunu yalnız inline veri kabul eden satıcılar tüketebilir (§7).
3. **Kredi tüketimi** (`ConsumeAsync`, `VariationCount × channelDef.CreditCost` = kanal-tier maliyeti, `decimal`) → `StartRendering(totalCredits)`.
   > `CreditWalletService` her işlemini kendi izole `DbContext`'inde çalıştırdığından, kredi çekimi runner'ın change-tracker'ına dokunmaz — `job` attach kalır ve baştan sona tek referansla taşınır (Complete'e kadar).
4. `GenerateVariationsAsync([cleanedSource], specs)` → N varyasyon **eşzamanlı** render edilir (`Task.WhenAll`; her biri bağımsız bir fal kuyruğu turu, çıktı sırası = spec sırası), her spec kendi prompt/seed/size'ıyla bir çıktı. Dönüş **varyasyon-başına `Result<Stream>` listesi**dir (Faz 2 — kısmi başarı): **hepsi** patladıysa job klasik yoldan fail olur (tam ledger-netting iadesi); en az biri başarılıysa başarılılar teslim edilir. `PersistVariationsAsync` iki fazlı: **(1)** yalnız **başarılı** varyasyonlar S3'e **eşzamanlı** yüklenir (patlayan varyasyon slotunu korur — hayatta kalanların ordinal'ı `index+1` olarak değişmez, S3 key/DB satırı/dosya adı plan ile hizalı kalır), **(2)** her `AiStudioAsset` satırı **sıralı** eklenir (EF `ChangeTracker` thread-safe değil; provenance: `ModelId`, `Seed`, `ComposedPrompt`, `RecipeJson`, `CreativeDirectionKey`, `Channel`, `JewelryType`, `Tier` — hepsi `VariationStamp`/composed[i]'den; `RenderVariation.SystemPrompt` persist edilmez — `JewelryType`'ın saf fonksiyonu olduğundan reproduce'de yeniden üretilir, ekstra kolon gerekmez). Asset satırları tek `SaveChanges`'te yazılır → kısmi yüklemede yarım DB satırı kalmaz.
   > **Varyasyon-bazlı iade:** patlayan varyasyon sayısı × kanal kredi maliyeti, `RefundConsumedAsync`'in opsiyonel **`amount` sınırıyla** iade edilir — tutar her zaman defterdeki kalan borçla (`outstanding`) sınırlanır, aynı `refundRef` altına yazıldığı için sonra çalışabilecek tam-iade netting'i **kalanı** iade eder; iki yol üst üste binemez. İade, Complete `SaveChanges`'inden **önce** koşar: süreç tam o arada ölürse job non-terminal kalır → re-entrancy guard → `FailJobAsync` netting ile tamamlar. İade Result-failure verirse loglanır (manuel mutabakat) ama job fail edilmez — teslim edilen görseller gerçek.
5. `Complete`.

**Submit retry(1) — yalnız kesin redde:** satıcı, submit POST'una **hata status'üyle cevap verdiyse** istek kuyruğa hiç girmemiştir → fatura yok → tek sessiz retry güvenlidir. POST'un kendisi **fırlattıysa** (cevap kaybı) veya poll timeout olduysa durum belirsizdir — satıcı üretmiş ve faturalamış olabilir — **asla retry edilmez** (§12 çifte-fatura koruması). Fallback modeli bilinçli olarak YOK (bkz. §12 karar defteri).

#### Red sınıflandırması — `RejectionKind`

Bir red "tekrar denenir mi?"den fazlasını söyler: **kimin düzelteceğini** de. `SubmitOutcome.Rejected`
bu yüzden bool değil `RejectionKind` taşır (`Retryable` ondan türer: `Kind is Transient`).

| kind | ne demek | dönen hata | retry | log |
| --- | --- | --- | --- | --- |
| `Request` | bu istek reddedildi (payload, model, moderation) | `Provider.Rejected` | yok | `Error`, varyasyon başına |
| `Account` | satıcı **hesabı** hiçbir isteği karşılayamıyor (bakiye/anahtar) | `Provider.AccountUnusable` | yok | **`Critical`, iş başına 1** |
| `Transient` | rate limit / satıcı arızası | `Provider.Rejected` | 1 kez | `Error` |

`Account` ayrı, çünkü **tek satıcı hesabı tüm tenant'lara hizmet eder**: bakiye bitince biri dolduranadek
herkesin sıradaki her işi düşer. İş başına tek satır, `QueuedImageProvider` scoped olduğu için bir
`Interlocked` alanıyla (varyasyonlar eşzamanlı submit edilir).

> **kie tuzağı:** hatalar HTTP 200 + gövdedeki `code` ile gelir. Aynı sayı iki seviyede farklı şey demek,
> bu yüzden iki sınıflandırıcı: `ClassifyTransport` (gerçek 5xx = `Transient`) ve `ClassifyEnvelope`
> (gövdedeki `500` = kie'nin payload-doğrulama kodu = `Request`). Tek metot 5xx'i yanlış sınıflar.

Hata yönetimi: `FailJobAsync` taze scoped `DbContext` ile reload eder (yarı-uygulanmış tracked değişiklikler bozmasın), ardından:

- **İade defterden** yapılır — `RefundConsumedAsync(ConsumeRef(id), RefundRef(id))`. Job'un `CreditsCharged` alanına bağlı değildir; idempotenttir.
- **İki alan yazar:** `FailureCode` (`Error.Code`, truncate **edilmez** — kullanıcı mesajının çözümlendiği anahtar) ve `FailureReason` (geliştirici metni, 1024'e truncate).
- **S3 prefix temizliği (best-effort):** `assets.DeleteJobAssetsAsync(tenantId, id, variationCount)` — başarısız denemenin yazdığı nesneleri (source + kısmi varyasyon yüklemeleri) deterministik aday anahtarlarla (`source.webp` + `0..n-1.webp`) `DeleteManyAsync` ile siler. DB satırları hiç commit olmadığından bu nesnelere başka kimse referans vermez. Fail-write'tan **sonra** ve **asla fırlatmadan** çalışır.

`EnsureSuccess(result, step)` başarısızlıkta **`AiStudioRenderException`** fırlatır — `Error`'ın **kendisini** taşır, ondan üretilmiş bir metni değil. `Message` eskisiyle birebir aynı formatta (`[{step}] {Error.Code}: {Error.DeveloperMessage}`) ve `FailureReason`'a düşer; `Error.Code` ise `FailureCode`'a. Beklenmeyen bir istisna (gerçek bug) `AiStudioErrors.RenderUnexpected` koduyla kaydedilir, böylece **kodu olmayan başarısız iş kalmaz**.

> **Planlayıcı fallback'i varsayılan KAPALI (2026-08-16, kullanıcı kararı).** Bir planlama hatası artık
> deterministik yedek planlara düşmek yerine işi düşürür (`AiStudio.Render.ScenePlanningFailed` + iade).
> Gerekçe kuzey-yıldızı: sessizce donuklaşan bir görsel "başarı" değildir — kuyumcu ona kredi öder, saklar ve
> yayınlar; başarısız bir render iade edilip tekrar denenebilir, sessizce zayıflatılmış olan geri alınamaz.
> Kabul edilen bedel: geçici bir satıcı kesintisi artık render'ları düşürür. `ThrowOnFailure=false` ile
> bilinçli olarak kalite yerine erişilebilirlik seçilebilir.
>
> Karar **tek yerde**: iki planlayıcı client'ı her zaman null döner (fail-soft), ne yapılacağına yalnız
> `CreativeSetPlanner` karar verir. Önce ikisi de bakıyordu, client'ın istisnası yarışı kazanıyor ve kuyumcu
> kodlu mesaj yerine genel "beklenmeyen hata" görüyordu.

#### Kullanıcıya giden hata mesajı

| alan | kim okur | DTO'da |
| --- | --- | --- |
| `FailureCode` | çözümleme anahtarı + destek | ✅ `failureCode` |
| `failureMessage` | kuyumcu — okuma anında `ILocalizer` ile çevrilir | ✅ |
| `FailureReason` | yalnız log (ham satıcı gövdesi, S3 operasyon adı, model id taşır) | ❌ |

Çeviri **okuma** anında, çünkü runner bir Hangfire işçisi: isteği yok, `Accept-Language`'i yok. Satıra tek
dil dondurmak kullanıcı dil değiştirince yanlış olurdu. Bilinmeyen/boş kod genel bir cümleye düşer, asla
geliştirici metnine. `ErrorTranslationTests` tüm domain için kod kapsamını + üç dosyanın paritesini,
`AiStudioErrorTranslationTests` ise mesajların satıcı adı / kod öneki içermemesini kilitler.

### Asset — `AiStudioAsset` ([dosya](../src/backend/Domain/AiStudio/Studio/AiStudioAsset.cs))

`FullAuditableEntity<int>, ITenantEntity` (soft-deletable — ödenmiş görsel, silme geri-getirilebilir olmalı ve analitik silinen satırları saymaya devam etmeli; §12). Temel: `JobId`, `AssetKey` (tam S3 key), `VariationNumber` (1-based, 1..N — S3 key/dosya adı ve kullanıcıya gösterilen sıra). Tenant kütüphanesinin satırı.

**Per-varyasyon provenance:** her varyasyonun kendi prompt/seed'i olduğundan bu alanlar job'da değil **asset'te** durur — `ModelId` (üreten model, ör. `fal-ai/nano-banana-2/edit`), `Seed` (iç/teknik; kuyumcuya gösterilmez — Gemini ailesinde determinizm garantisi yok, provenance amaçlı), `ComposedPrompt` (≤2000), `RecipeJson` (**`RenderRecipe`** — recipe-reuse'in kaynağı: yön + `CreativeScenePlan` + `AngleFreedom` + kullanıcı yönü; `VariationIntent` alanı 2026-07-25'te düştü, bkz. §10), `CreativeDirectionKey` (yön sonradan rename/deactivate olsa da satır kendini açıklar), `Channel` + `Tier` + `JewelryType` (oran/maliyet/analitik denetimi — asset kendi satırından okunur, job'a join gerekmez), `SourceRecipeAssetId?` (bu varyasyon başka bir asset'in tarzında üretildiyse), `IsFavorite` (kütüphane "favoriler" filtresi). Planlayıcının ürettiği `CreativeScenePlan` (`concept`/`surface`/`composition`/`lighting`/`colorRelation`/`propApproach`) analitiğe **girmez** — yalnız `RecipeJson` içinde saklanır (§5.3).

---

## 5. Yaratıcı Katman — Yaratıcı Yön · Kanal · Composer

**İlke:** yaratıcı yön (`CreativeDirection`) gevşek bir "dünya" cümlesi verir; bir **vision LLM planlayıcı** (`ICreativeSetPlanner`) job'un tüm varyasyonlarını **kaynak görseli görerek, tek çağrıda birlikte** planlar — aynı yön ruhunda ama gerçekten farklı `CreativeScenePlan`'ler üretir; `DirectionComposer` bu planı + kullanıcı cümlesini + **kod-sahipli açı bütçesini** (`AngleFreedom`) **kısa, yapılandırılmış, ürün-sıkı/sahne-gevşek** bir prompt'a **deterministik** olarak derler. Kimlik/koruma katmanı **ayrı bir kanaldadır** — fal'ın `system_prompt` alanına gider, yaratıcı prompt'a karışmaz. Tüm kimlik-kilidi/guardrail tek yerde (`JewelryIdentityRules`). İnsansız, ürün kimliği birebir korunan, kanallar arası tutarlı görseller hedefi.

> Yaratıcı **standart** — ürün-tipi sunumu, yaratıcı yönler, plan-güdümlü çeşitlilik, kimlik kuralları — [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md) §5'tedir. Bu bölüm o standardın **Motor v2 + CreativeSetPlanner** (2026-07-24/25) implementasyonunu belgeler. Eski "beş bağımsız zar" (Placement/Lighting/Palette/Props/Role — çelişen kamera/poz emirleriyle "hep dik yüzük" + monotonluk üreten kök neden) tamamen söküldü; `SceneFamily`/`SceneContent`/`TemplateSceneComposer`/`JewelryRenderRules`/`CompositionRole`/`LightMode`/`VariationMode` migration'da düşürüldü. Onun yerine geçen `VariationIntent` (set-seviyesi sabit dörtlü niyet) da 2026-07-25'te **CreativeSetPlanner** ile değiştirildi (§5.3) — çeşitlilik artık soyut bir niyet sıfatından değil, LLM'in job'a özel plandığı somut sahnelerden geliyor.

### 5.1 Yaratıcı yön modeli — `CreativeDirection` ([dosya](../src/backend/Domain/AiStudio/Studio/Directions/CreativeDirection.cs))

Global katalog (tenant'a bağlı **değil**), SuperAdmin/seed yönetimli; soft-deactivate (`IsActive`). Bir yön **donmuş sahne değil, modelin her üretimde yeniden yorumladığı gevşek bir "dünya"dır** — ama artık her zaman **somut bir sunumu** adlandırır (örn. "Karanlık & Dramatik" her seferinde aynı siyah zemini üretmez, koyu mermer / siyah cam / kadife / chiaroscuro arasından yaratıcı seçer — istenen çeşitlilik tam bu; §5.6). Alanlar:

- `Key` (kararlı, URL-safe, `ToLowerInvariant`, değişmez), `DisplayName`, `Description`
- `SortOrder` (düz grid'in TEK sıralaması — grup yok), `IsActive`, opsiyonel `ThumbnailKey` (kapak; yalnız `SetThumbnail` yazar)
- **`DirectionSentence`** — prompt'a düşen tek cümlelik gevşek dünya cümlesi (katı reçete DEĞİL; modelin somut prop/palet/ışığı kendi doldurması için)
- **`Avoid`** — yöne-özel negatifler (evrensel insan-yok/kimlik-koru kuralları burada **değil** — composer'da). Eski `SceneContent`'in `PropPool`/`PalettePool`/`PlacementPool`/`CompatibleLightModes` havuzları **yoktur** — çelişen "beş zar"ın kaynağıydılar.
- **`SurfaceMode`** (`Grounded` | `Seamless` | `ConceptLed`, 2026-07-31) — ürünün altında **somut bir yüzey olup olmadığı**: composer'ın temas-gölgesi/yansıma cümlesini bundan seçer (§5.4). Serbest metin `DirectionSentence`'tan çıkarılamayacak tek fiziksel gerçek, ve yanlışı pahalı: `white-packshot`'ın prompt'u bir dönem hem "yüzeyde dursun, yumuşak temas gölgesi" emrediyor hem de kendi `Avoid`'inde temas gölgesini yasaklıyordu — **kendi kendiyle çelişen prompt**. Kod-sahipli ve yön başına sabit olduğundan deterministik fallback yolunda da tutar (planlayıcının `concept` serbest metnine bakan bir "float ise atla" kaçamağı orada hiç tetiklenmiyordu — `FallbackScenePlanner`'ın dört planı da bir yüzey adlandırır). Katalogda `Seamless` yalnız `white-packshot`, `ConceptLed` yalnız `surprise-me`; kalan hepsi `Grounded` (`CreativeDirectionCatalogTests` bunu kilitler). `DirectionDto`'ya **sızmaz** — `DirectionSentence`/`Avoid` gibi iç prompt içeriğidir.

**Gizli `auto` yönü:** kullanıcı yön seçmezse `CreativeDirectionKey` yine dolar → provenance her zaman mevcut, her job'un/asset'in/analitik olayın bir yaratıcı yön künyesi olur. Seeder onu `IsActive=false` üretir (picker'da görünmez) ama "auto" aktiflik kontrolünden **muaftır** (blank seçimin güvenli varsayılanı; §4). `LightMode`/ışık-ekseni **tamamen kalktı** — yön gevşek bir dünya; ışığı da model yorumlar (prompt yalnız "metalin gerçek rengini koruyan profesyonel kuyum ışığı" ile kimlik lehine sınırlar).

### 5.2 Kanal modeli — `AiStudioChannel` / `AiStudioChannels` ([dosya](../src/backend/Domain/AiStudio/Studio/AiStudioChannel.cs))

Kanal = "görseli **nerede** kullanacaksın" → oran + kalite **tier** (`AiImageTier` Social/Premium) + kredi. Görünümle (yaratıcı yön) **bağımsız eksen**. `AiStudioChannels` static tablosu **tek doğruluk kaynağıdır**: kredi ön-kontrol, tahsilat ve provider isteği (oran→`aspect_ratio`, tier→`resolution`) aynı tabloyu okur. (fal edit modellerinin **piksel boyut alanı yoktur** — W×H yalnızca orana ve tier'a çevrilir; §7.) `CreditCost` artık **`decimal`** — premium 1.5'i iç birim numarası olmadan doğrudan taşır.

| Kanal         | Master (W×H) | Oran | Tier    | Kredi/var. |
| ------------- | ------------ | ---- | ------- | ---------- |
| InstagramFeed | 1080×1350    | 4:5  | Social  | 1.0        |
| StoryReels    | 1080×1920    | 9:16 | Social  | 1.0        |
| Square        | 1080×1080    | 1:1  | Social  | 1.0        |
| Website       | 1920×1080    | 16:9 | Social  | 1.0        |
| Ecommerce     | 2048×2048    | 1:1  | Premium | 1.5        |
| Magazine      | 2048×2560    | 4:5  | Premium | 1.5        |

Ayrıca `AiStudioChannels.UpscaleCreditCost = 1.0` (Print/4K, kanaldan bağımsız sabit — iş her kanalda aynı). Tier → model: `AiStudioOptions.FalAi.ModelForTier(tier)` (Social/PremiumModelId; §7). `AiStudioChannels.All` create-flow picker'a API'den (`GET channels`) servis edilir → frontend oran/maliyet gösterimi tahsilattan asla sapmaz.

### 5.3 Çeşitlilik motoru — `ICreativeSetPlanner` (CreativeSetPlanner, spec 2026-07-25)

**Kanıt:** Motor v2'nin ilk hâli 4 varyasyonu sabit bir `VariationIntent` dörtlüsüyle (Commercial/Editorial/AlternativeComposition/Bold) çeşitlendiriyordu — canlı üretimde 4 kare **promptunun %95'i birebir aynı** çıktı (tek değişen soyut niyet sıfatıydı); somut sahne (`DirectionSentence`) dördünde de aynı olduğundan model aynı sahneyi dört kez boyuyordu, üstelik 4 varyasyon birbirini görmeyen 4 ayrı fal çağrısıydı → set-düzeyi koordinasyon yoktu. **Kök neden:** çeşitlilik soyut bir niyet sıfatından geliyordu, somut sahne tasarımından değil.

**Karar:** yapılandırılmış hibrit planlayıcı — serbest bir "LLM prompt yazarı" DEĞİL. `ICreativeSetPlanner` ([seam](../src/backend/Application/Common/Interfaces/AiStudio/ICreativeSetPlanner.cs)) job başına **tek çağrıda**, kaynak görseli (vision) görerek, seçilen yönün ruhunda ama birbirinden gerçekten farklı `CreativeScenePlan[]` üretir — **ve aynı çağrıda** (2026-07-25, planlayıcı v2) ürünün `JewelryType`'ını ve `MetalColour`'ını da tespit eder, ikisi tek **`CreativeSetResult`** içinde döner:

```csharp
Task<CreativeSetResult> PlanSetAsync(CreativeSetRequest request, CancellationToken ct);
// public sealed record CreativeSetResult(JewelryType JewelryType, MetalColour MetalColour, IReadOnlyList<CreativeScenePlan> Plans);
```

**İki katman, zıt sorumluluk:**

| Katman | Sahibi | İçerik |
|---|---|---|
| Yaratıcı (sahne, kompozisyon, ışık atmosferi, prop yaklaşımı) | **LLM planlayıcı** (`ICreativeSetPlanner`) | Değişken, çeşitli, yön-ruhuna bağlı |
| Güvenlik/kimlik/açı/entegrasyon/assembly | **Deterministik kod** (`DirectionComposer` + `JewelryIdentityRules`) | Sabit, kelimesi kelimesine, LLM ezemez |

**`CreativeScenePlan`** ([dosya](../src/backend/Application/AiStudio/Studio/Rendering/CreativeScenePlan.cs)) — kısa, yapılandırılmış, saklanabilir/doğrulanabilir kayıt; **nihai prompt değil**:

```jsonc
{
  "concept":       "intimate premium gifting",   // baskın sahne fikri (kısa)
  "surface":       "open velvet jewelry case",   // yüzey/ortam
  "composition":   "close and product-dominant", // kompozisyon yaklaşımı
  "lighting":      "warm restrained glow",        // ışık atmosferi (yön ruhuna bağlı)
  "colorRelation": "deep green with warm gold",   // renk ilişkisi
  "propApproach":  "minimal, one supporting prop" // prop yaklaşımı
}
```

**`angleFreedom` planın parçası DEĞİL** — açı bütçesi kod tarafından yönetilir (§5.4). Planlayıcının kimlik/geometri/açıya dokunması yasak; system-instruction kuralları koddan sabit verilir: (1) tüm planlar aynı seçilen yön ruhunda kalır, (2) planlar birbirinden **en az 3 eksende** ayrışır (concept/surface/composition/lighting/colorRelation/propApproach), (3) set içinde aynı baskın sahne/prop düzeni **tekrar etmez**, (4) ürün tipine uygun sunum (yüzük/kolye/küpe/bilezik/set farklı ister), (5) kimlik/geometri/açıya **asla dokunmaz**, (6) yalnız yapılandırılmış JSON — serbest metin/kimlik kuralı/açı komutu yazmaz, (7) `colorRelation` **yalnız sahne/prop paletini** tarif eder, ürünün metalinin rengini asla adlandırmaz ("gold"/"rose gold"/"copper"/"silver" yazamaz) — metal rengi ayrı, pozitif bir kilitle korunur (§5.2).

**Set-seviyesi tespit (`jewelryType`/`metalColour`, planlayıcı v2):** `plans` dizisinin **üstünde** duran iki alan — ürün tüm varyasyonlarda aynı olduğundan plan-başına değil set-başına bir kez döner. `jewelryType` katı enum (`ring|necklace|earring|bracelet|set|unknown`), `metalColour` katı enum (`yellow gold|white gold|rose gold|two-tone|other`) — ikisi de serbest metin değil, plan doğrulamasının hata oranını yükseltmez. `jewelryType` yalnız kategori tip vermediğinde (upload yolu) kullanılır; `metalColour` `system_prompt`'taki pozitif metal-kilidini besler (§5.2/§5.4).

**`CreativeSetPlanner`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/CreativeSetPlanner.cs)) — provider-agnostic orkestratör: wire-format'ı `IPlannerClient` ([seam](../src/backend/Application/Common/Interfaces/AiStudio/IPlannerClient.cs)) arkasındaki somut client'a bırakır — test'te sahte istemci verilir. İki somut client, ikisi de her zaman kayıtlı (typed HttpClient), `AiStudio:Planner:Provider` config anahtarıyla A/B görsel-kalite karşılaştırması için seçilir (varsayılan `Anthropic`): **`AnthropicPlannerClient`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/AnthropicPlannerClient.cs)) — Anthropic **Claude Haiku 4.5** (vision + zorlanmış tool-call ile structured output); **`OpenAiPlannerClient`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/OpenAiPlannerClient.cs)) — OpenAI **gpt-5-mini** (vision + strict `json_schema` `response_format` ile structured output; gpt-5* modellerde `reasoning_effort`, diğerlerinde atlanır). `CreativeSetPlanner` ham LLM JSON'unu (`{jewelryType, metalColour, plans}`) tam `VariationCount` kadar **doğrulanmış** plana + tip/renk enum'larına indirger (tanınmayan/eksik tip ya da renk **sessizce `Unknown`'a** düşer, §5.2); sayı yetersizse veya bir plan doğrulamadan geçmezse **iş başarısız olur** (`AiStudio.Render.ScenePlanningFailed`, kredi iade) — kısmi/karışık bir set asla dönmez. Fallback'e düşmek opt-in'dir (`ThrowOnFailure=false`).

**Doğrulama** — `CreativeScenePlanValidator` ([dosya](../src/backend/Infrastructure/Services/AiStudio/CreativeScenePlanValidator.cs)): boş/120 karakterden uzun alanları ve enjeksiyon riski taşıyan ifadeleri (açı komutları — "from behind"/"high angle"/"rotate" vb. —, insan/el referansları — "model wearing"/"on a finger" vb. —, "ignore"/"disregard" gibi talimat-ezme dili) reddeder. Talimat hiyerarşisi: planlayıcının system-instruction'ı otoritedir; kullanıcının serbest metni yalnız **yaratıcı tercih** girdisidir, kimlik/açı/divergence kurallarını asla ezemez — kimlik kuralları zaten planlayıcı tarafından yazılmaz (§5.4), bu yüzden enjeksiyon kimlik katmanına ulaşamaz.

**`FallbackScenePlanner`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/FallbackScenePlanner.cs)) — **varsayılan olarak KAPALI** (2026-08-16). İki yerde çalışır: reproduce ("bu tarzda üret", planlayıcının çıktısı zaten atılacağı için vision çağrısı hiç yapılmaz) ve `ThrowOnFailure=false` ile açıkça istendiğinde. Yön-agnostik dört sabit yapısal kompozisyon (temiz/ürün-baskın · stilize/bol negatif alan · atmosferik/sinematik · grafik/merkezi): yön-agnostik dört sabit yapısal kompozisyon (temiz/ürün-baskın · stilize/bol negatif alan · atmosferik/sinematik · grafik/merkezi). Yön ruhu yine `DirectionSentence`'tan geldiğinden fallback seçilen yönle asla çelişmez; render başarısız olmaz, yalnız log'lanır (north-star: sessiz jenerik kalite kaybı gözlenir).

**Sağlayıcı/veri-işleme notu:** planlayıcı Anthropic ve/veya OpenAI'ı **yeni alt-işleyici(ler)** olarak ekler — tenant ürün görselleri bugünkü tek sağlayıcı fal.ai'nin yanında, config'te seçili olan sağlayıcıya da gider; anahtarlar `AiStudio__Anthropic__ApiKey` / `AiStudio__OpenAi__ApiKey` (`.env`, secret) — eksikse planlayıcı **başlatmayı engellemez**, sessizce fallback'e düşer (§11). Anthropic `system_prompt` / OpenAI `messages[0].role=system` fal'da **garanti değildir**, "yüksek öncelikli talimat kanalı"dır — asıl savunma yine kimlik kilidinin prompt'a zorlanması + iyi kaynak görsel + `safety_tolerance`.

### 5.4 Composer — `ISceneComposer` → `DirectionComposer` + `JewelryIdentityRules` (iki kanal: prompt + `system_prompt`)

Seam adı `ISceneComposer` korundu; varsayılan implementasyon **`DirectionComposer`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/DirectionComposer.cs)) — composer'ın kendisinde **LLM çağrısı YOK**, planlayıcının ürettiği `CreativeScenePlan[]`'i tüketen saf/deterministik bir "sanat yönetmeni". İki metot: `Compose(CreativeBrief) → IReadOnlyList<RenderVariation>` (N × `RenderVariation{Prompt, SystemPrompt, Seed, RecipeJson}`) ve `ComposeEdit(EditBrief) → RenderVariation`. Aynı brief → aynı çıktı.

- **İki ayrı kanal:** kimlik/koruma katmanı artık yaratıcı prompt'a **karışmaz** — `RenderVariation.SystemPrompt` üzerinden fal'ın ayrı `system_prompt` alanına gider (`JewelryIdentityRules.IdentityLock(type) + MetalColourLock(colour) + EndGuard(type)`, boş dönen kilit `Where` ile elenir — çift boşluk sızmaz); planlayıcının dili kilit-dilini hiç görmez.
- **Ana prompt formülü** (`DirectionComposer.BuildPrompt`, playbook §5.4): `Edit the provided image into a premium jewelry campaign photo set in {Direction.Sentence}.` → **plan cümlesi** (`Scene: {concept}, on {surface}. Composition: {composition}. Lighting: {lighting}. Colour: {colorRelation}. Props: {propApproach}.`) → **kod-sahipli açı cümlesi** (§ aşağı) → **ölçülü stil** (`restrained styling`) → **kadraj cümlesi** (`Reframe`, aşağı) → **yüzey/temas cümlesi** (`SurfaceMode`'a göre, aşağı) → **metalin gerçek rengini koruyan profesyonel kuyum ışığı** (`professional jewelry lighting`) → {oran} kompozisyon → [kullanıcı yönü] → sondaki `JewelryIdentityRules.EndGuardMainPrompt(avoid)` (yöne-özel negatifler). **Kritik:** yansıma/ışık/gölge kimlik kilidinde değil bu cümlelerdedir — ürünün sahneye oturması (yapıştırılmış-görüntü panzehiri) buna bağlı. Cümleler `+` ile birleştirilen serbest parçalar değil, **adlandırılmış sabitler** (`AngleAnchored`/`AngleSubtle`/`Reframe`/`GroundedSurface`/`SeamlessSurface`/`ConceptLedSurface`) — her biri tek satır, çünkü testler tam ifade üzerinden assert eder.
- **Kadraj (`Reframe`):** edit modeli kaynak fotoğrafın kadrajını/ölçeğini miras alıyordu — dar bir yakın çekim kaynak, kareyi kenardan kenara dolduran bir ürün üretiyordu. Prompt artık açıkça yeniden kadrajlamayı, her yönde dengeli marj bırakmayı ve kenara taşmamayı emreder.
- **Yüzey/temas — `SurfaceMode` ile seçilir (2026-07-31):** üç cümle karşılıklı dışlayıcıdır, dolayısıyla bir prompt temas gölgesini aynı anda hem emredip hem yasaklayamaz. `Grounded` → "tanımlı yüzeyde dursun, buluştukları yerde yumuşak temas gölgesi, yalnız o yüzeyin gerçekten üreteceği yansımalar"; `Seamless` → "seamless zeminde temiz bir cutout: altında hiçbir şey yok, kaide/masa yok, temas gölgesi ve çevresel yansıma yok"; `ConceptLed` → "konsept ne gerektiriyorsa: yüzeyde dursun ya da bilinçli olarak asılı kalsın". Eskiden bu tek sabit bir cümleydi + planlayıcının `concept` metnine bakan bir kaçamak — kaçamak fallback yolunda hiç tetiklenmiyordu (§5.1).
- **Açı — "çapa, hapishane değil" (`AngleFreedom`):** planlayıcı **asla** açıya karar vermez; kod-sahipli `AngleFreedom{SourceClose,Subtle}` bütçesi `AngleBudget.For(index)` ile atanır — **çapa-önce katı almaşık** (`SourceClose, Subtle, SourceClose, …`). Yani birincil kare (index 0) ve **her tek-varyasyonlu job** her zaman sadık `SourceClose`'tur; yeniden açılandırma yalnız azınlık bir alternatif slotta belirir. Gerekçe (2026-07-30): ince bir açı değişimi bile edit modelini parçayı yeniden kurgulamaya zorlar, bu da sade/düz parçalarda (düz alyans, ince gravür) sadakati düşürür — desenli/iddialı parçalar taşır. Kısmi-başarı teslimatında zayıf bir alternatif seti batırmaz. `SourceClose` = "kaynak görüş açısını koru, görünmeyen yüzey uydurma"; `Subtle` = "kaynak görüşü çıpa olarak kullan, kompozisyonu iyileştirdiğinde ince/inandırıcı bir yönelim-perspektif ayarı yap, aynı ana görünür yüzeyleri koru, görünmeyen yüzey uydurma". **Büyük açı dönüşümü/arka-yan yüzey üretimi yok** — o, ayrı "Farklı açı" kullanıcı eylemine kalır (tek fotoğraftan büyük açı "under-constrained" — Zero-1-to-3 — görünmeyen geometri uydurma = kimlik bozulması riski taşır; küçük/güvenli perspektif değişimi taşımaz). `AngleFreedom` + `AngleBudget` **Domain**'de (`Domain/AiStudio/Studio/AngleFreedom.cs`) yan yana durur — `AiStudioChannel`/`AiStudioChannels` ikilisiyle aynı desen; enum `AiStudioAsset.Angle` olarak int persist edilir, **sıralaması asla değişmez**.
- **Varyasyon seed'i** `StableSeed($"{jobId}:{i}")` — model-seed'i değil (NB2'de determinizm yok; §7), provenance amaçlı FNV-1a.
- **Reproduce** ("bu tarzda üret"): `CreativeBrief.Reproduce` set ise composer taze plan atamak yerine kaynak `RenderRecipe`'in **yön + `CreativeScenePlan` + `AngleFreedom` + kullanıcı yönünü** yeni ürüne pinler (kullanıcı yeni yön yazdıysa o kazanır) — plan ürün-bağımsız yaratıcı yön olduğundan prompt **yeni ürünün** kimlik kurallarıyla yeniden derlenir; **LLM tekrar çağrılmaz** (maliyet/gecikme yok, determinizm korunur).
- **`ComposeEdit`** (iterate-edit): güçlü fiil + tek talimat + `system_prompt` (`IdentityLock`+`EndGuard`) + "sahne/ışık/kompozisyonu aynen koru"; reçete kaynak asset'ten geçer.

`LlmSceneComposer` fikri artık gereksiz — planlama zaten LLM'in işi (§5.3), composer bilerek deterministik kalır.

**`DirectionBrief`** = { `Key`, `Sentence`, `Avoid`, `Surface` (`SurfaceMode`) } — seçilen yönün render hattının ihtiyaç duyduğu kadarı, **tek parametre** olarak. Hem `CreativeSetRequest` hem `CreativeBrief` bunu alır: üç bitişik `string`'i pozisyonel taşımak kolayca yer değiştirebiliyordu ve yöne eklenen her yeni alan iki record + dört test fabrikasında aynı düzenlemeyi gerektiriyordu. EF aggregate'i (`CreativeDirection`) **geçirilmez** — hattın `Activate`/`SetThumbnail` gibi yaşam-döngüsü metotlarıyla işi yok; `DirectionBrief.From(direction)` runner'da bir kez map'ler.

**`CreativeBrief`** = { **`JobId`** (seed tohumu), **`Direction`** (`DirectionBrief`), `Channel`, `VariationCount`, `JewelryType`, **`MetalColour`**, `UserDirection?`, **`Plans`** (`IReadOnlyList<CreativeScenePlan>` — planlayıcıdan/fallback'ten), `Reproduce?` (`RenderRecipe`) }. `MetalColour` **saklanmaz** — yalnız `Compose`'a akar, transient (§5.2). **`RenderRecipe`** (saklanan "görünüm") = { `DirectionKey`, **`Plan`** (`CreativeScenePlan`), **`Angle`** (`AngleFreedom`), `UserDirection?` } — JSON olarak asset'in `RecipeJson`'ına yazılır; kanal/metal-rengi saklanmaz (reproduce'de yeni job'dan/`Unknown`'dan gelir). **`EditBrief`** = { `JobId`, `JewelryType`, `Instruction`, `RecipeJson`, **`Angle`** } — edit hiç vision çağırmaz, metal rengi her zaman `Unknown` (genel "gerçek metal rengini koru" kilidiyle yetinir). `Angle` çağıranın kaynak asset'in **kendi `Angle` kolonundan** okuyup geçtiği değerdir (upscale hattıyla aynı kaynak) — `ComposeEdit` reçete JSON'unu **yeniden parse etmez**, yoksa aynı gerçeğin iki okuma yolu olurdu.

**`RenderVariation`** = { `Prompt`, `SystemPrompt`, `Seed`, `RecipeJson`, **`Angle`** } — `Angle` persist edilen `AiStudioAsset.Angle` kolonuna akar (provenance/analitik; DTO'ya veya UI'a **hiç** çıkmaz).

### 5.5 `JewelryIdentityRules` — kimlik kuralları ([dosya](../src/backend/Infrastructure/Services/AiStudio/JewelryIdentityRules.cs))

İki sert kuyum kuralı artık **ayrı `system_prompt` kanalını** sarmalar — **kamera/poz dili YOK**, **niyet cümlesi de YOK** (o katman planlayıcıya geçti, §5.3):

- **`IdentityLock(type)`** — `system_prompt`'un ilk cümlesi (Google kanonik "design unchanged" + OpenAI "her turda tekrarla"): **SADECE tasarım/kimlik** — metal rengi / taş sayısı-dizilimi / oran / gravür / doku aynen + **tip-özel kuyruk** (yüzük→prong+band form/kalınlık, kolye→bakla+kapama+pandantif, küpe→çift aynılığı, bilezik→kapama+bakla, set→her parçanın kimliği). **Yansıma, ışık ve temas gölgesi kilide GİRMEZ** (ortamsaldır; yeni sahneye uyarlanmazsa ürün "yapıştırılmış" görünür). **Açı-koruma + sahne-entegrasyonu burada DEĞİL, render yolunda** (`DirectionComposer.BuildPrompt`) — "Farklı açı" edit eylemi paylaşılan kilitle çelişmesin diye.
- **`MetalColourLock(colour)`** (2026-07-25, planlayıcı v2) — `IdentityLock`'un genel "gerçek metal rengini koru" cümlesinin **üstüne**, tespit edilen ton ailesine göre somut ve pozitif bir kilit ekler (örn. sarı altın → "keep the metal a warm yellow-gold hue; do not shift it toward rose, copper, or white/silver"). `Unknown`/`Other` için boş string döner (`IdentityLock`'un genel cümlesi tek başına yeterli kalır). **Kanıt:** canlı bir sarı-altın yüzük bakır çıktı — kök neden planlayıcının metal tonunu **sahne** alanına (`colorRelation`: "rose gold with pastel confetti") yazması ve genel kilidin somut bir sahne metal-adına karşı yeterince güçlü olmamasıydı; çözüm iki parçalı — `colorRelation` artık kuralla metal adı taşıyamaz (§5.3 kural 7) VE bu pozitif kilit ürünün gerçek tonunu isim vererek savunur.
- **`EndGuard(type)`** — `system_prompt`'un kapanışı: yazı/harf/logo/filigran/insan/el yok + prop ikincil (ürünün silüetini asla örtmez/kesmez) + **ürünün geometrisini yeniden çizme yok** (`do not redraw the piece's geometry`). Yöne-özel `avoid` burada DEĞİL — `system_prompt` bilerek yön-agnostik/sette yeniden kullanılabilir kalır; yöne-özel negatifler ana prompt'ta `EndGuardMainPrompt(avoid)` ile taşınır.
- **`StableSeed`** (FNV-1a) + **`NormalizeDirection`** (yalnız whitespace — kelime filtresi yok; savunma `IdentityLock`+`EndGuard`+`safety_tolerance`). Kod artık yalnız kimlik kilidini + kapanış guard'ını tutar — yaratıcı cümle (eski `IntentClause`) tamamen planlayıcıya geçti.

### 5.6 Yön kataloğu — 10 somut sunum + gizli auto (`CreativeDirectionSeeder`, idempotent)

**Yeniden tasarım (2026-07-26, spec `docs/superpowers/specs/2026-07-26-ai-studio-direction-catalog-rework-design.md`).** İlk Motor v2 kataloğu 8 yönün yarısında iki farklı dili karıştırıyordu: **somut sunum** (Temiz Stüdyo, Doğal & Organik — ürünün üstünde/içinde durduğu gerçek bir yüzey/kurulum adlandırır) ve **belirsiz ruh hali** (Yumuşak & Romantik, Hediye & Kutlama — yüzey/kurulum adlandırmaz, yalnız bir his). Sonuç: yüksek-değerli somut bir bakış (hediye kutusunda kuyum) "kutlama" ruh halinin içine gömülüydü — doğrudan seçilemiyordu; iki yön örtüşüyordu; ne saf beyaz packshot ne mermer vardı (ikisi de pazaryeri/2026-trend standardı). **Karar:** her yön artık **somut bir sunumdur** — gerçek bir yüzey/kurulum adlandırır; ruh hali yönün doğal sıcaklığından + açıklamasından + serbest metinden gelir, ayrı bir "romantik/festif" karo olarak değil. **Mekanizma değişmedi** — yön yine gevşek bir dünya cümlesi + `Avoid`; `ICreativeSetPlanner` yine somut sahneyi içeride icat eder. Bu **yalnızca katalog içeriği** değişikliği, düz grid (`SortOrder` tek sıralama, grup yok). `SyncExistingContent=true` iken mevcut satırlar koddan içerik-senkronlanır; v1 yayınında `false`'a çekilir (insert-only'ye döner, SuperAdmin düzenlemeleri ezilmez). Sezonluk/makro/kategori-rafı **yoktur** — bunlar donmuş sahnenin dünyasıydı; yön modeli gevşek.

| Anahtar | Ad | SortOrder | Aktif |
| --- | --- | --- | --- |
| `auto` | (gizli otomatik yön) | 0 | pasif — yalnız provenance |
| `white-packshot` 🆕 | Beyaz Packshot | 10 | aktif |
| `soft-studio` 🆕 | Yumuşak Stüdyo | 20 | aktif |
| `marble-stone` 🆕 | Mermer & Taş | 30 | aktif |
| `fabric-silk` 🆕 | Kadife & Kumaş | 40 | aktif |
| `gift-box` 🆕 | Hediye Kutusu | 50 | aktif |
| `dark-luxury` ♻️ | Karanlık & Dramatik | 60 | aktif |
| `bold-color` | Cesur Renk | 70 | aktif |
| `natural-organic` ♻️ | Doğal & Botanik | 80 | aktif |
| `editorial` | Editoryal | 90 | aktif |
| `surprise-me` | Beni Şaşırt | 100 | aktif |

Legend: 🆕 yeni anahtar · ♻️ mevcut anahtar, içerik + `DisplayName` tazelendi. Eski 3 belirsiz-ruh-hali yönü (`clean-studio`, `soft-romantic`, `gift-celebration`) katalogdan **tamamen kaldırıldı** — seeder onları `RemovedKeys` listesiyle açılışta hard-delete eder (yayın-öncesi karar: korunacak prod reproduce provenance'ı yok). Yayın sonrası bir yön çıkarılırsa `IsActive=false` ile pasifleştirme tercih edilmeli (hard-delete o yönle üretilmiş asset'lerin reproduce'unu kırar — string anahtar/FK-siz tasarım job **görüntülemeyi** kırmaz, ama reproduce yön satırını yüklemeye çalışır).

Her yön: `DisplayName` + `Description` + gevşek `DirectionSentence` + `Avoid`. "10" masa-başı kesin sayı **değil** — ilham seti, gerçek kullanımdan rafine olur; eski 26 sahnenin bazı fikirleri (sezonluk günler, gradyan sweep, su) artık yalnız yön-içi `CreativeScenePlan` detayı olarak yaşayabilir, ayrı bir yön değil. Adlar/açıklamalar `AiStudio.Direction.{key}.DisplayName|Description` anahtarlarıyla 3 backend dilinde lokalize (DB değeri İngilizce fallback); kapak görselleri (`ThumbnailKey`) admin-yüklemeli bir takip işi — bu değişikliğin kapsamı dışında.

### 5.7 Endpoint'ler — `/api/ai-studio/directions` ([AiStudioDirections.cs](../src/backend/Api/Endpoints/AiStudioDirections.cs))

GET `?activeOnly=` (authenticated — picker grid'i) · POST / PUT `{key}` / POST `{key}/set-active` (JSON `{ isActive }`) / POST `{key}/thumbnail` (multipart, `.DisableAntiforgery()`) / DELETE `{key}/thumbnail` (SuperAdmin). **Yön anahtar bazlı** yönetilir (id değil). `DirectionDto` yalnız açıklayıcı metadata projeksiyon eder (`Key`/`DisplayName`/`Description`/`SortOrder`/`IsActive`/`ThumbnailUrl`) — **`DirectionSentence`/`Avoid` istemciye HİÇ sızmaz** (composer'ın prompt'a kattığı gerçek içerik iç kalır). Kanal kataloğu ayrı: `GET /api/ai-studio/channels` (§5.2 → `AiStudioChannelDto`, read-only, tüm roller).

**Kapak (thumbnail) sahipliği** — kapak **yalnızca** upload/remove endpoint'lerinin malı (versiyonlu S3 anahtarı → CDN asla bayat kapak gösteremez); `CreativeDirection.SetThumbnail` pointer'ı değiştirir, eski obje best-effort silinir. Create/Update `ThumbnailKey` taşımaz — istemci ham S3 anahtarı görmez. Cache invalidation: tüm yön komutları `CacheTags.AiStudioDirections` düşürür.

**SuperAdmin ekranı** ([platform/ai-studio-directions](../src/angular/src/app/features/platform/ai-studio-directions/ai-studio-directions.ts), `/platform/ai-studio-directions`): yön grid'i (kapak önizleme + key + sıra), kapak yükle/değiştir/kaldır, aktif/pasif toggle. `DirectionSentence`/`Avoid` içeriği **bilerek düzenlenemez** — seeder + AppTranslations'ta yazarlanır; UI düzenlemesi yalnız DB fallback'ini değiştirip çevirilerden sessizce koparırdı.

### 5.8 Öncesi/Sonrası Vitrini — statik public bucket (no entity, no admin ekranı)

Ürünün etkileyiciliğini göstermek için AI Studio create sayfasında gösterilen tek bir gerçek/AI-üretilmiş görsel çifti. İlk tasarımda scene-catalog deseniyle birebir aynı (entity + migration + CQRS + SuperAdmin ekranı) kurulmuştu, ama bu görseller **yılda en fazla bir kez** değişiyor — o kadar düşük cadence için tam bir DB-backed katalog + admin ekranı YAGNI'ye aykırıydı (karar: 2026-07-08). Yerine:

- **Depolama** — ayrı, dedike bir public bucket: `kuyumsmart-public` (eu-north-1, `kuyumsmart` prod bucket'ından ayrı). Bucket-level Block Public Access sadece bu bucket için gevşetildi (`BlockPublicAcls=true` kalır — kazara public ACL'e karşı; `BlockPublicPolicy=false`/`RestrictPublicBuckets=false` — bilinçli bucket policy'yi geçirir), bucket policy yalnızca `s3:GetObject`'e izin verir (ListBucket yok — dizin numaralandırma yok). Bu, uygulamanın geri kalanındaki CloudFront-imzalı-URL modelinden **bilinçli bir sapma**: içerik gerçekten hassas değil (her kullanıcıya gösterilen pazarlama görseli), imzalı URL'nin verdiği hiçbir korumaya ihtiyacı yok.
- **Sabit anahtarlar** — `showcase/before.webp`, `showcase/after.webp`. Değişiklik = aynı anahtarlara `aws s3 cp` ile üstüne yazma (örn. `aws s3 cp before.webp s3://kuyumsmart-public/showcase/before.webp --cache-control "public, max-age=3600" --content-type image/webp`), kod/deploy gerekmez. `Cache-Control: public, max-age=3600` (1 saat) — yıllık bir değişiklik bu pencerede yayılır, ekstra CDN invalidation'a gerek yok.
- **Frontend entegrasyonu** ([ai-studio.ts](../src/angular/src/app/features/ai-studio/ai-studio.ts)): `showcaseSample` artık bir API çağrısı değil, iki sabit public URL taşıyan bir `signal` sabiti. PrimeNG `p-compare` (`CompareModule`) içinde, paylaşılan [`<app-dialog>`](../src/angular/src/app/shared/ui/dialog/dialog.ts) ile gösterilir. Öğe sırası ters çevrilmez: `position="before"` **solda**, `position="after"` **sağda** render edilir (`CompareItem.getItemStyle`'ın `inset()` kırpması), yani kaynak fotoğraf `before`'a, biten görsel `after`'a girer. Otomatik açılma **yalnızca kullanıcı "bir daha gösterme"yi işaretlemediyse** olur — `ShowcaseDismissedFlag` ([showcase-dismissed-flag.ts](../src/angular/src/app/features/ai-studio/showcase-dismissed-flag.ts)) paylaşılan `injectLocalStorage()` yardımcısını kullanır; modalı yalnızca görmüş olmak bayrağa dokunmaz. Header'daki kalıcı bir buton her zaman yeniden açabilir.
- **Kapsam dışı bırakılanlar** — çoklu çift/karusel, SuperAdmin yönetim ekranı, yarım-çift validasyonu (görselleri kim yüklüyorsa ikisini de yükleme sorumluluğu onda). İleride ihtiyaç doğarsa (sık değişen/çok çiftli bir vitrin) §5.6/§5.7'deki scene-catalog deseni yeniden kullanılabilir — bu bilinçli bir "şimdilik basit" kararı, mimari bir sınırlama değil.

---

## 6. Kütüphane, Export, Favori & Ürüne Bağlama

Endpoint'ler `/api/ai-studio` altında ([AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs)), grup `SecurityExtensions.CanManageStorePolicy` (TenantAdmin **+** StockOfficer; StockOfficer yalnızca `link`'te kendi mağazasına kısıtlı):

| Method | Route                              | İş                                                                                                       |
| ------ | ----------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| POST   | `jobs`                              | Render işi kuyruğa al (multipart `file` + query skalerleri; §4) — `[FromForm]` → `.DisableAntiforgery()` |
| POST   | `jobs/from-product`                 | Ürün yolundan render kuyruğa al (JSON `CreateAiStudioJobFromProductRequest`): kaynak = `ProductImage`'ın `_source.webp` varyantı, sunucu tarafında kopyalanır (yeniden yükleme yok); tip her zaman kategoriden `JewelryTypeResolver` ile otomatik (request'te `JewelryType` alanı yok, §4); StockOfficer kendi mağazasına kısıtlı |
| POST   | `jobs/edit`                         | **Iterate-edit ("Düzenle")** kuyruğa al (JSON `CreateAiStudioEditJobCommand { sourceAssetId, instruction }`): bitmiş bir kütüphane görseline TEK talimat uygulanır → tek varyasyon. Kanal/tür/sahne kaynak asset'ten **miras** (oran değişemez); ücret = o kanalın 1 varyasyonu (Social 1 / Premium 2). Kaynak S3'te kopyalanmaz — job'un `SourceImageKey`'i doğrudan asset'in anahtarını gösterir |
| POST   | `jobs/upscale`                      | **Print/4K ("4K Baskı")** kuyruğa al (JSON `CreateAiStudioUpscaleJobCommand { sourceAssetId }`): bitmiş bir kütüphane görseli AYNEN piksel büyütülür — asla yeniden üretim. Sabit **1 kredi** (`AiStudioChannels.UpscaleCreditCost`); upscale'in upscale'i 409 `AlreadyUpscaled`; kaynak S3'te kopyalanmaz |
| GET    | `channels`                          | Yayın kanalı kataloğu (oran/tier/kredi) — `AiStudioChannelDto`                                           |
| GET    | `assets/{id}`                       | Tek asset özeti (`AiStudioAssetDto`: imzalı URL + `Channel`) — edit sayfa modunun yenilemede kendini yeniden kurması için (`?editFrom=` yalnız id taşır)  |
| GET    | `jobs/{id}`                         | İş durumu + varyasyon URL'leri (`AiStudioJobDto`; asset'ler `Id` de taşır → tek-tık bağla; `VariationCount` da döner — FE `assets.length < variationCount` ile kısmi başarıyı gösterir) |
| GET    | `jobs/active`                       | **Çağıranın devam eden işi** (`AiStudioJobDto`) — yoksa **204**. Sayfa yenilenince/uygulama restart edilince kaybolan job id'yi geri bulmanın tek yolu (§4 "Devam eden işin kurtarılması"). Tenant değil **kullanıcı** kapsamlı (`CreatedBy`); terminal ve `AwaitingSource` işler ile bütçesini aşmış işler (`AiStudioJob.WithinBudget`) dönmez |
| GET    | `library` (paged)                   | Tenant'ın varyasyon kütüphanesi (`AiStudioLibraryItemDto`; `favoritesOnly` filtresi)                     |
| GET    | `assets/{id}/download?format=`      | Varyasyonu (opsiyonel resize) indir — **0 kredi**                                                        |
| DELETE | `assets/{id}`                       | Kütüphaneden sil                                                                                          |
| PUT    | `assets/{id}/favorite?isFavorite=`  | Favori işaretle/kaldır (idempotent; no-op guard) — `SetAiStudioAssetFavoriteCommand`                     |
| POST   | `assets/{id}/product-changed`       | **"Ürün bozuk çıktı"** — yalnız analitik sinyal (`ProductChanged`, §5.5/§12); bedava re-render YOK, asset değişmez — `RecordAiStudioAssetProductChangedCommand` |
| POST   | `assets/{id}/link?productId=&replaceProductImageId=` | Varyasyonu ürünün galerisine kopyala — **0 kredi**. Varsayılan ekleme (galeri doluysa 409); opsiyonel `replaceProductImageId` = **"değiştir" akışı**: yeni görsel seçilen galeri görselinin slotunu (aynı `DisplayOrder`) devralır, eski satır aynı SaveChanges'te silinir, eski S3 objeleri commit SONRASI best-effort temizlenir (pointer-swap-before-delete). Sistem asla kendiliğinden silmez — hangi fotoğrafın yerini vereceğini her zaman kullanıcı seçer |

**Export formatları** — `AiStudioExportFormat`: `Original`, `Web2048`, `Web1024`, `Social1080`, `Preview512`, `Thumbnail256` (6 boyut, resize 0 kredi).

**Favori** — `AiStudioAsset.IsFavorite` + `PUT favorite` (hedef-durum, toggle değil → retry/sıra-bağımsız güvenli) + `GetAiStudioLibraryQuery.FavoritesOnly` (`.WhereIf`). Kütüphane cache'lenmediği için invalidation yok.

**Recipe-reuse ("bu tarzda üret")** — kütüphanedeki bir görselin tarzını yeni ürüne uygulama. Kullanıcı tetikler: library item → `recipeFrom` query + thumb state ile create sayfasına gider; create `SourceRecipeAssetId` geçer; backend sahneyi kaynaktan türetir, composer görünümü sabitler (§4, §5.5). Ekstra endpoint yok — mevcut `jobs` create akışını kullanır.

**Ürün yolu ("üründen üret", Faz 4 ②)** — ürün detayındaki ✨ butonu create sayfasını `?productId=` ile açar (query param → yenilemede hayatta kalır). Ürün modunda: dropzone yerine ürünün galeri fotoğraflarından **kaynak seçici** (arka uç `_source.webp`'yi kopyalar — istemci hiçbir bayt yüklemez); tür ipucu boş bırakılırsa kategoriden otomatik (`JewelryTypeResolver`); biten her varyasyon kartında **"Ürüne ekle"** (tek tık, hedef belli — 0 kredi). Galeri doluysa (5/5) **"değiştir" seçici** açılır: kullanıcı 5 fotoğraftan birini seçer (kapak rozeti görünür), onaylar → yeni görsel o slotu devralır. FE sayacı eskimişse arka ucun 409'u yakalanıp aynı seçiciye düşülür. Komut düzeyinde tek kaynak: `CreateAiStudioJobCommand` iki kaynak modunu taşır (`Source` stream **veya** `SourceProductImageId`), gate/kredi/persist akışı birebir aynıdır.

**Iterate-edit ("Düzenle", Faz 4 ③)** — bitmiş bir görsele **tek küçük değişiklik** ("çiçeği kaldır"), 1 varyasyon ücretine. Giriş iki yerden: kütüphane kartındaki kalem butonu ve create sayfasındaki sonuç kartlarının aksiyon şeridi (fare varsa hover'da belirir, dokunmatikte hep görünür — `@media (hover: none)` ile) — ikisi de create sayfasını `?editFrom={assetId}` ile açar (yenilemede `GET assets/{id}` ile kendini yeniden kurar; `?productId=` ile **birleşir**, düzenlenen sonuç "Ürüne ekle"sini korur). Edit modunda sol panel TEK talimat kutusuna iner: kanal/oran/tür/ücret kaynak görselden miras, yön/varyasyon seçicileri görünmez. Arka uçta ayrı tablo yok — `AiStudioJob.Kind=Edit` + `SourceAssetId` + `EditInstruction` (migration `AiStudioIterateEdit`); runner edit dalında **arka plan kaldırma atlanır** (girdi zaten bitmiş bir render — sahneyi korumak işin kendisi), prompt `ISceneComposer.ComposeEdit` ile kurulur (güçlü fiil + "tek değişiklik" kapsam kilidi + kimlik kilidi + kısa kapanış), kaynak asset'in `RecipeJson`/`CreativeDirectionKey`'i düzenlenmiş varyasyona aynen geçer → "bu tarzda üret" düzenlenmiş görselden de çalışır. **Temiz-baştan deseni UX'e gömülü** (Google'ın drift çaresi): her düzenleme = somut bir görsel + TEK talimat; zincirleme değişiklik yeni sonucun üzerinden yeni bir edit job'dur, talimatlar asla birikmez.

**Print/4K ("4K Baskı", Faz 5 ②)** — beğenilen bir görselin **piksel piksel** baskı kalitesine büyütülmesi (katalog/afiş/vitrin); kural: **asla 4K'da yeniden üretme** — generative re-render onaylı görseli değiştirebilir, piksel upscale birebir korur (playbook §6). Giriş iki yerden: kütüphane kartındaki `pi-expand` butonu (kart üstünde spinner, iş bitince galeri yenilenir + toast; 4K master kartlarda buton gizli, yerine **"4K" rozeti**) ve create sayfasındaki sonuç kartlarının aksiyon şeridindeki "4K" butonu (şerit fare varsa hover'da belirir, dokunmatikte hep görünür; tuval tek iskeletle yeniden başlar, sonuç normal kart gibi gelir — ürün modundaysa "Ürüne ekle" korunur). Tek tık 1 kredi çektiğinden ikisi de `ConfirmDialogHelper.confirmAction` onayından geçer. Arka uçta ayrı tablo yok — `AiStudioJob.Kind=Upscale` + `SourceAssetId` (edit'in kolonları paylaşılır, **migration gerekmedi**); model `AiStudio:FalAi:UpscaleModelId` (default `fal-ai/seedvr/upscale/image`, ≈$0.001/MP → 4K ≈ 1-2¢), hedef `UpscaleTargetLongEdge` (default 4096 px ≈ 300 DPI'da ~34 cm). Kütüphane DTO'su `IsUpscale` bayrağı taşır (rozet + buton gizleme).

**Create sayfası — galeri-öncelikli düzen** ([ai-studio.ts](../src/angular/src/app/features/ai-studio/ai-studio.ts)): rakip-standart desen (Pebblely/CreatorKit: yön galerisi ekranın kalbi). Kabaca üç bölge: **üst şerit** (kaynak fotoğraf · format/kanal · adet 1-4, `VARIATION_OPTIONS` — **ürün tipi seçici artık YOK**, tip her zaman kategoriden ya da planlayıcının tespitinden gelir, §4/§5.2), **merkez galeri** (büyük kapaklı **yaratıcı yön** galerisi — [direction-picker](../src/angular/src/app/features/ai-studio/direction-picker/direction-picker.ts), `GET /api/ai-studio/directions`; seçili yönün adı + açıklaması) ve **yapışkan alt eylem çubuğu** (her zaman görünür serbest metin + maliyet + Üret). İş yaşarken merkez galeri sonuçlara döner: kanal-oranlı iskelet kartlar → sonuç kartları. **Rol/ışık/mod/kategori seçicileri tamamen kalktı** — çeşitliliği `ICreativeSetPlanner` job-başına plan ederek üretir (§5.3); kullanıcı yalnız yön + serbest metin verir. **Sonuç kartı eylemleri (Motor v2):** her bitmiş kartta **"Yeniden üret" menüsü** (`variationMenu`/`variationMenuItems`) — dört tek-tık preset (`VARIATION_PRESETS`: **Benzerini üret / Daha cesur / Daha sade / Farklı açı**), her biri kimlik-kilitli, mevcut **edit pipeline'ından** (`jobs/edit`) geçen **ücretli** bir re-render (İngilizce canned talimat, ≤500 char, i18n'de değil) + ayrı **"Ürün bozuk çıktı"** (`reportProductChanged` → `product-changed`) yalnız analitik sinyal, **bedava re-render YOK**. Başlıktaki **"?" butonu** rehber drawer'ını açar ([ai-studio-guide](../src/angular/src/app/features/ai-studio/ai-studio-guide/ai-studio-guide.ts)): nasıl çalışır · **iyi kaynak fotoğraf** (A/B-1 dersi — kaliteyi en çok girdi belirler) · yaratıcı yönler · krediler. Edit modu ortalanmış tek talimat kartına iner; reproduce modunda galeri gizlenir (tarz sabit).

**Frontend** ([library/ai-studio-library.ts](../src/angular/src/app/features/ai-studio/library/ai-studio-library.ts)): paged galeri, per-item indirme menüsü (6 boyut), sil (`ConfirmDialogHelper`), ürüne bağla (autocomplete dialog), favori yıldız overlay'i (optimistic — TableState'in per-item patch'i olmadığı için `favoriteOverrides` Map signal'i) + "favoriler" filtre butonu, "bu tarzda üret" + "Düzenle" + "4K" butonları (ilk ikisi router.navigate → create; 4K yerinde kuyruklar ve `getJob` polling'iyle izler — store'la aynı kadans/retry sözleşmesi). İndirme `HttpClient` blob ile yapılır (auth cookie taşınsın diye; üretilen istemci binary yanıtı metin olarak tipliyor — bkz. [API-CLIENT.md](API-CLIENT.md)), sonra tarayıcıda kaydet.

**İndirme menüsü — paylaşılan bileşen** ([features/ai-studio/download-menu](../src/angular/src/app/features/ai-studio/download-menu/download-menu.ts)): format menüsü (`p-menu`) hem kütüphanede hem create sayfasının sonuç kartlarında aynı bileşenden gelir — sayfa başına **tek örnek**, satır/kart tetikleyicisi `downloadMenu().open(event, assetId, filenameStem?)` çağırır (galeri sonsuz kaydırmalı olduğundan kart başına ayrı popup örneği DOM'u şişirmesin diye; opsiyonel `filenameStem` kütüphanenin `jobId`/`variationNumber` çiftini dosya adında koruyor). `AiStudioClient`'a doğrudan bağımlı olduğu için (genel/istemci-bağımsız değil) `shared/ui/` yerine `features/ai-studio/` altında yaşıyor — bu klasördeki `job-polling.ts`/`product-label.ts` ile aynı "özelliğe özel ama paylaşılan" konvansiyonu. Create sayfası eskiden ham `<a href>` ile CDN URL'sini yeni sekmede açıyordu (format seçimi yok) — artık kütüphaneyle birebir aynı deneyim.

---

## 7. Görsel Sağlayıcı — Stub · fal.ai · kie.ai

**İki gerçek sağlayıcı, tek hat.** fal.ai ve kie.ai aynı `IAiImageProvider` seam'inin arkasında durur ve `AiStudio:Provider` değeriyle **restart'sız** değiştirilir — fiyat, kota ve en önemlisi **çıktı kalitesi** karşılaştırılabilsin diye. Eskiden bu mümkün değildi: DI kaydının kendisi config değerine göre dallanıyordu (`if (providerKind == FalAi)`), yani kayıt grafiği açılışta sabitleniyordu. Artık her şey koşulsuz kayıtlı; yalnız `AddScoped<IAiImageProvider>` factory'si `Provider`'ı okur. **Scoped** olması kritik: Hangfire her render işi için ayrı DI scope açtığından sağlayıcı iş boyunca sabitlenir — ortada yapılan bir config değişikliği tek bir işi iki satıcıya bölemez, birinin model id'sini diğerinin çıktısına damgalayamaz.

### Seam

`IAiImageProvider` ([dosya](../src/backend/Application/Common/Interfaces/AiStudio/IAiImageProvider.cs)):

| Üye | Ne yapar |
| --- | --- |
| `EditModelFor(tier)` · `UpscaleModelId` | Aktif sağlayıcının kullanacağı model id'si. Runner artık bunu **sağlayıcıya sorar**, bir satıcının options bölümüne uzanmaz — damgalanan model ile gerçekten çalışan model asla ayrışamaz. |
| `PrepareSourceAsync(imageUrl)` | Kaynağın **hangi biçimde seyahat edeceğine sağlayıcı karar verir**: varsayılan direct-edit yolunda presigned URL aynen geçer (tek bayt sunucudan geçmez), cutout açıksa bellekteki PNG. Dönen `ProviderImageInput` `IAsyncDisposable`'dır. |
| `GenerateVariationsAsync(inputs, specs)` | Spec başına bir çıktı, **spec sırasında**; kısmi başarı çağıranın (kazananlar teslim, kaybedenler iade). |
| `UpscaleAsync(imageUrl)` | Print/4K piksel büyütme — içerik birebir korunur. |

> **`RemoveBackgroundAsync` → `PrepareSourceAsync` (2026-08-15).** Eski sözleşme her render'da bir `Stream` döndürüyordu; `SkipBackgroundRemoval=true` (varsayılan) iken bile kaynağı indirip PNG'ye yeniden kodluyor, çağıran da onu base64 data URI'ye şişiriyordu. Bu iş hiçbir şey satın almıyordu — ve kie data URI'yi tümden reddettiği için (aşağı) o yolu imkânsız kılıyordu. Artık varsayılan yol **sıfır bayt** taşıyor.

### Üç implementasyon

| Impl | Ne zaman | Davranış |
| --- | --- | --- |
| `StubAiImageProvider` | **Default** (`Provider=Stub`) | Deterministik placeholder; spec başına hue/brightness kayması + kanal oranına crop. Model id'si dürüstçe `stub/edit/{tier}` damgalanır (eskiden hiç çalışmamış fal model id'si yazılıyordu). |
| `QueuedImageProvider` + `FalAiDialect` | `Provider=FalAi` + key | fal.ai queue API. |
| `QueuedImageProvider` + `KieAiDialect` | `Provider=KieAi` + key | kie.ai jobs API. |

**Tek orkestratör, iki lehçe.** `QueuedImageProvider` ([dosya](../src/backend/Infrastructure/Services/AiStudio/Providers/QueuedImageProvider.cs)) submit→poll→indir hattının **tamamını** tek nüsha tutar: eşzamanlı fan-out ve throw'da kardeş stream'lerin dispose'u, çift faturalama koruması, `TimeProvider` deadline'ı, `ResultBoundary` catch disiplini, stream sahipliği, indirme + WebP/PNG yeniden kodlama, data URI, ranged header probe. Satıcıya özel olan **yalnız** `IAiImageDialect` ([dosya](../src/backend/Infrastructure/Services/AiStudio/Providers/IAiImageDialect.cs)): model id'leri, üç operasyonun gövdeleri, submit ve poll. İkinci satıcı bu yüzden birkaç yüz satır lehçe oldu, hattın ikinci kopyası değil. (`FalAiImageProvider.cs` — 553 satır — silindi.)

### İki protokolün farkı

| | fal.ai | kie.ai |
| --- | --- | --- |
| Auth | `Authorization: Key <k>` | `Authorization: Bearer <k>` |
| Submit | `POST {BaseUrl}/{modelId}` — model **URL yolunda** | `POST /api/v1/jobs/createTask`, gövde `{model, input}` — model **body'de** |
| Handle | `{status_url, response_url}` | `{data:{taskId}}` |
| Poll | `GET status_url` → `COMPLETED` → **ikinci hop** `GET response_url` | `GET /api/v1/jobs/recordInfo?taskId=` — tek okuma |
| Durumlar | `IN_QUEUE`/`IN_PROGRESS`/`COMPLETED` | `waiting`/`queuing`/`generating`/`success`/**`fail`** |
| Sonuç | `{images:[{url}]}` veya `{image:{url}}` | `resultJson` — **çift kodlanmış JSON string** |
| Hata sinyali | HTTP status | **HTTP hep 200**; gerçek durum gövdedeki `code` |

> **kie'nin üç tuzağı** — üçü de 2026-08-15'te canlı API'ye karşı doğrulandı, üçü de yanlış ele alınırsa render'ı sessizce bozar: **(1)** hatalar HTTP 200 ile gelir (geçersiz key `200` + `{"code":401}`), yani `IsSuccessStatusCode` anlamsızdır — her yanıt parse edilmek zorunda. **(2)** `resultJson` JSON içinde JSON **string**'idir, ikinci kez parse edilir. **(3)** `failCode`/`failMsg` başarıda `null`'dır, dokümandaki boş string değil. Üçü de `KieAiDialectTests` ile sabitlendi.

**Terminal hata (yeni).** kie'nin gerçek `fail` state'i sayesinde bir moderasyon reddi ~2 saniyede döner. Aynı sınıflandırma fal'da **mevcut bir hatayı da düzeltti**: status okumasındaki non-2xx yanıtın `else`'i yoktu, sessizce yutulup 180 sn timeout'a kadar poll ediliyordu — yani bir 422 üç dakika sonra "timeout" olarak raporlanıyor ve tenant'ın kredisi o süre boyunca tutuluyordu. Artık kesin statüler (400/401/402/403/404/422) anında `Failed`, geçici olanlar (429/5xx) `Pending`.

### Model-başına istek profilleri

`IImageModelProfile` ([dosya](../src/backend/Infrastructure/Services/AiStudio/Providers/IImageModelProfile.cs)) — `ImageModelCatalog` **(vendor, modelId)** çiftine göre çözer:

**Nano Banana 2 her iki satıcıda da tek edit modelidir ve iki tier'i de karşılar** — ayrım kendi `resolution` kovasında (2K/1K), iki farklı modelde değil. Bu yüzden DI'a satıcı başına **tek** profil kayıtlı:

| Profil | DI | Girdi anahtarı | Oran | Boyut | Ekstra |
| --- | --- | --- | --- | --- | --- |
| `FalNanoBananaEditProfile` (`nano-banana*`) | **kayıtlı** | `image_urls` | `aspect_ratio` | `resolution` 2K/1K | `seed`, `safety_tolerance`, ayrı `system_prompt` |
| `KieNanoBanana2Profile` (`nano-banana-2`) | **kayıtlı** | **`image_input`** | `aspect_ratio` | `resolution` 2K/1K | prompt ≤20000 |
| `FalMaiImageEditProfile` (`mai-image*`) | rafta | `image_urls` | `aspect_ratio` (4:5 yok → 3:4) | model seçer | — |
| `KieNanoBananaEditProfile` (`google/nano-banana-edit`) | rafta | `image_urls` | `aspect_ratio` | **yok** | prompt ≤5000 |

> **"Rafta" ne demek:** sınıf ağaçta duruyor ve testleri koşuyor ama `AiStudioServiceExtensions`'ta **kayıtlı değil**. Şeması tahmin değil, canlı API'ye karşı doğrulanmış — geri dönmek tek satır kayıt + config değişikliği demek, yeniden deneme-yanılma turu değil. Kayıtlı olmadığı için `ImageModelCatalog.Resolve` o id'de `null` döner ve sağlayıcı yanlış gövde kurmak yerine **temiz hata** verir. `google/nano-banana-edit` 2026-08-15'e kadar Social tier'ın modeliydi; Nano Banana 2 image-to-image'de onun yerini aldı ve ondan farklı olarak bir `resolution` kovası taşıdığı için tier ayrımı da onda yaşayabiliyor.

> **Çakışma tuzağı.** İki satıcının da id'si "nano-banana" içerir. Yalnız aileye bakan bir eşleşme, kie'nin modeline **fal şeklinde gövde** kurardı — yanlış alanı adlandıran bir hata. Bu yüzden profiller `Vendor` etiketi taşır; çözülen profil her zaman istek atacak satıcıya aittir (`ImageModelProfileTests` bunu sabitler).

> **kie'de `system_prompt` kanalı yok.** Kimlik kilidi (`JewelryIdentityRules`) fal'da ayrı kanalda gider; kie'de tek `prompt`'a katlanır. **Önce kimlik, sonra sahne** — karakter sınırı aşılırsa kırpılan taraf yaratıcı yarıdır. Bir yüzüğün başka bir yüzük olarak dönmesini engelleyen kısım asla sondan düşmemeli.

### Konfig

| Bölüm | İçerik |
| --- | --- |
| `AiStudio:Provider` | `Stub` / `FalAi` / `KieAi` — **hot-reload**, sonraki işte geçerli |
| `AiStudio:Queue` | `PollIntervalSeconds`, `PollTimeoutSeconds`, `UpscaleTargetLongEdge`, `SkipBackgroundRemoval` |
| `AiStudio:FalAi` | `BaseUrl`, `ApiKey`, `SocialModelId`, `PremiumModelId`, `BackgroundRemovalModelId`, `UpscaleModelId`, `SafetyTolerance` |
| `AiStudio:KieAi` | `BaseUrl`, `ApiKey`, `SocialModelId`, `PremiumModelId`, `BackgroundRemovalModelId`, `UpscaleModelId` |

`Queue` bölümü **satıcı-nötrdür ve bilinçli olarak paylaşılır**: bunlar bizim hattımızı tarif eder (ne kadar bekleriz, baskı master'ı ne kadar büyük olmalı), bir satıcının wire protokolünü değil. Her satıcıya kopyalansaydı `Provider`'ı çevirmek özenle ayarlanmış bir timeout'u sessizce değiştirebilirdi.

**API anahtarları client-default header DEĞİLDİR:** her lehçe kendi anahtarını istek-başına ekler (anahtar options'tan sıcak okunur, default header ise client kurulurken sabitlenir). İndirme/probe ise **ayrı, kimliksiz** bir `aistudio-io` client'ı kullanır — presigned S3 URL'leri fazladan `Authorization` başlığı taşıyan isteği reddeder, ve ayırma bunu "unutulmaması gereken kural" olmaktan çıkarıp yapısal garanti hâline getirir. **`ApiKey` secret'tir** — `src/backend/Api/.env` içinde `AiStudio__FalAi__ApiKey` / `AiStudio__KieAi__ApiKey` (git-ignored; prod'da gerçek env değişkeni override eder). Asla appsettings'e yazılmaz, asla commit edilmez.

### kie'de bilinen sınırlar

- **Base64 data URI reddedilir** (`{"code":500,"msg":"image_urls file type not supported"}`). Varsayılan direct-edit yolu zaten URL geçtiği için etkilenmez; ama `SkipBackgroundRemoval=false` iken cutout yalnız bellekte doğduğundan kie'ye ulaştırılamaz — profil `AcceptsInlineImageData=false` der ve hat **temiz bir hatayla** düşer, uzak 500 beklemez. `KieAi:BackgroundRemovalModelId` bu yüzden boş.
- **Upscale faktörü ayrık.** `topaz/image-upscale` yalnız `"1"`/`"2"`/`"4"` kabul eder (string), dolayısıyla `UpscaleTargetLongEdge` kie'de tam değil **en yakın** karşılanır. `recraft/crisp-upscale` bilinçli olarak seçilmedi — hiç faktör parametresi yok.
- **Hesap limiti:** 10 saniyede 20 yeni task. 4'lü render tek başına sorun değil; eşzamanlı tenant'larda 429 mümkün ve `Retryable` olarak işaretlenir (tek yeniden submit). kie `code:500`'ü payload doğrulama için de kullandığından 500 **retry edilmez** — aynı hatayı ikinci kez satın almanın anlamı yok.

## 8. Görsel Depolama & CDN

`IAiStudioAssetService` → `AiStudioAssetService` ([dosya](../src/backend/Infrastructure/Services/AiStudio/AiStudioAssetService.cs)). S3-backed.

- **Key şeması:** `{prefix}/{tenantId}/{jobId}/source.webp` ve `.../{index}.webp`. Prefix: `aws.S3.AiStudioKeyPrefix` (default `ai-studio`).
- `UploadSourceAsync` — paylaşılan `ImageDecoder` ile validate + normalize (EXIF-strip), `WebpEncoding.EncodeResizedAsync` ile Q90 + 2048px cap (`WebpEncoding.SourceMaxDimension`; product source ile birebir aynı standart). `UploadVariationAsync`, `DownloadResizedAsync` (`WebpEncoding.EncodeResizedAsync`, Q85), `PutAsync`. `DownloadAsync` **private** — sadece `DownloadResizedAsync` tarafından kullanılır.
- **Paylaşılan görsel çekirdeği:** decode/validate/encode mantığı `Infrastructure/Services/Images/` altında (`ImageDecoder`, `WebpEncoding`) — `ProductImageService` ile bire bir aynı kod yolu, tekrar yok.
- **Hata teşhisi:** `PutAsync` hataları `AiStudioErrors.StorageFailed(operation, exception)` döner → S3 nedeni (`AccessDenied` vs `NoSuchKey` vs `ArgumentException`) job'un `FailureReason` alanına ve `LogJobFailed`'in mesajına yazılır. **Bu metin artık API cevabında yer almaz** (2026-08-16): kuyumcuya `FailureCode`'dan çevrilmiş cümle gider, S3 operasyon adı yalnız logda kalır.
- **URL'ler:** `GetAssetUrl` → CloudFront imzalı URL (browser teslimi, CDN caching — bkz. [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md)). `GetExternalDownloadUrl` → 15 dakika TTL'li S3 presigned GET URL (fal.ai gibi harici servisler için; CF'ten bağımsız, her ortamda çalışır).

---

## 9. Cross-Cutting

- **Güvenlik:** Job/channels/library/download/favorite/link → `CanManageStorePolicy` (TenantAdmin **+** StockOfficer; StockOfficer yalnızca `link`'te kendi mağazasına kısıtlı, gerisi tenant-scoped). Paket/sahne CRUD → `SuperAdminPolicy`. Bakiye/defter → `TenantAdminOrSuperAdminPolicy`. Tenant izolasyonu global query filter ile otomatik. `[FromForm]` create endpoint'i `.DisableAntiforgery()` (SameSite=Lax + CORS ile CSRF). `/hangfire` dashboard sadece SuperAdmin (`SuperAdminDashboardAuthorizationFilter`).
- **Cache:** `CacheTags.cs`'te `CreditWallet`, `CreditPackages`, `AiStudioDirections` (yön kataloğu, dil-bazlı partition + imzalı thumbnail URL'i nedeniyle UTC gece-yarısına bağlı TTL). Consume/purchase/refund/yön CRUD → ilgili tag invalidate. Tenant-scoped query'ler `t:{tenantId}:{key}` prefix alır.
- **Lokalizasyon:** Hata kodları + statik UI etiketleri 6 dosyada (`AppTranslations.{tr,en,de}.json` + `i18n/{tr-TR,en-US,de-DE}.json`). Yön adları/açıklamaları backend'de `AiStudio.Direction.{key}.*` anahtarlarıyla lokalize edilir (DB değeri İngilizce fallback). Işık/sahne etiketleri motor v2'de tamamen kalktı; **varyasyon niyeti rozeti de 2026-07-25'te kalktı** (`aiStudio.intent.*` anahtarları 3 dilden silindi) — sonuç kartı/kütüphane artık yalnız `aiStudio.variation` ("Varyasyon N") gösterir.
- **Frontend routing/menü:** `app.routes.ts` → `/ai-studio` lazy `aiStudioRoutes` (root = create, `/library`). `menu-items.ts` → `nav.aiStudio` girişi.

---

## 10. Veritabanı

`IApplicationDbContext` DbSet'leri: `CreditPackages`, `CreditLots`, `CreditTransactions`, `AiStudioJobs`, `AiStudioAssets`, `AiStudioAssetEvents`, `CreativeDirections`. Konfigürasyonlar [Data/Configurations/](../src/backend/Infrastructure/Data/Configurations/) altında; seeder'lar (`CreditPackageSeeder`, `CreativeDirectionSeeder`) `DatabaseSeeder`'da kayıtlı. Migration'lar [Data/Migrations/](../src/backend/Infrastructure/Data/Migrations/) altında (motor v2, 2026-07-24 → CreativeSetPlanner, 2026-07-25):

- **`AiStudioDirectionEngine`** — `SceneFamilies` tablosunu + job'daki `Mode`/`PinnedRole`/`SceneFamilyId` + asset'teki `SceneKeySnapshot` + event snapshot kolonlarını (`Placement`/`Palette`/`Props`/`Lighting`) düşürür; `CreativeDirections` tablosunu + job/asset/event'e `CreativeDirectionKey` (string) ve `Intent` (`VariationIntent`) kolonlarını kurar. Ürün hiç production'a çıkmadığından bayat provenance'lı `AiStudioJobs`/`AiStudioAssets`/`AiStudioAssetEvents` satırları **silinir** (kredi defteri `CreditLots`/`CreditTransactions` **dokunulmaz**).
- **`AiStudioCreditRepricing`** — paket seed'ini 50/$25·200/$80·500/$175'e reprice eder (data-only; canlı kredi olmadığından yalnız seed).
- **`AiStudioCreditsDecimalBalance`** — dört kredi kolonunu (`CreditLot.InitialCredits`/`RemainingCredits`, `CreditTransaction.Amount`, `AiStudioJob.CreditsCharged`) `int` → `decimal(9,2)` çevirir.
- **`AiStudioDropVariationIntent`** (2026-07-25, CreativeSetPlanner) — `AiStudioAssets.Intent` ve `AiStudioAssetEvents.Intent` kolonlarını düşürür (temiz iki-kolon drop; `Down` her ikisini `int NOT NULL DEFAULT 0` olarak geri ekler). **Şema tarafında bundan fazlası yoktur** — planlayıcının ürettiği `CreativeScenePlan` + kod-sahipli `AngleFreedom` zaten var olan `RecipeJson` metin kolonunun içinde (`RenderRecipe` JSON'ı) saklanır, yeni kolon/migration gerekmedi.

`CreativeDirectionSeeder` `SyncExistingContent=true` ile mevcut yönlerin içeriğini koddan senkronlar — v1 yayınında false'a çevrilir (insert-only'ye dönüş; SuperAdmin düzenlemeleri ezilmez).

> **Kanal modeli (`AiStudioChannels`) bir tablo değildir** — kod-içi static bir reçete tablosudur (oran/tier/kredi). Job/asset'te yalnızca `Channel` enum'u (int) saklanır.

> **Hangfire tabloları EF migration'a dahil değildir.** Hangfire kendi `[HangFire]` şemasını uygulama DB'sinde ilk açılışta otomatik kurar (`PrepareSchemaIfNecessary`). DDL izni gerektirir (prod'da DB sahibi siz olduğunuz için sorun yok).

---

## 11. Konfigürasyon Referansı

```jsonc
// appsettings.json (commit edilebilir, secret YOK)
"AiStudio": {
  "Provider": "Stub",                 // veya "FalAi"
  "WelcomeCredit": {                  // yeni trial tenant'a tek-seferlik hediye (§3)
    "Enabled": true,
    "Credits": 100,
    "ValidityDays": 30
  },
  "FalAi": {
    "BaseUrl": "https://queue.fal.run",
    "SocialModelId": "fal-ai/nano-banana-2/edit",   // ≤1080px tier
    "PremiumModelId": "fal-ai/nano-banana-2/edit",  // 2K tier
    "BackgroundRemovalModelId": "fal-ai/birefnet/v2",
    "SkipBackgroundRemoval": true,   // VARSAYILAN AÇIK: BiRefNet atlanır, kaynak PNG-normalize edilip DİREKT edit modele gider (playbook §2 doğrudan-gönder); false = cutout yedeği
    "PollIntervalSeconds": 2,
    "PollTimeoutSeconds": 180,
    "SafetyTolerance": "2"           // "1" en katı – "6" en serbest (kod default'u "4")
    // UpscaleModelId (default "fal-ai/seedvr/upscale/image") + UpscaleTargetLongEdge (default 4096) = FalAiOptions default'ları
    // ApiKey BURADA DEĞİL → src/backend/Api/.env (AiStudio__FalAi__ApiKey)
  },
  "Anthropic": {                    // CreativeSetPlanner (§5.3) — vision LLM ile set-planlama
    "BaseUrl": "https://api.anthropic.com",
    "Model": "claude-haiku-4-5-20251001",
    "MaxTokens": 2048
    // ApiKey BURADA DEĞİL → src/backend/Api/.env (AiStudio__Anthropic__ApiKey)
    // Anahtar yoksa startup ÇÖKMEZ, ama her render sahne planlamasında düşer (fallback varsayılan kapalı, §5.3)
  },
  "OpenAi": {                        // CreativeSetPlanner'ın ikinci, config-switchable sağlayıcısı (A/B görsel kalite karşılaştırması)
    "BaseUrl": "https://api.openai.com",
    "Model": "gpt-5-mini",
    "MaxTokens": 2048,
    "ReasoningEffort": "low"          // sadece gpt-5* modellerde gönderilir; diğer modellerde parametre tamamen atlanır
    // ApiKey BURADA DEĞİL → src/backend/Api/.env (AiStudio__OpenAi__ApiKey) — Anthropic ile aynı best-effort asimetri
  },
  "Planner": { "Provider": "Anthropic" }   // "Anthropic" | "OpenAi" — IPlannerClient hangi somut client'a çözümlenir
},
"aws": { "S3": { "AiStudioKeyPrefix": "ai-studio" } }
```

**Hangfire:** Ayrı konfig gerektirmez — uygulama bağlantısını (`ProdConnection` prod / `TestConnection` diğer) paylaşır, `[HangFire]` şemasını otomatik kurar. Dashboard sabit `/hangfire` yolunda (SuperAdmin). Worker sayısı varsayılan (`Environment.ProcessorCount * 5`).

**Secret'lar / sağlayıcı seçimi:** `Provider`/`ApiKey` (fal.ai), `Anthropic:ApiKey` ve `OpenAi:ApiKey` (CreativeSetPlanner'ın iki vision-LLM sağlayıcısı, `Planner:Provider` ile seçilir), dev'de `src/backend/Api/.env` (gitignore'da), prod'da environment değişkeni ile verilir (`__` = nested):

```ini
AiStudio__Provider=FalAi        # gerçek fal.ai (ÜCRETLİ) — Stub'a dönmek için "Stub"
AiStudio__FalAi__ApiKey=<fal-key>
AiStudio__Anthropic__ApiKey=<anthropic-key>   # CreativeSetPlanner — eksikse fallback'e düşer, startup'ı engellemez
AiStudio__OpenAi__ApiKey=<openai-key>         # CreativeSetPlanner (2. sağlayıcı) — aynı şekilde best-effort
AiStudio__Planner__Provider=Anthropic         # "Anthropic" | "OpenAi" — A/B karşılaştırma için değiştirilebilir
```

`ApiKey` **asla** `appsettings.json`'a yazılmaz. `Provider=FalAi` iken fal `ApiKey`'i yoksa uygulama açılışta hata verir; `Anthropic:ApiKey`/`OpenAi:ApiKey` eksikliği ise **startup'ı engellemez** — bilinçli asimetri, planlayıcı best-effort tasarlandığından (§5.3). İki client de her zaman kaydedilir (typed HttpClient); `Planner:Provider` sadece `IPlannerClient`'ın hangi somut client'a çözümlendiğini belirler.

---

## 12. Kapsam Dışı Kararlar

Bilerek yapılmayan tasarım kararları — **bekleyen iş değildir.** Yeniden önermeden önce buraya bak.

**Motor v2 kapsamı (2026-07-24)**

- **Ürün-only; on-model/try-on ayrı hat.** Gerçek mm ölçü + takma noktası + anatomi/izin ister, ilk motoru bloklar. `Product.MeasurementValue` prompt'a girmez → "gerçek boyut" ölçek garantisi vermez.
- **Cutout (BiRefNet) varsayılan KAPALI** (`SkipBackgroundRemoval=true`). NB2 in-context editing ürünü yerinde korur; cutout ince zincir/tırnak kenarını yanlış kesip kendisi bozulma sebebi olabiliyor. Kod duruyor, `false` ile yedek açılır.
- **Bedava re-render YOK.** "Ürün bozuk çıktı" yalnız analitik sinyaldir (`ProductChanged`) — bedava re-render suistimale açık.
- **Ağır kimlik QA (DINO/LPIPS/Delta-E) hard-gate YOK.** LPIPS hizalamaya duyarlı, DINO "aynı yüzük mü?" ölçmez, Delta-E kontrollü ışık ister. Savunma: güçlü kimlik-lock promptu + açıyı zorla değiştirmemek + iyi kaynak.
- **Çoklu-model router YOK.** `IAiImageProvider` seam ileride açık, ama router/benchmark/karmaşık fallback yapılmadı.
- **Kredi decimal:** standart 1.0 · premium 2K 1.5 · 4K 1.0. "İç birim/`CreditUnits`" fikri reddedildi — cüzdan uçtan uca `decimal(9,2)`.

**Yapılmayanlar**

- **Otomatik ödeme gateway'i yok ve olmayacak.** Kredi satın alma manuel: SuperAdmin kaydeder → tek transaction'da `Payment` (`Purpose=CreditPurchase`) + `CreditLot` + `Purchase` ledger satırı (all-or-nothing). Idempotency: `Payments(TenantId, TransactionReference)` filtered unique index → `Credit.Purchase.DuplicateReference`/409.
- **Çökme sonrası auto-resume yok.** Re-entrancy guard işi `Render.Interrupted` ile kapatır + iade eder; tenant yeniden oluşturur. Kredi güvenliği, parça-state'ten resume karmaşıklığına tercih edildi.
- **Kalıcı orphan-sweep job yok** (accept + observe). Hata yolu nesneleri kaynakta siler; artıklar `IObjectStorage.DeleteManyAsync` choke-point'inde `StorageDeletionsFailed` sayacıyla gözlenir.
- **Yazı bindirme (text overlay) ertelendi.** Kötü overlay markayı görselden çok yıpratır. Yapılırsa akıllı-şablon yöntemiyle: export anında ImageSharp ile render (non-destructive, 0 kredi), kenar bandı + gradient scrim, 2-3 küratörlü font — serbest sürükle-bırak editör değil.
- **Görsel-referans + model A/B ertelendi;** recipe-reuse ("bu tarzda üret") mevcut (`SceneBrief.Reproduce`). Görsel-referans çoklu-görsel modeli gerektirir; A/B için `SocialModelId`/`PremiumModelId` zaten per-tier sürülebilir.
- **Çoklu-ürün kompozisyonu ertelendi.** Seam hazır (`GenerateVariationsAsync` liste alır); değeri modelin N parçayı kimliklerini koruyarak kompoze edebilmesine bağlı — önce gerçek render'la doğrulanmalı.
- **Fallback edit modeli (MAI) YOK** (2026-07-02). "Kesin red" sıklığını gösteren üretim verisi yok; moderation'a takılan prompt fallback'te de takılır; geri eklemek ucuz — zor kısım ("red = fatura yok" sınıflandırması) zaten kodda.
- **Webhook yok — iki bacakta da polling** (2026-07-02). Webhook dışa açık endpoint + imza ister ve kaybolabilir; ciddi sistemler arkasına yine reconciliation polling koyar. Eşik: dakikada onlarca eşzamanlı render'a çıkılırsa webhook + SSE değerlendirilir.
- **Cutout cache yok** (YAGNI). BiRefNet kuruşluk ve saniyelik; içerik-hash'li S3 cache'i obje ömrü yönetimi getirirdi.
- **Kimlik QA hakemi / A/B-2 / style-lock — kanıt bekliyor** (2026-07-02). Hakem de hata yapan bir modeldir (pavé taş sayımı zayıf; yanlış alarm sapmadan çok yıpratır) ve yeni composer'ın gerçek sapma oranı ölçülmedi. Geri gelme şartı: bozuk görseller düzenli çıkarsa ya da başka mağazalara açılmadan önce.
- **"Kalanları tekrar dene" butonu kaldırıldı** (2026-07-03). Eksikleri değil listenin ilkini üretiyordu. Kısmi teslim + varyasyon-bazlı iade duruyor; sıklık `LogPartialSuccess` ile ölçülür.

**Süperseded / geçmiş kararlar**

- **`VariationIntent` → `CreativeSetPlanner`** (2026-07-25, §5.3). Kanıt: canlı 4-varyasyonluk sette promptların **%95'i birebir aynı** çıktı — 4 varyasyon birbirini görmeyen 4 ayrı çağrıydı. Planlayıcı yalnız yaratıcı katmanı üretir; kimlik/açı koddan gelir. Anthropic yeni bir **alt-işleyici** olarak eklendi (tenant görselleri ikinci sağlayıcıya da gider — kullanıcı bilerek kabul etti).
- **Sağlayıcı girdileri URL-tabanlı + anahtar istek-başına** (2026-07-05). Eski seam her girdiyi `Stream` alıyordu → S3'teki görsel indirilip base64 (+%33) geri yükleniyordu. Yol boyunca gizli bir hata çıktı: fal anahtarı `DefaultRequestHeaders`'daydı, yani S3 presigned indirmelerine de gidiyordu — S3 query-imzası + `Authorization` başlığını birlikte reddeder (`SkipBackgroundRemoval` yolu bu yüzden sessizce 400'dü) ve anahtar fal-dışı host'lara sızıyordu.
- **Eski sahne-motoru süperseded** (2026-07-24). 26-sahne katalog, ışık-modu ekseni, kompozisyon rolleri kaldırıldı (§5). Sağ kalan guard'lar taşındı: açı-koruma (`DirectionComposer.BuildPrompt`'ta, kimlik kilidinde değil — "Farklı açı" edit'i çelişmesin) ve prop-ikincil kuralı. Kimlik kilidindeki "appearance exactly as captured" + "and reflections" **kaldırıldı** (2026-07-25) — yapıştırılmış-görüntü kök nedeniydi; kilit artık yalnız tasarımı kilitler.
- **Asset silme soft-delete** (2026-07-06). Kredi ödenmiş görselin kalıcı silinmesi telafisizdi ve "beğenilmedi" kanıtını siliyordu. `FullAuditableEntity`; S3 baytları korunur. Çöp kutusu ekranı ileriye bırakıldı.
- **Create sayfası galeri-öncelikli** (2026-07-03, §6). Rol / çeşitlilik-modu / ışık seçicileri motor v2'de tamamen kalktı — kullanıcı yalnız yaratıcı yön + serbest metin verir.

**Beğeni analitiği** (2026-07-06) — her varyasyonun doğumu (`Produced`) ve her kuyumcu eylemi `AiStudioAssetEvents`'e, doğum künyesinin (yön/kanal/tip) kopyasıyla yazılır; analitik asset ömründen bağımsız. Komutlar `AiStudioAssetEventOccurred` yayınlar, tek dinleyici yazar, best-effort (iş akışını asla bozmaz). Ekran: `/platform/ai-studio-stats` (SuperAdmin; mercek = Direction/Channel/JewelryType — planlayıcının `Concept`'i kasıtlı olarak eksen **değil**: yüksek kardinaliteli).

> **Sayım semantiği:** `Produced`/`Deleted` yapısal olarak görsel-başına-bir → düz `COUNT`. `Liked` ve `ProductChanged` kuyumcu-tetiklemeli, yani tekrarlanabilir → **görsel bazında `DISTINCT`**. Düz sayılsalardı `ProductChangedRatePercent` %100'ü aşabilirdi.

**Krediler** (2026-07-24) — yeni trial tenant'a config-güdümlü promo lot (`AiStudio:WelcomeCredit`, **100 kredi/30 gün**, provisioning transaction'ı içinde). SuperAdmin elle hediye: `POST api/ai-studio/credits/grants` (para kaydı yok, `PromoGrant` defter satırı denetim izi). Kupon KODU sistemi YAGNI. Paket varsayılanları: **Starter 50/$25 · Plus 200/$80 · Pro 500/$175**.

**Çıktı-kalitesi değerlendirme döngüsü — future.** Kuzey-yıldızı yalnız gerçek render kalitesi ölçülürse kanıtlanır; pipeline'ın yeşil olması yetmez. Sırayla: (a) favori/indir/ürüne-bağla sinyallerini kalite skoruna bağla, (b) yön/kanal/model başına kazanan-varyasyon istatistiği (provenance zaten asset'te), (c) model A/B'yi bu metrikle sür.

### Playbook'a göre durum

[AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md) §5 yaratıcı standardı tanımlar; bu doküman onun
implementasyonudur. Faz 1-5 yol haritası **kapandı** — her fazın teknik çıktısı yukarıdaki ilgili bölümde
yazılı, tarihçesi git log'unda. Açık kalan tek şey playbook §6'daki kanıt-bekleyen maddelerdir (kimlik QA,
A/B-2, style-lock) — bkz. §12.

Her değişiklik kapanışı: `dotnet build` · `dotnet test` · migration · `npm run api` · `npm run lint`+`build` ·
`update-reference`.

---

## 13. Anahtar Dosya Haritası

**Backend** — Domain: [Credits/](../src/backend/Domain/AiStudio/Credits/), [Studio/](../src/backend/Domain/AiStudio/Studio/) (incl. `MetalColour.cs`) · Application: [AiStudio/](../src/backend/Application/AiStudio/) (incl. `Studio/Rendering/CreativeScenePlan.cs`, `CreativeSetResult.cs`, `AngleFreedom.cs`), seam'ler [IAiStudioJobQueue.cs](../src/backend/Application/Common/Interfaces/AiStudio/IAiStudioJobQueue.cs), [ICreativeSetPlanner.cs](../src/backend/Application/Common/Interfaces/AiStudio/ICreativeSetPlanner.cs) · Servisler: [Services/AiStudio/](../src/backend/Infrastructure/Services/AiStudio/) (incl. `CreativeSetPlanner.cs`, `AnthropicPlannerClient.cs`, `OpenAiPlannerClient.cs`, `FallbackScenePlanner.cs`, `CreativeScenePlanValidator.cs`, `JewelryIdentityRules.cs`) · Orchestration: [Background/AiStudioJobRunner.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobRunner.cs), [Background/AiStudioJobQueue.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobQueue.cs), [Background/AiStudioJobSweeper.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobSweeper.cs), [Background/CreditExpirySweeper.cs](../src/backend/Infrastructure/Services/Background/CreditExpirySweeper.cs) · DI/pipeline: [DependencyInjection.cs](../src/backend/Infrastructure/DependencyInjection.cs), [Extensions/HangfireExtensions.cs](../src/backend/Api/Extensions/HangfireExtensions.cs) · Endpoint'ler: [AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs), [AiStudioCredits.cs](../src/backend/Api/Endpoints/AiStudioCredits.cs), [AiStudioDirections.cs](../src/backend/Api/Endpoints/AiStudioDirections.cs)

**Frontend** — [features/ai-studio/](../src/angular/src/app/features/ai-studio/) (incl. `download-menu/`), [features/admin/subscription/subscription-view/credit-wallet/](../src/angular/src/app/features/admin/subscription/subscription-view/credit-wallet/)

---

## 14. Ticari Model Gerekçesi & AI+ Vizyonu

> Eski `KUYUMSMART-AI-PLUS-STRATEJI-VE-URUN-VIZYONU.md` dokümanının hâlâ geçerli üç parçası (2026-07-03'te buraya taşındı; dokümanın geri kalanı — eski preset kütüphanesi, FLUX model stratejisi, eski akış — süpersede edilmişti ve emekli edildi).

### 14.1 AI+ çatı vizyonu — gelecek modüller

**KuyumSmart AI+**, tüm AI destekli içerik/görsel/kampanya kabiliyetlerinin ticari çatı adıdır; **AI Studio** bu çatının ilk (ve şu an tek) modülüdür. Çatı isim bilinçli: modüler genişlemeye uygun, "tek feature" değil "ürün ailesi" hissi verir. Planlanan sıra:

| Modül                | Durum      | Amaç                                      |
| -------------------- | ---------- | ----------------------------------------- |
| AI Studio            | **Canlı**  | Görsel üretim, varyasyon, export          |
| AI Content Assistant | Sıradaki   | Caption, hashtag, post metni, ürün açıklaması |
| AI Campaign Engine   | Planlı     | Sezon bazlı kampanya paketleri            |
| AI Brand Kit         | Planlı     | Marka dili, renk, font, görsel tutarlılık |
| AI Reel Engine       | Uzak vade  | Video ve reel üretimi (compute maliyeti + tutarlılık zorluğu nedeniyle bilinçli en sona) |

### 14.2 Neden prepaid kredi — neden kullanıcı-başı veya aylık abonelik DEĞİL

Bu kararların gerekçesi ("abonelik yapsak mı?" tartışması yeniden açılırsa buradan başla):

- **AI maliyeti kullanıcı sayısıyla lineer artmaz** — 2 kişilik ekip yoğun üretebilir, 10 kişilik ekip az üretebilir. Seat-bazlı satış compute maliyetini yanlış eksende fiyatlar.
- **Kullanım düzenli dağılmaz** — kuyumcu sezonluk/kampanya döneminde yoğun üretir, aylarca az kullanır. Otomatik aylık kart çekimi esnafta "boşuna her ay para gidiyor" direnci üretir.
- **Prepaid operasyonu sadeleştirir** — başarısız recurring ödeme, kart güncelleme, iptal akışları ilk faza taşınmaz; peşin nakit akışı operasyonel maliyeti rahat taşır.
- **Satılan birim kredi, "görsel sayısı" değil** — kullanıcı yalnızca seçtiği final görseli sayar, ama sistem maliyeti üretilen TÜM varyasyonlarda oluşur (reroll dahil). "1 kredi = 1 standart görsel" dili (premium 2K = 1.5 kredi, decimal) maliyeti doğru temsil eder; "30 görsel" dili etmez.
- Cüzdanın lot + hareket defteri implementasyonu §3'te; paket kataloğu DB-driven (SuperAdmin CRUD).

### 14.3 Başarı ölçütleri (hedef tanımları — henüz ölçülmüyor)

| Metrik                                      | Hedef                 |
| ------------------------------------------- | --------------------- |
| İlk varyasyona ulaşma süresi                | < 20 sn               |
| Varyasyon seçme oranı (favori/indir/bağla)  | %25+                  |
| Consistency failure oranı ("ürün bozulmuş") | < %5                  |
| İlk 90 gün paket satın alma oranı           | uygun tenant'larda anlamlı büyüme |

Ölçüm altyapısı §12'deki "çıktı-kalitesi değerlendirme döngüsü" maddesine bağlanır — proxy sinyaller (favori/indir/ürüne-bağla) ve provenance alanları zaten kayıtlı, skorlama future.
