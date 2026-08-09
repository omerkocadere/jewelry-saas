# AI Studio Sistemi

Tek bir ürün fotoğrafından yaratıcı yöne (`CreativeDirection`) dayalı premium görsel varyasyonlar üreten, prepaid kredi ile satılan AI+ modülü. Kredi cüzdanı (decimal kredi), Hangfire-orkestreli render hattı, DB-seed'li **10 somut yaratıcı yön** kataloğu (+ gizli `auto`) + kanal + **plan-güdümlü composer** katmanı (`ICreativeSetPlanner` — vision LLM job başına tüm varyasyonları birlikte planlar, aynı çağrıda ürünün `jewelryType`'ını ve `metalColour`'ını da tespit eder; `DirectionComposer` deterministik olarak derler), fal.ai (Nano Banana 2) sağlayıcı entegrasyonu ve tenant kütüphanesi/export'u kapsar.

> Görsel üretim **standardı** — kanıt tabanı, model seçimi, girdi çekimi, yaratıcı kurallar (ürün tipi, yaratıcı yönler, plan-güdümlü çeşitlilik, kimlik-kilit) için: [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md). **Bu doküman o standardın implementasyonudur.**
> Ticari modelin gerekçesi ve AI+ çatı vizyonu: §14 (eski strateji dokümanının hâlâ geçerli kısmı buraya taşındı, gerisi emekli edildi).

**Hedef:** .NET 10 / C# 14 / Angular 22 · **Son güncelleme:** 2026-07-26 (**Yaratıcı yön kataloğu yeniden tasarımı** — 8 gevşek "ruh hali" yönü **10 somut sunum yönüne** (+ gizli `auto`) dönüştü: her yön artık gerçek bir yüzey/kurulum adlandırır, ruh hali ayrı bir karo değil yönün doğal sıcaklığından + açıklamasından + serbest metinden gelir. 5 yeni yön (`white-packshot`/`soft-studio`/`marble-stone`/`fabric-silk`/`gift-box`), 5 içerik-tazelenmiş (`dark-luxury`/`bold-color`/`natural-organic`/`editorial`/`surprise-me`), 3 eski belirsiz-ruh-hali yönü **kaldırıldı** (`clean-studio`/`soft-romantic`/`gift-celebration` → seeder `RemovedKeys` ile açılışta hard-delete; yayın-öncesi, provenance derdi yok). Mekanizma **değişmedi**, yalnız katalog içeriği (§5.6). Tasarım: `docs/superpowers/specs/2026-07-26-ai-studio-direction-catalog-rework-design.md`.)

**Önceki güncelleme:** 2026-07-25 (**CreativeSetPlanner + Planlayıcı v2** — set-seviyesi çeşitlilik sabit `VariationIntent` dörtlüsünden **plan-güdümlü bir vision LLM**'e taşındı (`ICreativeSetPlanner` → `CreativeSetPlanner`, job başına **tek çağrıda** tüm varyasyonları kaynak görselle birlikte gören Claude Haiku 4.5 varsayılan — OpenAI gpt-5-mini config-switchable ikinci sağlayıcı, §5.3/§11) — kanıt: canlı 4-varyasyonluk bir set, promptların %95'i birebir aynı çıkmıştı. Planlayıcı yalnız **yaratıcı katmanı** (`CreativeScenePlan`) üretir; kimlik/açı/entegrasyon koddan gelir, ayrı `system_prompt` kanalına gider; `VariationIntent` tamamen kaldırıldı. **Aynı gün, planlayıcı v2:** aynı tek vision çağrısı artık ürünün `jewelryType`'ını VE `metalColour`'ını (sarı/beyaz/pembe altın/two-tone/other) de tespit ediyor — metal rengi `system_prompt`'a **pozitif bir kilit** olarak eklendi (canlı bir sarı-altın→bakır sürüklenmesini kapatan kanıtlı düzeltme, §5.2/§5.4) ve frontend'deki **manuel tip seçici tamamen kaldırıldı** (tip artık her zaman kategoriden ya da planlayıcının tespitinden gelir, §5.2). Tasarım: `docs/superpowers/specs/2026-07-25-ai-studio-creative-set-planner-design.md`, `docs/superpowers/specs/2026-07-25-ai-studio-planner-v2-type-metal-colour-design.md`.)

---

## İçindekiler

- [1. Kapsam](#1-kapsam)
- [2. Mimari Genel Bakış](#2-mimari-genel-bakış)
- [3. Kredi Cüzdanı & Prepaid Paketler](#3-kredi-cüzdanı--prepaid-paketler)
- [4. Render Hattı](#4-render-hattı)
- [5. Yaratıcı Katman — Yaratıcı Yön · Kanal · Composer](#5-yaratıcı-katman--yaratıcı-yön--kanal--composer)
- [6. Kütüphane, Export, Favori & Ürüne Bağlama](#6-kütüphane-export-favori--ürüne-bağlama)
- [7. Görsel Sağlayıcı — Stub & fal.ai](#7-görsel-sağlayıcı--stub--falai)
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
| Arka plan temizleme       | `IAiImageProvider.RemoveBackgroundAsync` (BiRefNet — **varsayılan KAPALI**, `SkipBackgroundRemoval=true` doğrudan-gönder)   |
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
│                               StubAiImageProvider, FalAiImageProvider (+ FalEditModels: model-başına istek profilleri), AiStudioOptions
├── Services/Images/          → ImageDecoder, WebpEncoding, ImageErrors (product ile paylaşılan görsel çekirdeği)
├── Services/Background/      → AiStudioJobRunner + AiStudioJobQueue (Hangfire), CreditExpirySweeper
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
- `Queued` **değil** (Validating/RemovingBackground/Rendering — yani worker yarı-yolda çökmüş) → `AiStudio.Render.Interrupted` ile **temiz fail + (çekildiyse) iade**. Takılı job kalmaz.
- `Queued` → normal akış.

`OperationCanceledException` (shutdown) yukarı fırlatılır → Hangfire işi yeniden kuyruğa alır → bir sonraki pickup'ta guard onu interrupted olarak kapatır. İş hataları (provider/storage) yakalanır, domain'de `Fail`+iade edilir, **yeniden fırlatılmaz** (Hangfire failed-list'i sadece gerçek altyapı hataları için temiz kalır).

#### Edit dalı (`RunAsync` → `RenderEditAsync`, `Kind=Edit`)

Iterate-edit işleri render hattının kısaltılmışıdır: yaratıcı yön çözümlenmez, reproduce recipe yoktur ve **arka plan kaldırma atlanır** (girdi zaten bitmiş bir render; `StartBackgroundRemoval` + `StartRendering` art arda, aradaki durum hiç persist edilmez — istemci yanıltıcı "arka plan kaldırılıyor" görmez). Kaynak **indirilmez** (2026-07-05): `job.SourceImageKey` (= düzenlenen asset'in kendi S3 objesi) presigned URL olarak `ProviderImageInput.Url` ile modele verilir — fal görseli doğrudan S3'ten çeker, sunucudan bayt geçmez ve base64 şişmesi yoktur; kaynak asset create-render arası silindiyse kredi çekilmeden temiz fail. Tek prompt `ISceneComposer.ComposeEdit(EditBrief)` ile kurulur (güçlü fiil + tek talimat + kimlik kilidi + "sahne/ışık/kompozisyonu aynen koru" + kısa kapanış); ücret = kanal tanımının 1 varyasyonu; persist aynı `PersistVariationsAsync` (kaynak asset'in `RecipeJson`/`CreativeDirectionKey`'i düzenlenmiş varyasyona geçer — görünüm değişmez; planlayıcı **tekrar çağrılmaz**). Tek spec olduğundan kısmi başarı bütünüyle başarı/başarısızlığa iner; başarısızlıkta `FailJobAsync` tam (tek varyasyonluk) ücreti iade eder.

#### Upscale dalı (`RunAsync` → `RenderUpscaleAsync`, `Kind=Upscale`)

Print/4K işleri üç hattın en kısasıdır: sahne yok, composer prompt'u yok, **arka plan kaldırma yok** — içerik girdiğiyle BİREBİR aynı, sadece büyük çıkmalıdır ("beğenirse upscale", asla regenerate; playbook §6). Kaynak edit dalıyla aynı şekilde **indirilmez** (2026-07-05): `job.SourceImageKey` (= kaynak asset'in S3 objesi, kopyasız) presigned URL olarak verilir; ücret **sabit `AiStudioChannels.UpscaleCreditCost` (1 kredi)** — kanal maliyetinden bağımsız, çünkü iş (tek görselin piksel büyütmesi) kanaldan bağımsız aynıdır. Provider çağrısı `IAiImageProvider.UpscaleAsync(imageUrl)`: fal implementasyonu kaynağın GERÇEK boyutunu URL'den **ranged GET ile yalnız başlık baytlarını** çekip okur (`Image.IdentifyAsync`; çok-MB'lık master sunucudan hiç geçmez) ve `upscale_factor`'ı hedefe göre hesaplar (`UpscaleTargetLongEdge`, default 4096; ×1–×4 clamp — social 1080 ve premium 2560 aynı baskı hedefine iner), SeedVR2'ye aynı URL'i `image_url` olarak gönderir, `{ image: { url } }` yanıtını **Q95** (`WebpEncoding.PrintQuality`) WebP'ye çevirir. Persist aynı `PersistVariationsAsync` — kaynak asset'in `RecipeJson`/`CreativeDirectionKey`'i 4K master'a geçer ("bu tarzda üret" 4K görselden de çalışır), `ModelId` = upscale modeli (satırın "bu bir upscale çıktısı" kaydı). Create tarafında **upscale'in upscale'i reddedilir** (`AiStudio.Upscale.AlreadyUpscaled` 409 — piksel zaten hedefte, ikinci geçiş sıfır kazanca kredi keser); FE de 4K master kartlarda butonu gizler.

#### Render adımları (`RunAsync` → `RenderAsync`)

0. **Plan kur (planlayıcı + composer):** yaratıcı yön çözümlenir — `job.CreativeDirectionKey` (blank → `"auto"`; yön create sonrası zorla silindiyse de `"auto"`'ya düşer, job hard-fail olmaz) `CreativeDirections`'tan okunur. `AiStudioChannels.Definition(job.Channel)` ile kanal reçetesi bir kez çözülür (output shape, tier, kredi maliyeti, `options.CurrentValue.FalAi.ModelForTier(tier)` canlı okuma ile per-tier model). Recipe-reuse ise (`job.SourceRecipeAssetId`) kaynak asset'in `RecipeJson`'ı `RenderRecipe.FromJson` ile yüklenir (tolerant okuyucu; `IgnoreQueryFilters` + `TenantId` re-scope; null/bozuk → normal taze render'a düşer, uyarı loglanır) — reproduce ise planlayıcı **hiç çağrılmaz**, kaynağın `Plan`+`Angle`'ı pinlenir. Aksi halde `ICreativeSetPlanner.PlanSetAsync` (kaynak görsel + yön + kanal + kullanıcı yönü ile — **`CreativeSetRequest`'te `JewelryType` YOK**, model görselden kendi tespit eder) `VariationCount` kadar `CreativeScenePlan` + set-seviyesi `jewelryType`/`metalColour` tespitini tek **`CreativeSetResult`** içinde üretir (LLM hata/timeout → `FallbackScenePlanner` + `Unknown`/`Unknown`, §5.3). Tip **kategori-öncelikli** çözülür: `job.JewelryType` hâlâ `Unknown` ise (upload yolu) planlayıcının tespiti job'a geri yazılır (asset'ler persist edilmeden önce, stats bozulmaz); reproduce hiç vision çağırmadığından metal rengi her zaman `Unknown` kalır (eski ürünün rengi yeni ürüne asla sızmaz, §5.2). **`CreativeBrief`** (`JobId` + yön `Key`/`DirectionSentence`/`Avoid` + kanal + adet + jewelryType + **metalColour** + userDirection + `Plans` + reproduce) → `composer.Compose(brief)` → N adet `RenderVariation{Prompt, SystemPrompt, Seed, RecipeJson}` (composer planı + kod-sahipli `AngleFreedom` bütçesini derler, §5.4). Her biri `RenderSpec`'e map'lenir (ortak `ModelId`/`Width`/`Height`/`Tier` eklenir).
1. `StartValidating` → keyless guard (boş `SourceImageKey` ise `AiStudio.Render.SourceMissing` ile temiz fail) → `storage.GetExternalDownloadUrl` ile 15 dakikalık S3 presigned URL üretilir (sunucu indirmez).
2. `StartBackgroundRemoval` → `provider.RemoveBackgroundAsync(sourceUrl)`. **Varsayılan `SkipBackgroundRemoval=true`** (playbook §2, doğrudan-gönder): provider BiRefNet'i çağırmaz, kaynağı indirip PNG'ye normalize eder — durum makinesi yine `RemovingBackground`'dan geçer ama cutout adımı atlanır. `false` = BiRefNet cutout'u (opt-in yedek). Temiz görüntü bellekte doğar → 4. adıma in-memory PNG olarak taşınır.
3. **Kredi tüketimi** (`ConsumeAsync`, `VariationCount × channelDef.CreditCost` = kanal-tier maliyeti, `decimal`) → `StartRendering(totalCredits)`.
   > `CreditWalletService` her işlemini kendi izole `DbContext`'inde çalıştırdığından, kredi çekimi runner'ın change-tracker'ına dokunmaz — `job` attach kalır ve baştan sona tek referansla taşınır (Complete'e kadar).
4. `GenerateVariationsAsync([cleanedSource], specs)` → N varyasyon **eşzamanlı** render edilir (`Task.WhenAll`; her biri bağımsız bir fal kuyruğu turu, çıktı sırası = spec sırası), her spec kendi prompt/seed/size'ıyla bir çıktı. Dönüş **varyasyon-başına `Result<Stream>` listesi**dir (Faz 2 — kısmi başarı): **hepsi** patladıysa job klasik yoldan fail olur (tam ledger-netting iadesi); en az biri başarılıysa başarılılar teslim edilir. `PersistVariationsAsync` iki fazlı: **(1)** yalnız **başarılı** varyasyonlar S3'e **eşzamanlı** yüklenir (patlayan varyasyon slotunu korur — hayatta kalanların ordinal'ı `index+1` olarak değişmez, S3 key/DB satırı/dosya adı plan ile hizalı kalır), **(2)** her `AiStudioAsset` satırı **sıralı** eklenir (EF `ChangeTracker` thread-safe değil; provenance: `ModelId`, `Seed`, `ComposedPrompt`, `RecipeJson`, `CreativeDirectionKey`, `Channel`, `JewelryType`, `Tier` — hepsi `VariationStamp`/composed[i]'den; `RenderVariation.SystemPrompt` persist edilmez — `JewelryType`'ın saf fonksiyonu olduğundan reproduce'de yeniden üretilir, ekstra kolon gerekmez). Asset satırları tek `SaveChanges`'te yazılır → kısmi yüklemede yarım DB satırı kalmaz.
   > **Varyasyon-bazlı iade:** patlayan varyasyon sayısı × kanal kredi maliyeti, `RefundConsumedAsync`'in opsiyonel **`amount` sınırıyla** iade edilir — tutar her zaman defterdeki kalan borçla (`outstanding`) sınırlanır, aynı `refundRef` altına yazıldığı için sonra çalışabilecek tam-iade netting'i **kalanı** iade eder; iki yol üst üste binemez. İade, Complete `SaveChanges`'inden **önce** koşar: süreç tam o arada ölürse job non-terminal kalır → re-entrancy guard → `FailJobAsync` netting ile tamamlar. İade Result-failure verirse loglanır (manuel mutabakat) ama job fail edilmez — teslim edilen görseller gerçek.
5. `Complete`.

**Submit retry(1) — yalnız kesin redde:** fal, submit POST'una **hata status'üyle cevap verdiyse** istek kuyruğa hiç girmemiştir → fatura yok → tek sessiz retry güvenlidir (`AiStudio.Provider.Rejected`). POST'un kendisi **fırlattıysa** (cevap kaybı) veya poll timeout olduysa durum belirsizdir — fal üretmiş ve faturalamış olabilir — **asla retry edilmez** (§12 çifte-fatura koruması). Fallback modeli bilinçli olarak YOK (bkz. §12 karar defteri).

Hata yönetimi: `FailJobAsync` taze scoped `DbContext` ile reload eder (yarı-uygulanmış tracked değişiklikler bozmasın), ardından:

- **İade defterden** yapılır — `RefundConsumedAsync(ConsumeRef(id), RefundRef(id))`. Job'un `CreditsCharged` alanına bağlı değildir; idempotenttir.
- `FailureReason`'ı 1024'e truncate ederek yazar.
- **S3 prefix temizliği (best-effort):** `assets.DeleteJobAssetsAsync(tenantId, id, variationCount)` — başarısız denemenin yazdığı nesneleri (source + kısmi varyasyon yüklemeleri) deterministik aday anahtarlarla (`source.webp` + `0..n-1.webp`) `DeleteManyAsync` ile siler. DB satırları hiç commit olmadığından bu nesnelere başka kimse referans vermez. Fail-write'tan **sonra** ve **asla fırlatmadan** çalışır.

`EnsureSuccess(result, step)` başarısızlıkta `[{step}] {Error.Code}: {Error.DeveloperMessage}` fırlatır → bu metin `FailureReason`'a düşer (adım-etiketli teşhis).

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

**`CreativeSetPlanner`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/CreativeSetPlanner.cs)) — provider-agnostic orkestratör: wire-format'ı `IPlannerClient` ([seam](../src/backend/Application/Common/Interfaces/AiStudio/IPlannerClient.cs)) arkasındaki somut client'a bırakır — test'te sahte istemci verilir. İki somut client, ikisi de her zaman kayıtlı (typed HttpClient), `AiStudio:Planner:Provider` config anahtarıyla A/B görsel-kalite karşılaştırması için seçilir (varsayılan `Anthropic`): **`AnthropicPlannerClient`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/AnthropicPlannerClient.cs)) — Anthropic **Claude Haiku 4.5** (vision + zorlanmış tool-call ile structured output); **`OpenAiPlannerClient`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/OpenAiPlannerClient.cs)) — OpenAI **gpt-5-mini** (vision + strict `json_schema` `response_format` ile structured output; gpt-5* modellerde `reasoning_effort`, diğerlerinde atlanır). `CreativeSetPlanner` ham LLM JSON'unu (`{jewelryType, metalColour, plans}`) tam `VariationCount` kadar **doğrulanmış** plana + tip/renk enum'larına indirger (tanınmayan/eksik tip ya da renk **sessizce `Unknown`'a** düşer, §5.2); sayı yetersizse veya bir plan doğrulamadan geçmezse **tamamı** `FallbackScenePlanner`'a (+ `Unknown`/`Unknown`) düşer (kısmi/karışık bir set asla dönmez).

**Doğrulama** — `CreativeScenePlanValidator` ([dosya](../src/backend/Infrastructure/Services/AiStudio/CreativeScenePlanValidator.cs)): boş/120 karakterden uzun alanları ve enjeksiyon riski taşıyan ifadeleri (açı komutları — "from behind"/"high angle"/"rotate" vb. —, insan/el referansları — "model wearing"/"on a finger" vb. —, "ignore"/"disregard" gibi talimat-ezme dili) reddeder. Talimat hiyerarşisi: planlayıcının system-instruction'ı otoritedir; kullanıcının serbest metni yalnız **yaratıcı tercih** girdisidir, kimlik/açı/divergence kurallarını asla ezemez — kimlik kuralları zaten planlayıcı tarafından yazılmaz (§5.4), bu yüzden enjeksiyon kimlik katmanına ulaşamaz.

**`FallbackScenePlanner`** ([dosya](../src/backend/Infrastructure/Services/AiStudio/FallbackScenePlanner.cs)) — LLM kullanılamazsa (hata/timeout/anahtar yok) devreye giren küçük güvenlik ağı, **ana motor DEĞİL**: yön-agnostik dört sabit yapısal kompozisyon (temiz/ürün-baskın · stilize/bol negatif alan · atmosferik/sinematik · grafik/merkezi). Yön ruhu yine `DirectionSentence`'tan geldiğinden fallback seçilen yönle asla çelişmez; render başarısız olmaz, yalnız log'lanır (north-star: sessiz jenerik kalite kaybı gözlenir).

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

## 7. Görsel Sağlayıcı — Stub & fal.ai

`IAiImageProvider` seam ([dosya](../src/backend/Application/Common/Interfaces/AiStudio/IAiImageProvider.cs)): `RemoveBackgroundAsync(imageUrl)` (URL-in/stream-out) + `GenerateVariationsAsync(imageInputs, specs)` — her spec için bir çıktı (her spec kendi composed prompt'u + seed'i taşır; `ModelId`/`Width`/`Height` spec'ler arası ortak) + `UpscaleAsync(image)` (Print/4K piksel büyütme: içerik birebir korunur; fal impl SeedVR2, Stub impl ×2 bicubic resize). `imageInputs` modelin `image_urls` dizisidir: bugün tek temiz ürün; aynı seam ileride stil-referansı / çoklu ürün taşır. Data-URI mime'ı gerçek byte'larla eşleşir: edit girdisi PNG (alpha korunur), upscale girdisi saklanan WebP.

| Impl                  | Ne zaman                               | Davranış                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| ---------------------- | --------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `StubAiImageProvider`  | **Default** (`AiStudio:Provider=Stub`)  | Deterministik placeholder. `RemoveBackgroundAsync` presigned URL'den indirir, `GenerateVariationsAsync` spec başına deterministik hue/brightness/contrast kayması uygular.                                                                                                                                                                                                                                                                       |
| `FalAiImageProvider`   | `AiStudio:Provider=FalAi` + key         | Gerçek fal.ai queue API: **tier başına config'le sürülen edit modeli** (varsayılan `fal-ai/nano-banana-2/edit`; `ModelForTier`) + BiRefNet v2 (arka plan). Girdiler `ProviderImageInput` union'ıyla gelir (2026-07-05): **S3'te duran her nesne presigned URL olarak** gider — fal kendisi indirir, sunucudan bayt geçmez (edit kaynağı, upscale kaynağı, BiRefNet kaynağı); **yalnız bellekte doğan temiz cutout** base64 data URI olarak `image_urls`'e gömülür (S3'te saklanmadığı için URL yolu yok). Tek istisna: WebP girdiyi reddeden bir edit modeli (MAI-Image) yapılandırılmışsa provider URL girdisini önce indirip kayıpsız PNG data URI'ye çevirir (`IFalEditModel.AcceptsWebpInput`) — saklanan her nesne WebP olduğundan ham URL o modelde 422 olurdu. Upscale, boyutu tam indirme yerine **ranged GET ile sadece başlık baytlarından** okur (`upscale_factor` hesabı). Her spec'in istek gövdesi **model-başına profil** ile şekillenir (aşağı). |

**Model-başına istek profilleri** — `FalEditModels.cs` ([dosya](../src/backend/Infrastructure/Services/AiStudio/FalEditModels.cs)). fal modelleri queue protokolünü ve `{ images: [{ url }] }` yanıt şeklini paylaşır ama **istek şemaları farklıdır**, dolayısıyla tek bir sabit payload hepsine uymaz. Provider model-agnostiktir; gövdeyi `IFalEditModel` seam'i kurar (`FalEditModelResolver` config'teki model id'sine göre profili seçer):

| Profil                                       | `image_urls` | Oran                                          | Boyut                                              | Determinizm/Moderasyon                    |
| --------------------------------------------- | ------------- | ---------------------------------------------- | ---------------------------------------------------- | -------------------------------------------- |
| **`NanoBananaEditModel`** (`nano-banana*`)    | ✓             | `aspect_ratio` (kanal oranı → en yakın enum)   | `resolution`: Premium→`2K`, Social→`1K`               | `seed` + `safety_tolerance` (live config)    |
| **`MaiImageEditModel`** (`mai-image*`)        | ✓             | `aspect_ratio` (4:5 yok → en yakın `3:4`)      | yok (model kendi seçer)                                | yok — sunucu-tarafı, ayarlanamaz moderasyon  |

**DI seçimi** ([DependencyInjection.cs](../src/backend/Infrastructure/DependencyInjection.cs)): `AiStudio:Provider=FalAi` ise key zorunlu (yoksa startup'ta exception); `AddHttpClient` ile typed client (120 sn timeout). **API anahtarı client-default header DEĞİLDİR (2026-07-05):** provider anahtarı yalnız fal kuyruk isteklerine (submit/status/response) istek-başına ekler — aynı client presigned S3 URL'lerinden de okur ve S3, query-imzasının yanında fazladan `Authorization` başlığı taşıyan isteği reddeder (eski default-header hali `SkipBackgroundRemoval` yolunda gizli bir 400'dü); anahtar fal-dışı host'lara da sızmaz. Submit POST'ta **exception fırlatan deneme asla retry edilmez** (istek kuyruğa girmiş olabilir — kör retry ikinci, faturalanan render yaratabilir); yalnız fal'in **kesin ret** cevabı (hata status'u — kuyruğa girmedi, faturalanmadı) bir kez sessizce yeniden gönderilir (`MaxSubmitAttempts = 2`). Aksi halde `StubAiImageProvider`.

**Konfig** — `AiStudioOptions` ([dosya](../src/backend/Infrastructure/Services/AiStudio/AiStudioOptions.cs)): `Provider`, `FalAi.{BaseUrl, ApiKey, SocialModelId, PremiumModelId, BackgroundRemovalModelId, PollIntervalSeconds, PollTimeoutSeconds, SafetyTolerance}`. Edit modeli **tier başına** seçilir (`ModelForTier` → Social/Premium) — gizli global default yoktur, model tamamen config'ten gelir. **`ApiKey` secret'tir** — `src/backend/Api/.env` dosyasında `AiStudio__FalAi__ApiKey` olarak tutulur (DotNetEnv ile yüklenir, git-ignored; prod'da gerçek env değişkeni override eder). Asla appsettings'e yazılmaz, asla commit edilmez.

---

## 8. Görsel Depolama & CDN

`IAiStudioAssetService` → `AiStudioAssetService` ([dosya](../src/backend/Infrastructure/Services/AiStudio/AiStudioAssetService.cs)). S3-backed.

- **Key şeması:** `{prefix}/{tenantId}/{jobId}/source.webp` ve `.../{index}.webp`. Prefix: `aws.S3.AiStudioKeyPrefix` (default `ai-studio`).
- `UploadSourceAsync` — paylaşılan `ImageDecoder` ile validate + normalize (EXIF-strip), `WebpEncoding.EncodeResizedAsync` ile Q90 + 2048px cap (`WebpEncoding.SourceMaxDimension`; product source ile birebir aynı standart). `UploadVariationAsync`, `DownloadResizedAsync` (`WebpEncoding.EncodeResizedAsync`, Q85), `PutAsync`. `DownloadAsync` **private** — sadece `DownloadResizedAsync` tarafından kullanılır.
- **Paylaşılan görsel çekirdeği:** decode/validate/encode mantığı `Infrastructure/Services/Images/` altında (`ImageDecoder`, `WebpEncoding`) — `ProductImageService` ile bire bir aynı kod yolu, tekrar yok.
- **Hata teşhisi:** `PutAsync` hataları `AiStudioErrors.StorageFailed(operation, exception)` döner → S3 nedeni (`AccessDenied` vs `NoSuchKey` vs `ArgumentException`) `failureReason`'da görünür (self-diagnosing; sunucu log'u gerekmez).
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
    // Anahtar yoksa startup ÇÖKMEZ — FalAi'dan farklı olarak planlayıcı best-effort'tur, sessizce FallbackScenePlanner'a düşer (§5.3)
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

Bilerek yapılmayan, sonraki bir ihtiyaç ortaya çıkana kadar gerekmeyen tasarım kararları. Bunlar bekleyen iş değildir.

- **Motor v2 kapsam kararları (2026-07-24, spec `docs/superpowers/specs/2026-07-24-ai-studio-engine-redesign-design.md`).**
  - **Ürün-only; on-model/try-on AYRI HAT (v1'de yok).** On-model gerçek mm ölçü + takma noktası + anatomi/izin + farklı hata politikası ister — ilk motoru bloklar; ikame büst/stand/ölçek bağlamı. `Product.MeasurementValue` prompt'a girmiyor → "gerçek boyut" cümlesi ölçek garantisi vermez (ürün-only'de sorun değil).
  - **Cutout (BiRefNet) config-toggle, VARSAYILAN KAPALI** (`SkipBackgroundRemoval=true` — doğrudan-gönder, sektör-kanıtlı: Pebblely 2026 rebuild cutout'u kaldırdı, NB2 in-context editing ürünü yerinde korur, cutout ince zincir/tırnak kenarını yanlış kesip kendisi bozulma sebebi olabiliyor). Kod korundu; patlarsa `false` ile cutout yedeği açılır.
  - **Bedava re-render YOK.** "Ürün bozuk çıktı" yalnız analitik sinyaldir (`AiStudioAssetEventType.ProductChanged`, değer 9): bedava re-render suistimale açık (beğenmediğine "bozuldu" der, iki görseli de alır) + insan-review'a vakit yok. Kuyumcu herkes gibi normal kredi öder; asset'te concurrency-token/claim kolonu gerekmez.
  - **Ağır otomatik kimlik QA (DINO/LPIPS/Delta-E) hard-gate YOK.** LPIPS hizalamaya duyarlı (yeni açı/ışıkta yanlış-yüksek), DINO "aynı yüzük mü?" ölçmez, Delta-E kontrollü ışık ister — kuyum kimliği için hard-gate olamazlar. Savunma: güçlü kimlik-lock promptu + ürünün açısını zorla değiştirmemek + iyi kaynak. Kapalı-döngü kimlik hakemi bilinçli ertelendi.
  - **NB2 kalır, çoklu-model router YOK.** Doğal-dil edit'te güçlü, çoklu-referans native, entegrasyon hazır; `IAiImageProvider` seam ileride model değiştirmeye açık ama router/4-model benchmark/karmaşık fallback yapılmadı. "Farklı açı" tek-referans kontrollü kaldıraçtır (v1 edit-preset); çoklu-referans açı = v-next.
  - **Kredi decimal modele geçti** (§3/§13): standart 1.0 · premium 2K 1.5 · 4K 1.0. Eski "iç birim/`CreditUnits`" fikri kullanıcı geri bildirimiyle reddedildi — cüzdan uçtan uca `decimal(9,2)`, ×2/÷2 dönüşümü yok.
- **CreativeSetPlanner ile `VariationIntent` değiştirildi (2026-07-25, spec `docs/superpowers/specs/2026-07-25-ai-studio-creative-set-planner-design.md`, §5.3).** Kanıt: canlı bir 4-varyasyonluk set, promptların **%95'i birebir aynı** çıktı — tek değişen soyut niyet sıfatıydı, somut sahne (`DirectionSentence`) dördünde aynıydı ve 4 varyasyon birbirini görmeyen 4 ayrı fal çağrısıydı (set-düzeyi koordinasyon yok). Ek kusur: niyet kullanıcıya rozet olarak gösteriliyordu ("Commercial" e-ticaret sanılıyordu) ve taksonomi karışıktı (Commercial=amaç, Editorial/Bold=ruh, AlternativeComposition=yerleşim). **Karar:** deterministik string-birleştirme sahne konseptini çeşitlendiremez (yalnız kadraj/sıfat oynar); genel bir "mercek havuzu" da yön ruhuyla çelişebilir; kademeli "önce mercek sonra LLM" üçüncü geçici motor olurdu. Doğrudan **yapılandırılmış hibrit planlayıcıya** geçildi — job başına tek çağrıda tüm varyasyonları birlikte gören bir vision LLM (`ICreativeSetPlanner`), kimlik/açı/entegrasyonu **hiç yazmadan**, yalnız yaratıcı katmanı (`CreativeScenePlan`) üretir. Model: **Claude Haiku 4.5** — vision + structured output, maliyet ihmal edilebilir; asıl mesele maliyet değil **operasyonel/gizlilik**: Anthropic yeni bir **alt-işleyici** olarak eklendi (tenant ürün görselleri artık ikinci bir sağlayıcıya da gider — kullanıcı bunu bilerek kabul etti, §5.3) ve +1-3 sn gecikme (kabul edilebilir, imaj zaten 10-30 sn). `VariationIntent`'in `concept`/plan analoğu **analitiğe girmez** (§ aşağı, "Beğeni analitiği") — yüksek-kardinaliteli, stats ekseni değil.
- **Otomatik ödeme gateway'i yoktur ve olmayacaktır** (ürün kararı). Kredi satın alma manuel/elden tahsilattır: SuperAdmin subscription-view ekranından kaydeder → tek `Payment` satırı (`Purpose = CreditPurchase`, `Amount = package.Price`, abonelik ödemeleriyle simetrik `PaymentMethod` [`Manual`/`BankTransfer`/`CreditCard`] + opsiyonel `TransactionReference`) + ona bağlı `CreditLot` (`PaymentId`) + `Purchase` kredi-ledger kaydı. Üçü tek transaction'da yazılır (`BeginTransactionAsync` → all-or-nothing; yarıda çökme parasız kredi / kredisiz para bırakmaz). **Idempotency:** `TransactionReference` verilirse `Payments(TenantId, TransactionReference)` filtered unique index + ön-kontrol çift tahsilatı engeller (`Credit.Purchase.DuplicateReference` / 409). Para tek `Payment` defterinde (abonelik ödemeleriyle aynı tablo); `SubscriptionPeriodId` null olduğu için abonelik ödeme geçmişine sızmaz.
- **Çökme sonrası auto-resume yoktur** (tasarım tercihi). Worker render ortasında çökerse iş baştan devam ettirilmez; re-entrancy guard onu `AiStudio.Render.Interrupted` ile temiz kapatır ve çekilen krediyi iade eder, tenant yeniden oluşturur. Kredi güvenliği, parça-state'ten resume karmaşıklığına tercih edilmiştir.
- **Kalıcı orphan-sweep background job yoktur** (bilinçli — accept + observe). Hata yolu nesneleri kaynakta siler (`DeleteJobAssetsAsync`, best-effort); geriye yalnızca delete'in kendisi de başarısız olursa nadir, sadece-maliyet bir artık kalır. Bu artıklar aktif kurtarılmaz; tüm best-effort silmeler `IObjectStorage.DeleteManyAsync` choke-point'inden geçer ve orada `StorageDeletionsFailed` OpenTelemetry sayacı ile gözlenir/alert edilir. Periyodik reconciliation gerçek artık birikimi kanıtlanırsa — tercihen tüm modüller için tek bir iş olarak — eklenir.
- **Yazı bindirme (text overlay) — bilinçli olarak ertelenmiştir.** Temiz, kanal-boyutlu, export-hazır görsel zaten asıl çıktıdır; metin yerleşimini Canva/Photoroom zaten iyi yapar ve kötü bir overlay markayı görselden daha çok yıpratır. Yapılırsa **akıllı-şablon** yöntemiyle yapılır, serbest sürükle-bırak editör değil: (1) export anında ImageSharp ile render — non-destructive, 0 kredi, temiz master saklı, üretimden bağımsız; (2) overlap'a karşı alt/üst kenar bandı + gradient scrim, ürün merkezde kalır, band kenarda; (3) 2-3 küratörlü font (gömülü), boyut otomatik banda sığar; (4) preset renk + scrim'e göre otomatik kontrast; (5) birkaç akıllı şablon (alt marka şeridi, üst köşe indirim rozeti). İçerik kapsamı (marka / fiyat-indirim / serbest metin) yapım anında netleştirilir.
- **Görsel-referans + model A/B ertelenmiştir; recipe-reuse ("bu tarzda üret") mevcuttur.** Recipe-reuse: beğenilen kütüphane görselinin `RecipeJson`'ı (sahne/ışık/zemin/palet) yeni ürüne uygulanır — `SceneBrief.Reproduce` ile composer bu boyutları sabitler, rol/çerçevelemeyi çeşitlendirir; sahne kaynaktan türetilir; tek görsel girdi. Ertelenenler: (a) **görsel-referans** — referans görseli provider'a 2. `image_urls` olarak geçirip sahne/ışık/palet'i ondan almak (ürün kimliğini almadan); çoklu-görsel modeli gerektirir. (b) **model A/B** — Social tier için ucuz model ↔ nano-banana-2 karşılaştırması; config `SocialModelId`/`PremiumModelId` zaten per-tier sürülebilir, A/B ölçümü ileride.
- **Çoklu-ürün kompozisyonu bilinçli olarak ertelenmiştir.** N ürün yüklenir → her biri arka plan silinir → hepsi çok-görsel modele → "bu parçaları [sahne karosu] sahnesinde şık kompoze et, her birinin kimliğini koru". Provider seam (`GenerateVariationsAsync` `IReadOnlyList<Stream>` alır) zaten hazır → ileride sıfır-rework eklenir. Ertelenme gerekçesi: özelliğin tüm değeri modelin N farklı parçayı her birinin kimliğini koruyarak güvenilir kompoze edip edemediğine bağlı — bu yalnızca gerçek render'larla doğrulanır; tam multi-upload UX'i önce kurmak, kimlikler birbirine karışırsa boşa iş olur. nano-banana-2 (Premium) çok-görsel destekli; Social tier modeli A/B'ye bağlı.
- **Fallback edit modeli (MAI) — bilinçli olarak YOK (kullanıcı kararı, 2026-07-02).** Plan Faz 2'de "pasif fallback iskeleti" vardı; YAGNI gerekçesiyle iptal edildi: (a) "kesin red" sınıfının gerçek sıklığını gösteren üretim verisi yok — loglar (`AiStudio.Provider.Rejected`) önce bunu göstersin; (b) moderation'a takılan prompt büyük ihtimalle fallback modelde de takılır; (c) geri eklemek ucuz (~30 dk), çünkü zor kısım — "red = fatura yok" sınıflandırması — retry(1) için zaten kodda. Nano-banana kesintisinde job'lar temiz fail olur + tam iade çalışır.
- **fal webhook'u yoktur — iki bacakta da polling (kullanıcı onaylı karar, 2026-07-02).** Backend→fal: kuyruk polling (submit/poll/download); FE→backend: 2 sn'lik durum polling'i. Webhook dışa açık endpoint + imza doğrulaması ister ve kaybolabilir — ciddi sistemler webhook'un arkasına yine reconciliation polling koyar, yani webhook polling'i silmez, parça ekler. Mevcut ölçekte 2 sn polling'in kullanıcıya ve sunucuya yükü hissedilmez. Eşik: dakikada onlarca eşzamanlı render'a ulaşılırsa webhook (fal) + SSE push (FE — altyapı `SSE-SCALING.md`'de hazır) değerlendirilir.
- **Cutout cache yoktur (kullanıcı onaylı YAGNI, 2026-07-02).** BiRefNet kuruşluk ve saniyelik; içerik-hash'li S3 cache'i karşılığında obje ömrü yönetimi taşıyacaktı. Telemetri "aynı kaynak sürekli yeniden kesiliyor ve bekleme hissediliyor" derse geri gelir.
- **Faz 5 ① kimlik QA / ③ A/B-2 / ④ style-lock — kanıt-bekliyor rafta (kullanıcı kararı, 2026-07-02).** Faz 5'ten yalnız ② Print/4K yapıldı. ① otomatik kimlik hakemi (VLM karşılaştırma → FidelityWarning + ücretsiz re-render) ertelendi: hakem de hata yapan bir modeldir (özellikle pavé taş sayımı zayıf — yanlış alarm güveni sapmanın kendisinden çok yıpratır), yeni composer'ın gerçek sapma oranı henüz ölçülmedi, ve mevcut ölçekte kalite kontrol zaten kullanıcının gözü. **Geri gelme şartı:** "ürünü bozmuş" görseller düzenli çıkarsa, ya da sistem başka mağazalara açılmadan önce. Motor v2'de ilk adım atıldı — sonuç kartına **"Ürün bozuk çıktı"** eylemi (`ProductChanged`) eklendi, ama **analitik-only, bedava yeniden üret YOK** (suistimal riski; §12 üst blok); sinyal önce sapma oranını ölçer, otomatik hakem sonra. ③ A/B-2 (nano-banana vs Seedream) motoru değiştirmek için somut sebep doğunca koşulur (~$1-2, yarım gün); ④ marka style-lock çok kiracılı ölçekte satılır — ikisi de iptal değil, tetikleyici-bekliyor.
- **Create sayfası galeri-öncelikli düzene taşındı (kullanıcı kararı, 2026-07-03; motor v2 sadeleştirdi).** Sol-panel/sağ-tuval "form" düzeni reddedildi ("galeri ekranın kalbi olmalı — rakipler gibi"). Yeni düzen §6'da. Motor v2 ile **görsel türü (rol) / çeşitlilik-modu / ışık seçicileri tamamen kalktı** — kullanıcı yalnız yaratıcı yön + serbest metin verir; çeşitliliği `ICreativeSetPlanner`'ın job-başına planı üretir (2026-07-25'ten önce sabit `VariationIntent` dörtlüsüydü, §5.3). Rehber gövde metni büyütüldü, kredi metninden iade mekaniği çıkarıldı, kaynak-fotoğraf ipucuna "yakın çekim ürünü büyük göstermez" güvencesi eklendi (composer `true real-world size` talimatı gönderir). Upload'da otomatik tip-sınıflandırma artık gerçek: `ICreativeSetPlanner`'ın vision çağrısı `jewelryType`'ı da tespit eder (2026-07-25, planlayıcı v2, §5.2/§5.3) — ayrı bir sınıflandırma çağrısı/chip değil, aynı planlama isteğinin bir alanı; Faz 1'in ölü `Classification` config iskeleti YAGNI ile silinmişti (2026-07-05).
- **"Kalanları tekrar dene" butonu KALDIRILDI (kullanıcı kararı, 2026-07-03; motor v2'de de geçerli).** Buton kısmi başarıda eksik adetle aynı ayarlı YENİ bir job açıyordu; ama composer (o zamanki `VariationIntent` sırasıyla) her job'da baştan dağıtım yapıyordu — retry eksikleri değil listenin ilkini üretiyordu. Kullanıcının "nadir bir durum için neden karmaşıklık?" itirazı haklı çıktı: buton silindi, kısmi teslim + patlayan varyasyonun otomatik (varyasyon-bazlı) iadesi aynen kaldı, uyarı mesajı manuel doğru yolu tarif eder ("adet 1 + Üret"). Gerçek sıklık `LogPartialSuccess` (kanal + patlayan hata kodları) ile ölçülür.
- **Sağlayıcı girdileri URL-tabanlı yapıldı + fal anahtarı istek-başına (kullanıcı kararı, 2026-07-05).** Eski seam her girdiyi `Stream` alıyordu; edit ve upscale bu yüzden S3'te zaten duran görseli sunucuya indirip base64 (+%33) olarak fal'a geri yüklüyordu — kullanıcının izlediği işlere görsel başına ~1-3 MB gereksiz transfer. Yeni seam `ProviderImageInput` (kapalı union): S3'teki nesne → `Url` (fal kendisi çeker), yalnız bellekte doğan cutout → `InMemory` (base64 tek kaçınılmaz durum); `UpscaleAsync` artık URL alır ve boyutu **ranged GET ile sadece başlık baytlarından** okur (Width/Height kolonu + migration bilinçli reddedildi — YAGNI). Bu iş sırasında gizli bir hata da çıktı: fal API anahtarı `DefaultRequestHeaders`'daydı, yani istemcinin S3 presigned URL indirmelerine de gidiyordu — S3 query-imzası + `Authorization` başlığını birlikte reddeder (`SkipBackgroundRemoval` A/B yolu bu yüzden sessizce 400'dü) ve anahtar fal-dışı host'lara sızıyordu; anahtar artık yalnız kuyruk isteklerine istek-başına ekleniyor.
- **Eski sahne-motoru kararları motor v2'de SÜPERSEDE edildi (2026-07-24).** 26-sahne katalog v2 kart sözleşmesi, ışık-modu ekseni (`LightMode`/`CompatibleLightModes`/`LightClause`), Scale→TopDown kompozisyon rolleri — hepsi "beş zar" kök nedeninin parçasıydı ve kaldırıldı (§5). Sağ kalan guard'lar motor v2'ye taşındı: **açı-koruma** ("kaynak görüş açısını koru, görünmeyen yüzey uydurma" — artık render yolunda `DirectionComposer.BuildPrompt`'ta, kimlik kilidinde DEĞİL, ki "Farklı açı" edit'i çelişmesin) ve EndGuard'ın **prop-ikincil kuralı** ("prop'lar ürünün silüetini asla örtmez/kesmez"). Not: eski kimlik kilidindeki "appearance exactly as captured" piksel-dondurma + "and reflections" ifadeleri yapıştırılmış-görüntü kök nedeni olarak KALDIRILDI (2026-07-25); kimlik kilidi artık yalnız tasarımı kilitler, ışık/yansıma/gölge sahneye entegre olur. Eski kanıt dosyaları (`2026-07-05/06-scene-catalog-v2-*.md`) tarihseldir; 8-yön modeli o kanıtı yalnız referans malzemesi olarak besler.
- **Asset silme soft-delete oldu (kullanıcı talimatı, 2026-07-06).** Eski davranış hem satırı hem S3 nesnesini kalıcı siliyordu — kredi ödenmiş bir görsel için telafisizdi ve "beğenilmedi" kanıtını tarihten siliyordu. `AiStudioAsset` artık `FullAuditableEntity`; `Remove` çağrısını SoftDeleteInterceptor işaretlemeye çevirir, S3 baytları geri-getirme için korunur (`SoftDeleteAiStudioAssets` migration'ı). Kütüphane/link/export global filtreyle sileneni görmez; çöp-kutusu/geri-al ekranı ileriye bırakıldı.
- **Beğeni analitiği: append-only olay defteri + SuperAdmin istatistik ekranı (2026-07-06, motor v2'de yeniden künyelendi; 2026-07-25 CreativeSetPlanner ile `Intent` boyutu düştü).** Her varyasyonun doğumu (`Produced`) ve kuyumcunun her eylemi (favori/ürüne bağlama/indirme/4K/edit/reproduce/silme + `ProductChanged` sinyali) `AiStudioAssetEvents` tablosuna, görselin doğum künyesinin (**yaratıcı yön `CreativeDirectionKey` / kanal / tip** — motor v2: eski sahne/poz/kart/palet/ışık/kadraj snapshot kolonları migration'da düştü; `Intent` de 2026-07-25'te aynı yolla düştü, `AiStudioDropVariationIntent`) kopyasıyla yazılır — analitik asset ömründen bağımsız, her çapraz kesit sorgulanabilir. Yazım deseni: komutlar `AiStudioAssetEventOccurred` (MediatR notification) yayınlar; tek dinleyici (`RecordAiStudioAssetEvent`) yazar; `AiStudioAssetEventNotifier` best-effort — analitik iş akışını asla bozamaz. İndirme sinyali bilinçli QUERY handler'ında yazılır. Ekran: `/platform/ai-studio-stats` (SuperAdmin; `StatsDimension` = **Direction/Channel/JewelryType** merceği — `Intent` çıkarıldı, planlayıcının `CreativeScenePlan.Concept`'i kasıtlı olarak stats ekseni **değil**: yüksek-kardinaliteli, serbest metne yakın; n<30 satırlar "veri az" rozetiyle). `GetAiStudioLikeStatsQuery` tek gruplu sorguyu koşullu-agrega (EF Core 10 → tek `GROUP BY`) ile çalıştırır. **Sayım semantiği:** `Produced`/`Deleted` yapısal olarak görsel-başına-bir olduğu için düz `COUNT`; `Liked` ve `ProductChanged` ise kuyumcu-tetiklemeli, yani tekrarlanabilir olduğundan **görsel bazında `DISTINCT`** sayılır (ProductChanged'in sunucu tarafında dedup anahtarı yok — çift tık ikinci satır yazar). Düz sayılsalardı `ProductChangedRatePercent` %100'ü aşabilir ve prompt çalışmasını yönlendiren kırılma oranını şişirirdi.
- **Hoş geldin + hediye kredileri; paket fiyatları (kullanıcı kararları, 2026-07-24 güncel).** (a) Yeni trial tenant'ta config-güdümlü promo lot (`AiStudio:WelcomeCredit`, **100 kredi/30 gün**, `PromoGrant` — tenant provisioning transaction'ı içinde; `WelcomeCreditOptions`). (b) SuperAdmin elle hediye: `POST api/ai-studio/credits/grants` (`GrantAiStudioCreditsCommand`; para kaydı YOK — PromoGrant defter satırı denetim izidir) + abonelik görünümündeki kredi cüzdanına "Hediye Ver" formu. Kupon KODU sistemi bilinçli YAGNI. (c) Paket seeder varsayılanları: **Starter 50/$25 · Plus 200/$80 · Pro 500/$175**; kredi decimal (standart görsel 1.0 · premium 2K 1.5 · 4K 1.0). Lansman "+%50 kredi" kampanyası kod değil SuperAdmin düzenlemesidir.
- **Çıktı-kalitesi değerlendirme döngüsü — future.** "Dünyanın en iyi jewelry AI görsel üreticisi" hedefi yalnızca gerçek render kalitesi ölçülürse kanıtlanabilir; pipeline'ın yeşil olması yeterli değil. İleride: (a) kuyumcu geri-bildirim sinyali (favori/indir/ürüne-bağla zaten proxy metrik — bunları kalite skoruna bağla), (b) yön/kanal/model başına kazanan-varyasyon istatistiği (asset provenance: `CreativeDirectionKey`/`Channel`/`Tier`/`ModelId` zaten kayıtlı), (c) model A/B'yi (yukarıda) bu metrikle sürmek. Önce sinyal toplanır, sonra composer/model kararları veriyle ayarlanır — tahminle değil.

### Playbook standardına göre açık boşluklar & yol haritası

[AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md) (§5 yaratıcı standart) hedefi tanımlar. **Aşağıdaki Faz 1-5 tablosu TARİHSEL bir yol haritasıdır** (2026-07 sahne-motoru dönemi): Faz 1-3'ün yaratıcı motoru (`SceneFamily`/26 karo/roller/`LightMode`/`RecipeV2`/`/platform/ai-studio-scenes`) **Motor v2 yeniden tasarımıyla süpersede edildi** (2026-07-24 — güncel model §5, kararlar §12). Faz 2/4/5'in şasi işleri (kısmi başarı + varyasyon-bazlı iade, ürün yolu, iterate-edit, Print/4K, cutout config-anahtarı) yürürlüktedir. Tablo tarihsel kayıt için korunur:

| Faz | İş | Playbook | Durum |
| --- | --- | --- | --- |
| **0 — Doküman** | Playbook v2 (kanıt tabanı sıfırdan: n=22 sayımlar, vendor reçetesi, çift-eksenli katalog + kapsam matrisi, iddia-etiketli TAM URL kaynak listesi) + bu dokümandaki 2 doc-kod düzeltmesi (recipe-reuse preset çözümü §4; `SafetyTolerance` §11) | tamamı | **tamam (2026-07-02)** |
| **1 — Beyin** | Composer+rules **sıfırdan**: vendor-hizalı şablon (kimlik kilidi ÖNde + sonda kısa tekrar); `JewelryType` (+migration `AiStudioBrainV2`, Category-map `JewelryTypeResolver`, VLM config iskeleti); Framing→**kompozisyon rolleri** (Floating üretimden çıktı); job-bazlı recipe-seed + distinct-draw; **RecipeV2** (UserDirection dahil); **fal şeması doğrulandı: `seed` şemada VAR** (temizlik gerekmedi; determinizm garanti değil — tutarlılık Recipe'den) | §4, §5.1–5.4, §5.6 | **tamam (2026-07-02)** |
| **2 — Şasi + A/B** | **Kısmi başarı** + varyasyon-bazlı iade (`RefundConsumedAsync` tutar overload'u, ledger-cap'li) ✓; yalnız **red-cevaplı** submit'e retry(1) — çifte-fatura koruması aynen ✓; fallback iskeleti **iptal** (YAGNI, §12 karar defteri) ✓; **A/B-1 koşuldu** (`tools/Ab1Harness`, 5 gerçek foto × 2 yol): temiz girdide başa baş, dağınık fotoğrafta direkt yol `no_media_generated` ile reddetti + cutout yanlış kesti → **karar: BiRefNet kalır** (geri dönüş = `SkipBackgroundRemoval` config anahtarı); asıl ders girdi kalitesi (playbook §2) | §2 | **tamam (2026-07-02)** |
| **3 — Katalog** | **SceneFamily** entity+seeder+migration (**26 düz karo** + 3 ışık modu ekseni; eski `AiStudioPreset`/`PresetGroup`/`SeasonalTheme` tamamen söküldü — ürün production'a çıkmadığı için temiz sıfırdan, `SceneFamilyCatalog` migration'ı) ✓; sahneye-özel prop/palet havuzları + `CompatibleLightModes` create-doğrulaması ✓; FE **tek evrensel akış** (tek-tık/gelişmiş çatalı kaldırıldı — karo grid'in kendisi basit yol): düz karo grid + ışık modu seçici (karonun uyumlu modları, ilki default) + Consistent/Explore + her zaman görünür serbest metin ✓; **kısmi başarı rozeti** ("X/Y üretildi — kredi iade") ✓ + "kalanları tekrar dene" butonu (eksik adetle aynı ayarlı yeni job — **2026-07-03'te hatalı bulunup KALDIRILDI**, §12); sahne adları backend 3-dil + FE ışık/rozet etiketleri 3-dil ✓; SuperAdmin sahne kataloğu ekranı (`/platform/ai-studio-scenes`: kapak yükle/değiştir/kaldır — versiyonlu S3 anahtarı — + aktif/pasif) ✓; **kart kapakları**: kullanıcı gerçek AI Studio akışıyla üretir (impersonation ile test tenant'ı, aynı ürün × 26 sahne, Kare kanal) ve SuperAdmin ekranından yükler — ayrı üretim aracı bilinçli iptal | §5.5, §5.7 | **tamam (2026-07-02)** — kapaklar elle yüklenecek |
| **4 — Giriş + verim** | Kapsam 2026-07-02'de kullanıcıyla netleşti: ① **sayfa yeniden tasarımı** (pro-araç düzeni: sol sürekli ayar paneli + sağda yapışkan büyük sonuç tuvali; sürükle-bırak upload; progress bar yerine **kanal-oranlı iskelet varyasyon kartları**) ✓ tamam (2026-07-02) — **2026-07-03'te galeri-öncelikli düzenle DEĞİŞTİRİLDİ** (kullanıcı kararı; §6 + §12); ② **ürün yolu** ✓ tamam (2026-07-02): ürün detay ✨ butonu → `?productId=` ile create; kaynak = galeri seçici (`jobs/from-product`, sunucu tarafı kopya — yeniden yükleme yok); tür kategoriden otomatik (`JewelryTypeResolver` artık canlı); sonuç kartında **tek-tık "Ürüne ekle"** (`AiStudioAssetDto.Id` job DTO'suna eklendi) + dolu galeride **"değiştir" seçici** (`link?replaceProductImageId=`, slot devralma, kullanıcı seçer — sistem asla kendiliğinden silmez; §6); ③ **iterate-edit** ✓ tamam (2026-07-02): kütüphane + sonuç kartlarından "Düzenle" → `?editFrom=` modu (tek talimat kutusu); `jobs/edit` + `GET assets/{id}`; `AiStudioJob.Kind/SourceAssetId/EditInstruction` (migration `AiStudioIterateEdit`); runner edit dalı BG-removal'ı atlar, kaynak asset'in görüntüsü yerinde referanslanır (S3 kopyasız), rol/reçete/sahne-anlık-görüntüsü mirası; ücret = kaynak kanalın 1 varyasyonu; temiz-baştan deseni UX'te (tek talimat/hop; §6). **Kapsamdan çıkanlar:** cutout cache **iptal** (YAGNI — kuruşluk/saniyelik işlem, S3 ömür yönetimine değmez; telemetri aksini gösterirse döner); upload'da kırpma adımı **future** (rakiplerde yaygın değil — otomatik algılamaya güveniyorlar; ürün yolu dağınık-girdi payını zaten küçültüyor) | §2 | **tamam (2026-07-02)** |
| **5 — Hendek** | Kapsam 2026-07-02'de kullanıcıyla yeniden çizildi — yalnız ② yapıldı: ② **Print/4K ("4K Baskı")** ✓ tamam (2026-07-02): `jobs/upscale` + `AiStudioJob.Kind=Upscale` (edit kolonları paylaşıldı, migration gerekmedi); SeedVR2 piksel büyütme (`UpscaleModelId`/`UpscaleTargetLongEdge` config; gerçek boyuttan ×1–×4 faktör; Q95 `PrintQuality` WebP); sabit 1 kredi (`UpscaleCreditCost`); upscale'in upscale'i 409; FE kütüphane + sonuç kartı "4K" butonları (confirm dialog) + "4K" rozeti + `IsUpscale` bayrağı (§6). ① kimlik QA · ③ A/B-2 · ④ style-lock → **kanıt-bekliyor rafta** (gerekçe + geri gelme şartları §12 karar defterinde) | §5.7, §6 | **② tamam (2026-07-02)** — ①③④ rafta |

Her faz kapanışı: `dotnet build` sıfır hata · migration · `npm run api` (istemci rejen) · `npm run lint`+`build` · `update-reference`. Her karar **kendi feedback verimizle** doğrulanır (favori/indir/ürüne-bağla + kazanan-varyasyon istatistiği), tahminle değil.

---

## 13. Anahtar Dosya Haritası

**Backend** — Domain: [Credits/](../src/backend/Domain/AiStudio/Credits/), [Studio/](../src/backend/Domain/AiStudio/Studio/) (incl. `MetalColour.cs`) · Application: [AiStudio/](../src/backend/Application/AiStudio/) (incl. `Studio/Rendering/CreativeScenePlan.cs`, `CreativeSetResult.cs`, `AngleFreedom.cs`), seam'ler [IAiStudioJobQueue.cs](../src/backend/Application/Common/Interfaces/AiStudio/IAiStudioJobQueue.cs), [ICreativeSetPlanner.cs](../src/backend/Application/Common/Interfaces/AiStudio/ICreativeSetPlanner.cs) · Servisler: [Services/AiStudio/](../src/backend/Infrastructure/Services/AiStudio/) (incl. `CreativeSetPlanner.cs`, `AnthropicPlannerClient.cs`, `OpenAiPlannerClient.cs`, `FallbackScenePlanner.cs`, `CreativeScenePlanValidator.cs`, `JewelryIdentityRules.cs`) · Orchestration: [Background/AiStudioJobRunner.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobRunner.cs), [Background/AiStudioJobQueue.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobQueue.cs), [Background/CreditExpirySweeper.cs](../src/backend/Infrastructure/Services/Background/CreditExpirySweeper.cs) · DI/pipeline: [DependencyInjection.cs](../src/backend/Infrastructure/DependencyInjection.cs), [Extensions/HangfireExtensions.cs](../src/backend/Api/Extensions/HangfireExtensions.cs) · Endpoint'ler: [AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs), [AiStudioCredits.cs](../src/backend/Api/Endpoints/AiStudioCredits.cs), [AiStudioDirections.cs](../src/backend/Api/Endpoints/AiStudioDirections.cs)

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
