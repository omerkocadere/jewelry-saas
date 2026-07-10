# AI Studio Sistemi

Tek bir ürün fotoğrafından sahne karosuna (SceneFamily) dayalı premium görsel varyasyonlar üreten, prepaid kredi ile satılan AI+ modülü. Kredi cüzdanı, Hangfire-orkestreli render hattı, DB-seed'li sahne kataloğu + kanal + composer katmanı (ışık, karodan varyasyon başına çekilir — kullanıcıya sorulmaz; katalog v2, 2026-07-06), fal.ai sağlayıcı entegrasyonu ve tenant kütüphanesi/export'u kapsar.

> Görsel üretim **standardı** — kanıt tabanı, model seçimi, girdi çekimi, yaratıcı kurallar (ürün tipi, kompozisyon rolleri, sahne kataloğu, varyasyon, kimlik-kilit) için: [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md). **Bu doküman o standardın implementasyonudur.**
> Ticari modelin gerekçesi ve AI+ çatı vizyonu: §14 (eski strateji dokümanının hâlâ geçerli kısmı buraya taşındı, gerisi emekli edildi).

**Hedef:** .NET 10 / C# 14 / Angular 22 · **Son güncelleme:** 2026-07-09 (Sahne-sahipli yerleşim havuzu `SceneContent.PlacementPool` eklendi — yerleşimi sahnenin kendisi olan `levitation`/`water` karoları tip yerleşim havuzu yerine kendi yerleşim kartlarını taşır, temas-gölgesi cümlesi bu karolarda atlanır; diğer tüm prompt'larda gölge cümlesi ışık-nötr yazıldı ("grounded by a natural contact shadow" — eski sabit "soft", HardShadow çekilişiyle çelişiyordu); `mirror-black`/`water`/`levitation` prop+palet havuzları 4'e çıkarıldı (4-set'te tekrar çekiliş bitti); migration `SceneContentPlacementPool` — §5.1/§5.4/§5.6. Önceki 2026-07-08: Öncesi/Sonrası Vitrini eklendi — create sayfasında ilk-ziyarette bir kez otomatik açılan PrimeNG Image Compare modalı, iki statik görsel `kuyumsmart-public` S3 bucket'ından (public-read, imzasız — yılda bir değişen 2 pazarlama görseli için entity/migration/admin-ekranı kurmak overkill'di, bkz. §5.8) — §5.8; create sayfasının indirme menüsü kütüphaneyle aynı paylaşılan bileşene taşındı — §6; `CreditGrant.Create` fabrikası eklendi — hoşgeldin kredisi/manuel hediye/paket satın alma akışlarındaki tekrar eden lot+ledger mint kodu birleşti, `Reference` artık bu akışlarda `null`, cüzdan ekranı boşsa `LotId` fallback gösteriyor — §3; create sayfası **galeri-öncelikli düzenle baştan** yazıldı: sahne galerisi ekranın kalbi + kategori sekmeleri (`SceneCategory`, migration `SceneFamilyCategory`) + insanca adlar + "?" rehber paneli — §6; §14 ticari gerekçe & AI+ vizyonu eklendi, eski strateji dokümanı emekli; Faz 5 ② Print/4K 2026-07-02; ①③④ kanıt-bekliyor rafta — §12)

---

## İçindekiler

- [1. Kapsam](#1-kapsam)
- [2. Mimari Genel Bakış](#2-mimari-genel-bakış)
- [3. Kredi Cüzdanı & Prepaid Paketler](#3-kredi-cüzdanı--prepaid-paketler)
- [4. Render Hattı](#4-render-hattı)
- [5. Yaratıcı Katman — Sahne Karosu · Kanal · Composer](#5-yaratıcı-katman--sahne-karosu--kanal--composer)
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

AI Studio; upload, kalite doğrulama, sahne seçimi, arka plan temizleme, çoklu varyasyon üretimi, export ve kredi tüketimini uçtan uca kapsar:

| Yetenek                  | Karşılık                                                                                                                |
| ------------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| Upload                    | `POST /api/ai-studio/jobs` (multipart) + frontend WebP ön-sıkıştırma (`compressImageToWebp`)                            |
| Ürün yolu ("üründen üret") | `POST /api/ai-studio/jobs/from-product` (JSON) — kaynak mevcut `ProductImage`, sunucu tarafında kopyalanır (yeniden yükleme yok); tür kategoriden otomatik |
| Iterate-edit ("Düzenle")  | `POST /api/ai-studio/jobs/edit` (JSON) — bitmiş bir varyasyon + TEK talimat → tek düzenlenmiş varyasyon; kanal/tür/ücret kaynak görselden miras |
| Print/4K ("4K Baskı")     | `POST /api/ai-studio/jobs/upscale` (JSON) — bitmiş bir varyasyon AYNEN piksel büyütülür (~4K uzun kenar, SeedVR2); asla yeniden üretim değil; sabit 1 kredi |
| Kalite doğrulama          | `AiStudioAssetService.UploadSourceAsync` (paylaşılan `ImageDecoder` validate/normalize + `WebpEncoding` Q90/EXIF-strip) |
| Sahne seçimi              | `SceneFamily` karo kataloğu (düz grid); ışık karodan çekilir, kullanıcıya sorulmaz                                                             |
| Arka plan temizleme       | `IAiImageProvider.RemoveBackgroundAsync`                                                                                 |
| Çoklu varyasyon üretimi   | `GenerateVariationsAsync` (1–4), job lifecycle                                                                          |
| Export formatları         | 6 boyut, 0 kredi (`AiStudioExportFormat`)                                                                               |
| Kredi sistemi             | Lot + ledger cüzdanı, FIFO tüketim/iade/expiry                                                                          |

**Kapsam dışı (sonraki fazlar):** içerik/caption üretimi, batch üretim, marka kiti, kampanya motoru, reel/video.

---

## 2. Mimari Genel Bakış

Clean Architecture katmanlarına yerleşim (Domain → Application → Infrastructure → Api):

```
Domain/AiStudio/
├── Credits/          → CreditPackage, CreditLot, CreditTransaction + enum'lar + CreditErrors
└── Studio/
    ├── AiStudioJob, AiStudioJobStatus, AiStudioAsset, AiStudioExportFormat, AiStudioErrors
    ├── AiStudioChannel(+AiStudioChannels tablosu), AiImageTier, CompositionRole, JewelryType, VariationMode, LightMode
    └── Scenes/       → SceneFamily, SceneContent, SceneFamilyErrors

Application/
├── Common/Interfaces/AiStudio/  → IAiStudioCreditService, IAiImageProvider, IAiStudioStorage,
│                                   ISceneComposer, SceneBrief, RenderVariation, RenderRecipe, RenderSpec
└── AiStudio/
    ├── Credits/      → Purchase, Packages (CRUD), GetBalance, GetLedger, Common (DTO'lar)
    └── Studio/       → Create, GetJob, Library, Download, Delete, Link, Favorite, Channels, Scenes (CRUD), Common

Infrastructure/
├── Services/AiStudio/        → CreditWalletService, AiStudioAssetService,
│                               TemplateSceneComposer + JewelryRenderRules (composer beyni + paylaşılan kuyum bilgisi),
│                               StubAiImageProvider, FalAiImageProvider (+ FalEditModels: model-başına istek profilleri), AiStudioOptions
├── Services/Images/          → ImageDecoder, WebpEncoding, ImageErrors (product ile paylaşılan görsel çekirdeği)
├── Services/Background/      → AiStudioJobRunner + AiStudioJobQueue (Hangfire), CreditExpirySweeper
├── Data/Configurations/      → CreditPackage/Lot/Transaction + AiStudioJob/Asset/SceneFamily configs
└── Data/Seeders/             → CreditPackageSeeder, SceneFamilySeeder

Api/Endpoints/    → AiStudio.cs, AiStudioCredits.cs, AiStudioScenes.cs

Angular/features/ai-studio/                 → create flow (galeri-öncelikli tek akış), channel-picker, scene-picker (galeri), ai-studio-guide, store, library
Angular/features/admin/subscription/subscription-view/credit-wallet/  → bakiye kartı + cüzdan (defter) + satın alma
```

### İki eksenli erişim modeli

AI Studio erişimi **iki bağımsız eksenin** kesişimidir:

1. **Modül flag'i** — `TenantModules.AiStudio = 1 << 5` ([TenantModules.cs:30](../src/backend/Domain/Subscriptions/TenantModules.cs)). Tenant'ın abonelik planının `EnabledModules`'ünde bu bayrak yoksa AI Studio'ya erişim yoktur (`CreateAiStudioJobCommand` ilk olarak `subscription.GetEffectiveModules().HasFlag(TenantModules.AiStudio)` kontrolü yapar → yoksa `AiStudio.Create.ModuleNotEnabled` / 403).
2. **Kredi bakiyesi** — modül açık olsa bile üretim için kredi gerekir (1 kredi = 1 varyasyon). Kredi cüzdanı abonelikten **tamamen bağımsızdır**.

> Modül = "AI Studio'ya erişim/görünürlük (planla açılır)". Kredi = "üretim hakkı (prepaid ayrı satılır)". İkisi de gerekir.

---

## 3. Kredi Cüzdanı & Prepaid Paketler

### Entity'ler ([Domain/AiStudio/Credits/](../src/backend/Domain/AiStudio/Credits/))

| Entity              | Tip                                                   | Sorumluluk                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| ------------------- | ----------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `CreditPackage`     | `BaseAuditableEntity<int>` (tenant'a bağlı **değil**) | Katalog şablonu. `Name`, `Credits`, `ValidityDays` (default 365), `Price` (USD, `HasPrecision(18,2)`), `IsActive`. `EffectivePricePerCredit` runtime hesaplanır (saklanmaz). SuperAdmin CRUD + soft-deactivate.                                                                                                                                                                                                                                                                                                                                                                                          |
| `CreditLot`         | `BaseAuditableEntity<int>`, `ITenantEntity`           | **Bakiyenin kaynağı.** Bir satın alma/promo/iade partisi. `InitialCredits`, `RemainingCredits` (asla < 0), `PurchasedAt`, `ExpiresAt`, `Status`, `Source`, `PackageNameSnapshot`, `UnitPriceSnapshot`, opsiyonel `PaymentId` (satın alma lot'ları için ilgili `Payment` satırına bağ; promo/manuel/iade lot'larında null). **`RowVersion` (rowversion)** ile eşzamanlı tüketimde lost-update koruması. Davranış: `ConsumeUpTo(amount)`, `Refund(amount)`, `Expire()`. |
| `CreditTransaction` | `BaseAuditableEntity<int>`, `ITenantEntity`           | **Değişmez hareket defteri** (denetim izi). `LotId?`, `Type`, `Amount` (signed: + grant, − consume), `Reference`, `Description`. Tüketim/iade akışlarında `Reference` **korelasyon** taşır (job id / consume-refund eşleştirmesi — bkz. `RefundConsumedAsync`); yeni-lot grant akışlarında (`CreditGrant.Create`, aşağı) bilerek `null` — `Type` + `Description` zaten nedeni anlatır, ekranda boşsa `LotId` (`#12`) fallback gösterilir. Tek mantıksal işlem birden çok lot'a dokunursa lot başına bir kayıt.                                                                                                                                                                                                                                                                                                                                    |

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
| Studio Starter | 60    | 365 gün    | 45$   |
| Studio Plus    | 180   | 365 gün    | 120$  |
| Studio Pro     | 450   | 365 gün    | 270$  |

> Paket adları kullanıcı tarafından girilen DB değerleridir → lokalize edilmez.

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
     2. Sahne geçerli mi? (recipe-reuse'da kaynaktan türetilir)
     3. ★ BAKİYE ÖN-KONTROL ★  maliyet = varyasyon × kanal_kredisi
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

`ICommand<int>, ITenantScoped`. Zorunlu alanlar: `VariationCount`, `SceneFamilyId`, **`Channel`** (yayın kanalı → oran/tier/kredi) + **tam bir kaynak**: `Source` stream (upload yolu) **veya** `SourceProductImageId` (ürün yolu — validator tam birini zorlar). Opsiyonel (`init`): `JewelryType` (=`Unknown` — tip ipucu; tip-duyarlı sunum + kimlik kilidi), `PinnedRole` (`CompositionRole?`; null = roller kanala göre dağıtılır), `Mode` (=`Explore`; `Consistent` = tek sahne, yalnız rol değişir), `UserDirection` (serbest yön, ≤500), **`SourceRecipeAssetId`** ("bu tarzda üret"). Endpoint'te `file` multipart gövdeden, kalan tüm skalerler query-string'den bağlanır. Sıra:

1. **Modül gate** — `TenantModules.AiStudio` flag'i (yoksa 403).
2. **Sahne çözümleme (iki dal):**
   - **Normal job** — `SceneFamilyId` var mı + `IsActive` mi (yoksa 404 / 409). Işık artık istek parametresi değil (katalog v2) — uyumluluk kontrolü ve `LightModeIncompatible` hatası kalktı.
   - **Recipe-reuse** (`SourceRecipeAssetId` set) — sahne id, kaynak asset'in job'ındaki **canlı `SceneFamilyId` FK'sından** tek indeksli join ile okunur (`a.Job!.SceneFamilyId`; tenant-filter: kuyumcu yalnızca kendi render'ını tekrar üretebilir). `SceneKeySnapshot` **provenance** içindir, lookup için değil; FK delete-restricted olduğundan güvenlidir. `IsActive` ve ışık uyumu bilinçli kontrol edilmez (kullanıcı mevcut bir görünümü yeniden kullanıyor — recipe ışık cümlesini zaten pinler); `SceneFamilyId` yok sayılır (0 geçilebilir).
3. **Bakiye ön-kontrolü** — maliyet = `VariationCount × AiStudioChannels.CreditCost(Channel)` (Social=1, Premium=2 — tek doğruluk kaynağı `AiStudioChannels`; render'da çekilen formülün aynısı). `balance.TotalCredits < cost` ise `InsufficientBalance` (402, fail-fast; gerçek tüketim render başında). Premium job'un Social maliyetiyle eksik-kontrol edilmesini de engeller.
4. Job'u **`AwaitingSource`** olarak ekle (Channel/JewelryType/PinnedRole/Mode/UserDirection[blank→null]/SourceRecipeAssetId dahil) → SaveChanges (id'yi al; kaynak key'i job id'sini gömer).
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

Iterate-edit işleri render hattının kısaltılmışıdır: sahne karosu yüklenmez ve **arka plan kaldırma atlanır** (girdi zaten bitmiş bir render; `StartBackgroundRemoval` + `StartRendering` art arda, aradaki durum hiç persist edilmez — istemci yanıltıcı "arka plan kaldırılıyor" görmez). Kaynak **indirilmez** (2026-07-05): `job.SourceImageKey` (= düzenlenen asset'in kendi S3 objesi) presigned URL olarak `ProviderImageInput.Url` ile modele verilir — fal görseli doğrudan S3'ten çeker, sunucudan bayt geçmez ve base64 şişmesi yoktur; kaynak asset create-render arası silindiyse kredi çekilmeden temiz fail. Tek prompt `ISceneComposer.ComposeEdit(EditBrief)` ile kurulur; ücret = kanal tanımının 1 varyasyonu; persist aynı `PersistVariationsAsync` (kaynak asset'in `Role`/`RecipeJson`/`SceneKeySnapshot`'ı düzenlenmiş varyasyona geçer). Tek spec olduğundan kısmi başarı bütünüyle başarı/başarısızlığa iner; başarısızlıkta `FailJobAsync` tam (tek varyasyonluk) ücreti iade eder.

#### Upscale dalı (`RunAsync` → `RenderUpscaleAsync`, `Kind=Upscale`)

Print/4K işleri üç hattın en kısasıdır: sahne yok, composer prompt'u yok, **arka plan kaldırma yok** — içerik girdiğiyle BİREBİR aynı, sadece büyük çıkmalıdır ("beğenirse upscale", asla regenerate; playbook §6). Kaynak edit dalıyla aynı şekilde **indirilmez** (2026-07-05): `job.SourceImageKey` (= kaynak asset'in S3 objesi, kopyasız) presigned URL olarak verilir; ücret **sabit `AiStudioChannels.UpscaleCreditCost` (1 kredi)** — kanal maliyetinden bağımsız, çünkü iş (tek görselin piksel büyütmesi) kanaldan bağımsız aynıdır. Provider çağrısı `IAiImageProvider.UpscaleAsync(imageUrl)`: fal implementasyonu kaynağın GERÇEK boyutunu URL'den **ranged GET ile yalnız başlık baytlarını** çekip okur (`Image.IdentifyAsync`; çok-MB'lık master sunucudan hiç geçmez) ve `upscale_factor`'ı hedefe göre hesaplar (`UpscaleTargetLongEdge`, default 4096; ×1–×4 clamp — social 1080 ve premium 2560 aynı baskı hedefine iner), SeedVR2'ye aynı URL'i `image_url` olarak gönderir, `{ image: { url } }` yanıtını **Q95** (`WebpEncoding.PrintQuality`) WebP'ye çevirir. Persist aynı `PersistVariationsAsync` — kaynak asset'in `Role`/`RecipeJson`/`SceneKeySnapshot`'ı 4K master'a geçer ("bu tarzda üret" 4K görselden de çalışır), `ModelId` = upscale modeli (satırın "bu bir upscale çıktısı" kaydı). Create tarafında **upscale'in upscale'i reddedilir** (`AiStudio.Upscale.AlreadyUpscaled` 409 — piksel zaten hedefte, ikinci geçiş sıfır kazanca kredi keser); FE de 4K master kartlarda butonu gizler.

#### Render adımları (`RunAsync` → `RenderAsync`)

0. **Plan kur (composer):** sahne karosu yüklenir; `AiStudioChannels.Definition(job.Channel)` ile kanal reçetesi bir kez çözülür (output size = `image_size`, tier, kredi maliyeti, `falOptions.ModelForTier(tier)` ile per-tier model). Recipe-reuse ise (`job.SourceRecipeAssetId`) kaynak asset'in `RecipeJson`'ı `RenderRecipe.FromJson` ile yüklenir (tolerant okuyucu; `IgnoreQueryFilters`; null/bozuk → normal taze örneklemeye düşer). `SceneBrief` (**jobId** + sahne brief'i + **lightMode** + kanal + adet + jewelryType + pinnedRole + mode + userDirection + reproduce) → `composer.Compose(brief)` → N adet `RenderVariation{Prompt, Seed, Role, RecipeJson}`. Her biri `RenderSpec`'e map'lenir (ortak `ModelId`/`Width`/`Height` eklenir).
1. `StartValidating` → keyless guard (boş `SourceImageKey` ise `AiStudio.Render.SourceMissing` ile temiz fail) → `storage.GetExternalDownloadUrl` ile 15 dakikalık S3 presigned URL üretilir (sunucu indirmez).
2. `StartBackgroundRemoval` → `provider.RemoveBackgroundAsync(sourceUrl)` — fal.ai URL'i direk S3'ten çeker.
3. **Kredi tüketimi** (`ConsumeAsync`, `VariationCount × channelDef.CreditCost` = kanal-tier maliyeti) → `StartRendering(totalCredits)`.
   > `CreditWalletService` her işlemini kendi izole `DbContext`'inde çalıştırdığından, kredi çekimi runner'ın change-tracker'ına dokunmaz — `job` attach kalır ve baştan sona tek referansla taşınır (Complete'e kadar).
4. `GenerateVariationsAsync([cleanedSource], specs)` → N varyasyon **eşzamanlı** render edilir (`Task.WhenAll`; her biri bağımsız bir fal kuyruğu turu, çıktı sırası = spec sırası), her spec kendi prompt/seed/size'ıyla bir çıktı. Dönüş **varyasyon-başına `Result<Stream>` listesi**dir (Faz 2 — kısmi başarı): **hepsi** patladıysa job klasik yoldan fail olur (tam ledger-netting iadesi); en az biri başarılıysa başarılılar teslim edilir. `PersistVariationsAsync` iki fazlı: **(1)** yalnız **başarılı** varyasyonlar S3'e **eşzamanlı** yüklenir (patlayan varyasyon slotunu korur — hayatta kalanların ordinal'ı `index+1` olarak değişmez, S3 key/DB satırı/dosya adı plan ile hizalı kalır), **(2)** her `AiStudioAsset` satırı **sıralı** eklenir (EF `ChangeTracker` thread-safe değil; provenance: `ModelId`, `Seed`, `ComposedPrompt`, `RecipeJson`, `SceneKeySnapshot`, `Channel`, `Tier`). Asset satırları tek `SaveChanges`'te yazılır → kısmi yüklemede yarım DB satırı kalmaz.
   > **Varyasyon-bazlı iade:** patlayan varyasyon sayısı × kanal kredi maliyeti, `RefundConsumedAsync`'in opsiyonel **`amount` sınırıyla** iade edilir — tutar her zaman defterdeki kalan borçla (`outstanding`) sınırlanır, aynı `refundRef` altına yazıldığı için sonra çalışabilecek tam-iade netting'i **kalanı** iade eder; iki yol üst üste binemez. İade, Complete `SaveChanges`'inden **önce** koşar: süreç tam o arada ölürse job non-terminal kalır → re-entrancy guard → `FailJobAsync` netting ile tamamlar. İade Result-failure verirse loglanır (manuel mutabakat) ama job fail edilmez — teslim edilen görseller gerçek.
5. `Complete`.

**Submit retry(1) — yalnız kesin redde:** fal, submit POST'una **hata status'üyle cevap verdiyse** istek kuyruğa hiç girmemiştir → fatura yok → tek sessiz retry güvenlidir (`AiStudio.Provider.Rejected`). POST'un kendisi **fırlattıysa** (cevap kaybı) veya poll timeout olduysa durum belirsizdir — fal üretmiş ve faturalamış olabilir — **asla retry edilmez** (§12 çifte-fatura koruması). Fallback modeli bilinçli olarak YOK (bkz. §12 karar defteri).

Hata yönetimi: `FailJobAsync` taze scoped `DbContext` ile reload eder (yarı-uygulanmış tracked değişiklikler bozmasın), ardından:

- **İade defterden** yapılır — `RefundConsumedAsync(ConsumeRef(id), RefundRef(id))`. Job'un `CreditsCharged` alanına bağlı değildir; idempotenttir.
- `FailureReason`'ı 1024'e truncate ederek yazar.
- **S3 prefix temizliği (best-effort):** `assets.DeleteJobAssetsAsync(tenantId, id, variationCount)` — başarısız denemenin yazdığı nesneleri (source + kısmi varyasyon yüklemeleri) deterministik aday anahtarlarla (`source.webp` + `0..n-1.webp`) `DeleteManyAsync` ile siler. DB satırları hiç commit olmadığından bu nesnelere başka kimse referans vermez. Fail-write'tan **sonra** ve **asla fırlatmadan** çalışır.

`EnsureSuccess(result, step)` başarısızlıkta `[{step}] {Error.Code}: {Error.DeveloperMessage}` fırlatır → bu metin `FailureReason`'a düşer (adım-etiketli teşhis).

### Asset — `AiStudioAsset` ([dosya](../src/backend/Domain/AiStudio/Studio/AiStudioAsset.cs))

`ITenantEntity`. Temel: `JobId`, `AssetKey` (tam S3 key), `VariationNumber` (1-based, 1..N — S3 key/dosya adı ve kullanıcıya gösterilen sıra). Tenant kütüphanesinin satırı.

**Per-varyasyon provenance:** her varyasyonun kendi prompt/seed'i olduğundan bu alanlar job'da değil **asset'te** durur — `ModelId` (üreten model, ör. `fal-ai/nano-banana-2/edit`), `Seed` (iç/teknik; kuyumcuya gösterilmez — Gemini ailesinde determinizm garantisi yok, provenance amaçlı), `ComposedPrompt` (≤2000), `RecipeJson` (**RecipeV2** — recipe-reuse'in kaynağı), `SceneKeySnapshot` (karo sonradan rename/deactivate olsa da satır kendini açıklar), `Channel` + `Tier` (oran/maliyet denetimi), `Role` (audit kolonu — varyasyonun kompozisyon rolü; eski Framing satırları migration'da role map'lendi), `SourceRecipeAssetId?` (bu varyasyon başka bir asset'in tarzında üretildiyse), `IsFavorite` (kütüphane "favoriler" filtresi).

---

## 5. Yaratıcı Katman — Sahne Karosu · Kanal · Composer

**İlke:** sahne karosu (SceneFamily) somut sahne cümlesini ve sahneye-özel havuzları verir; ışık modu **ayrı bir eksendir**; tüm çeşitlilik/kuyum-zekası/guardrail tek beyinde (composer) toplanır. İnsan içermeyen, ürün kimliği birebir korunan, kanallar arası tutarlı görseller hedefi.

> Yaratıcı **standart** — ürün-tipi sunumu, kompozisyon rolleri, sahne kataloğu, iki-mod varyasyon, kimlik kuralları — [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md) §5'tedir. Bu bölüm o standardın Faz 3 implementasyonunu belgeler (eski 12-preset + `PresetGroup` + `SeasonalTheme` mimarisi tamamen söküldü — ürün hiç production'a çıkmadığından temiz sıfırdan yazıldı, migration eski tabloyu düşürür).

### 5.1 Sahne modeli — `SceneFamily` + `SceneContent` ([dosya](../src/backend/Domain/AiStudio/Studio/Scenes/SceneFamily.cs))

Global katalog (tenant'a bağlı **değil**), SuperAdmin/seed yönetimli; soft-deactivate (`IsActive`). Bir karo tek donmuş sahne değil **sahne ailesidir**: somut sahne cümlesi + composer'ın her job'da farklı kombinasyon çektiği küçük sahneye-özel havuzlar. UI/katalog alanları: `Key` (kararlı, URL-safe, değişmez), `DisplayName`, `Description`, `SortOrder` (düz grid'in TEK sıralaması — grup yok), `IsActive`, opsiyonel `ThumbnailKey` (karo görseli **sistemin kendisiyle** üretilir).

**`SceneContent` (value object — composer'ın okuduğu yaratıcı içerik):**

- `SceneSentence` — "Replace the entire background and scene behind the [ürün] with …" cümlesini tamamlayan somut sahne cümlesi (malzeme + ruh tek görsel cümlede; Google "sahneyi anlat, kelime listeleme")
- `PropPool` (JSON liste) — sahneye-özel, somut prop stilleri (varyasyon başına çekilir; ≤3 prop, JCK)
- `PalettePool` (JSON liste) — sahneye-uygun palet cümleleri (renk-kimlikli karolarda — örn. Cesur Renk Bloğu — renk varyantlarını bu havuz taşır)
- `PlacementPool` (JSON liste, **opsiyonel** — çoğu karoda boş) — yerleşimi sahnenin KENDİSİ olan karolar (`levitation` = süzülme, `water` = suyun üstünde kuru taş sahne) kendi yerleşim cümlelerini taşır; doluysa composer tip-default yerleşim havuzu YERİNE bunu çeker, temas-gölgesi cümlesini de karoya bırakır (tip havuzunun "lying flat on the surface" cümlesi bu sahnelerle çelişirdi — 2026-07-09)
- `Avoid` — sahneye-özel negatifler (evrensel insan-yok/kimlik-koru kuralları burada **değil** — composer guardrail'inde)
- `RecommendedChannels` (JSON liste) — picker "uygun karo öne çık" rozeti; kısıt değil
- `CompatibleLightModes` (JSON liste, **öneri sıralı** — ilki karonun doğal default'u, örn. Levitasyon `HardShadow` ile başlar) — create'te backend tarafından **zorlanır**

**`LightMode` (iç eksen — katalog v2'de kullanıcıdan kalktı, [dosya](../src/backend/Domain/AiStudio/Studio/LightMode.cs)):** `SoftStudio` (18/22 konsensüs) · `HardShadow` (2026 editoryal trendi) · `GoldenHour` (sıcak; asla dış mekân gün batımı, turuncu cast yasak). Kuyumcuya ışık SORULMAZ (12 rakip aracın hiçbiri sormuyor — kanıt raporu); composer ışığı karonun `CompatibleLightModes` listesinden **4. kutu olarak çeker** (salt 14; Explore'da varyasyon başına değişebilir, Consistent'ta set boyunca sabit) ve `LightClause(mode)` cümlesi recipe'ye **aynen** kaydedilir (reproduce ışığı birebir pinler). Job'daki `LightMode` kolonu `SceneCatalogV2` migration'ıyla düştü.

### 5.2 Kanal modeli — `AiStudioChannel` / `AiStudioChannels` ([dosya](../src/backend/Domain/AiStudio/Studio/AiStudioChannel.cs))

Kanal = "görseli **nerede** kullanacaksın" → oran + kalite **tier** (`AiImageTier` Social/Premium) + kredi. Görünümle (sahne karosu + ışık modu) **bağımsız eksen**. `AiStudioChannels` static tablosu **tek doğruluk kaynağıdır**: kredi ön-kontrol, tahsilat ve provider isteği (oran→`aspect_ratio`, tier→`resolution`) aynı tabloyu okur. (fal edit modellerinin **piksel boyut alanı yoktur** — W×H yalnızca orana ve tier'a çevrilir; §7.)

| Kanal         | Master (W×H) | Oran | Tier    | Kredi/var. |
| ------------- | ------------ | ---- | ------- | ---------- |
| InstagramFeed | 1080×1350    | 4:5  | Social  | 1          |
| StoryReels    | 1080×1920    | 9:16 | Social  | 1          |
| Square        | 1080×1080    | 1:1  | Social  | 1          |
| Website       | 1920×1080    | 16:9 | Social  | 1          |
| Ecommerce     | 2048×2048    | 1:1  | Premium | 2          |
| Magazine      | 2048×2560    | 4:5  | Premium | 2          |

Tier → model: `AiStudioOptions.FalAi.ModelForTier(tier)` (Social/PremiumModelId; §7). `AiStudioChannels.All` create-flow picker'a API'den (`GET channels`) servis edilir → frontend oran/maliyet gösterimi tahsilattan asla sapmaz.

### 5.3 Composer (beyin) — `ISceneComposer` ([seam](../src/backend/Application/Common/Interfaces/AiStudio/ISceneComposer.cs))

`Compose(SceneBrief) → IReadOnlyList<RenderVariation>` (N × `RenderVariation{Prompt, Seed, Role, RecipeJson}`). Rol (`CompositionRole`) hem prompt'un kompozisyon cümlesini şekillendirir **hem de** yapısal alan olarak taşınır → runner onu asset'e **audit kolonu** (`AiStudioAsset.Role`; library DTO'da rozet olarak yüzeyler) olarak yazar. Ama reproduce **`RecipeJson`'ına konmaz** — reproduce rolü yeni job'a göre yeniden çeşitlendirir, pinlemez.

- **`TemplateSceneComposer`** (varsayılan, LLM'siz, saf/deterministik): aynı brief → aynı plan. **Çekiliş tohumu job-bazlıdır** — `StableSeed($"{sceneKey}:{jobId}")` — yani aynı karoyla açılan iki ayrı job **farklı** somut sahne kombinasyonları çeker; palet ve prop çekilişleri karonun KENDİ havuzlarından yapılır (`Scene.PalettePool`/`Scene.PropPool` — sahneyle alakasız jenerik havuz kalmadı). Prompt, vendor-hizalı 5-6 cümlelik şablondur (playbook §5.4): **fiil+somut sahne cümlesi+çekilişler → kimlik kilidi ÖNDE (poz-sadakati kuralı dahil: istenen sunum ürünü yeniden çizmeden kurulamıyorsa kaynak açı korunur) → tip-duyarlı yerleşim+ölçek → çekilen ışık cümlesi+rol kompozisyonu → [kullanıcı yönü] → sonda tek cümlelik kısa yasak tekrarı** ([dosya](../src/backend/Infrastructure/Services/AiStudio/TemplateSceneComposer.cs)).
- **`LlmSceneComposer`** (opsiyonel, gelecek dilim): aynı seam, brief'i LLM ile açar; aynı kuralları kullanır (bypass edemez).

**`SceneBrief` v2** = { **`JobId`** (çekiliş tohumu), `SceneFamilyBrief` (Key + SceneSentence + PropPool + PalettePool + Avoid + **LightModes** + **PlacementPool**), `Channel`, `VariationCount`, **`JewelryType`**, **`PinnedRole?`** (null = kanal-sıralı dağıtım), **`Mode`** (Explore/Consistent), `UserDirection?`, `Reproduce?` (RecipeV2) }.

### 5.4 `JewelryRenderRules` v2 — kanıt-etiketli kuyum bilgi tabanı ([dosya](../src/backend/Infrastructure/Services/AiStudio/JewelryRenderRules.cs))

Playbook'un kanıt tabanından sıfırdan yazıldı; her yaratıcı kural kanıt etiketi taşır (n/22 fotoğraf konsensüsü veya resmî vendor rehberi):

- **`IdentityLock(type)`** — prompt'un en önemli cümlesi, **ÖNDE** (Google kanonik "completely unchanged" kalıbı + OpenAI "her turda tekrarla" mutabakatı): metal rengi/taş sayısı-dizilimi/oran/doku aynen + **tip-özel kuyruk** (yüzük→prong+band, kolye→bakla+kapama+pandantif, küpe→çift aynılığı, bilezik→profil, set→her parçanın kimliği).
- **`EndGuard(type, sceneAvoid)`** — sondaki **tek cümlelik** kısa tekrar: yazı/logo/insan/el yok + ürünü değiştirme + sahnenin avoid'i. Eski blok-guardrail gitti; büst/stand/tabak artık **yasak DEĞİL** (placement opsiyonu — eski "no mannequins" büstü de engelliyordu).
- **`PlacementsFor(type)`** — tip-default sunum havuzları: yüzük dik/açılı (6/22), kolye doğal drape (5/22; büst opsiyon 2/22), küpe simetrik çift (4/22), bilezik doğal kavis, set düzenli grup (≤3 parça, JCK). `Unknown` tip-nötr güvenli havuz. Karo kendi `PlacementPool`'unu taşıyorsa (§5.1 — `levitation`/`water`) tip havuzunun yerine o geçer; temas-gölgesi cümlesi de o karolarda atlanır (yerleşim kartları kendi zeminini/gölgesini anlatır), diğer karolarda sıfat-sız `"grounded by a natural contact shadow"` olarak yazılır — gölgenin yumuşak/keskin KARAKTERİ yalnız `LightClause`'a aittir (2026-07-09; eski sabit "soft contact shadow", HardShadow çekilişleriyle çelişiyordu).
- **`LightClause(mode)`** — üç ışık modunun tam cümlesi. Her modda değişmez üçlü korunur: metalin GERÇEK rengi (13/22) + kontrollü yansıma (16/22, 1 numaralı zorluk) + taşta sparkle aksanı (3/22 pro); yalnız ışığın KARAKTERİ değişir (SoftStudio yumuşak/difüz 18/22 + "gördüğün metale göre sıcaklık"; HardShadow tek sert kaynak + tek keskin gölge; GoldenHour kontrollü sıcak parıltı, kesinlikle iç mekân, turuncu/sepya cast yasak).
- **`RoleComposition(role)` + `RoleOrderFor(channel)`** — rol optiği (Main 85mm / Detail 100mm makro / Styled ≤3 prop / TopDown boyutlu tepeden — düz-cansız seriliş yasak) + kanal-sıralı Auto dağılımı (4 kadraj).
- **`NormalizeDirection`** (yalnız whitespace normalizasyonu — kelime filtresi yok, savunma IdentityLock+EndGuard+`safety_tolerance`), **`StableSeed`** (FNV-1a), **`PickVaried`** distinct-draw (aynı job'un varyasyonları aynı havuzdan **farklı** girdiler çeker; havuzlar artık sahneye-özel — `IReadOnlyList<string>` alır).

### 5.5 Çeşitlilik motoru — roller + mod + reproduce

**`CompositionRole`** (kadraj değil, karenin AMACI — playbook §5.3): `Main` (ana satış karesi), `Detail` (taş/işçilik makrosu), `Styled` (editoryal), `TopDown` (boyutlu tepeden flat-lay — kanıt raporu §2; katalog v2'de `Scale`'in yerini aldı: 'gerçek boyut' güvencesi zaten her prompt'ta cümle olarak var, Scale Main'in kopyasıydı; enum değeri 2 emekli edildi, asla geri kullanılmaz, eski veriler migration'la Main'e taşındı). `PinnedRole` set ise tüm set o role; null ise `RoleOrderFor(channel)` sırası dağıtılır — satış yüzeyleri Main ile, sosyal yüzeyler Styled ile başlar, Main hiç düşmez. **Floating üretimden çıktı** ("floating jewelry syndrome"); bilinçli Levitasyon, katalog fazında kullanıcı-seçimli sahne karosu olarak döner — hiçbir rol ürünü süzdürmez.

**`VariationMode`** (playbook §5.6, Pebblely "similar vs varied" deseni): `Explore` (default) her varyasyon için havuzlardan **farklı** somut kombinasyon çeker (distinct-draw); `Consistent` kombinasyonu bir kez çekip set boyunca sabitler — yalnız rol değişir (katalog serisi).

**Reproduce (recipe-reuse "bu tarzda üret"):** `SceneBrief.Reproduce` set ise composer **RecipeV2**'nin boyutlarını sabitler — `Scene`(sahne key)/`Placement`/`Lighting`(ışık modu cümlesi dahil)/`Palette`/`Props`/**`UserDirection`** (v1'in düşürdüğü "palmiye" bug'ının fix'i: serbest metin artık tarifin parçası ve yeni ürüne taşınır). Yeni job'da kullanıcı yeni bir yön yazdıysa o kazanır. Rol/kanal yeni job'dan gelir (kullanıcı oran/rol kontrolünü korur). Ham `ComposedPrompt` replay bilinçli reddedildi (2000-char truncate + şablon evrimi). (Eski v1/v2 preset-dönemi kütüphane satırları Faz 3 migration'ında silindi — ürün hiç yayınlanmadığından geriye-uyum yükü taşınmadı; `RenderRecipe.FromJson`'ın tolerant okuyucusu duruyor.)

### 5.6 Sahne kataloğu (26 karo — `SceneFamilySeeder`, idempotent)

Playbook §5.5 çift-boşluk analizinin karoları, **düz grid** (iç içe grup yok — `SortOrder` tek sıralama). Her karo bir **`SceneCategory`** rafı taşır (Studio/Premium/Natural/Context/Seasonal — migration `SceneFamilyCategory`): yalnızca galeri sekmelerinin filtre ekseni, composer asla okumaz — eski nested `PresetGroup`'un dönüşü değildir. Makro = **rol** (karo değil); sezonluk günler artık **first-class karo** (0/8 rakipte yok — Türk kuyum satış takvimi farklılaşması):

| Sıra | Karolar (SortOrder aralığı) |
| --- | --- |
| Stüdyo & renk (10-50) | `studio-white` · `studio-gradient` · `studio-black` · `color-block` · `pastel` |
| Premium yüzey (60-110) | `marble` · `podium` · `velvet` · `silk` · `travertine` · `mirror-black` |
| Doğal (120-180) | `wood` · `stone` · `sand` · `greenery` · `flowers` · `botanical` · `water` |
| Bağlam, insansız (190-220) | `gift-box` (kanonik örnek #1'in karosu) · `vanity` · `boutique` · `levitation` (default asla — kullanıcı seçer; doğal ışığı HardShadow) |
| Sezonluk (230-260) | `valentines` · `winter` · `mothers-day` · `bridal` |

Her karo: sahne cümlesi + 4-7'li prop havuzu + 3-5'li palet havuzu + avoid + önerilen kanallar + uyumlu ışık modları; yerleşimi sahnenin kendisi olan `levitation`/`water` karoları ayrıca 4'lü **sahne-sahipli yerleşim havuzu** taşır (§5.1 `PlacementPool`). Adlar/açıklamalar `AiStudio.Scene.{key}.DisplayName|Description` anahtarlarıyla 3 backend dilinde lokalize (DB değeri İngilizce fallback).

### 5.7 Endpoint'ler — `/api/ai-studio/scenes` ([AiStudioScenes.cs](../src/backend/Api/Endpoints/AiStudioScenes.cs))

GET `?activeOnly=` (authenticated) · POST / PUT `{id}` / POST `{id}/set-active` / POST `{id}/thumbnail` (multipart, `.DisableAntiforgery()`) / DELETE `{id}/thumbnail` (SuperAdmin). Create/Update komutları `Category` (SceneCategory) taşır. `SceneFamilyDto` `Category` ve `RecommendedChannels`'ı projeksiyon eder (`CompatibleLightModes` katalog v2'de picker DTO'sundan kalktı — ışık kullanıcıya sunulmaz; SuperAdmin içerik yönetimi iç listeyi düzenlemeye devam eder), `ThumbnailUrl` CloudFront-imzalı üretilir. Kanal kataloğu ayrı: `GET /api/ai-studio/channels` (§5.2 → `AiStudioChannelDto`, read-only, tüm roller).

**Karo kapağı (thumbnail) sahipliği** — kapak **yalnızca** upload/remove endpoint'lerinin malı: upload görseli doğrular/normalize eder (`ImageDecoder` — ürün pipeline'ıyla aynı otoriter yol), 768px WebP'ye encode eder ve **versiyonlu anahtara** yazar (`{prefix}/scenes/{sceneKey}/{v7-guid}.webp` — her yükleme yeni URL, CDN asla bayat kapak gösteremez), sonra `SceneFamily.SetThumbnail` ile pointer'ı değiştirir ve eski objeyi best-effort siler. Create/Update komutları `ThumbnailKey` taşımaz — istemci hiçbir zaman ham S3 anahtarı görmez. Cache invalidation: tüm sahne komutları `CacheTags.AiStudioScenes` düşürür.

**SuperAdmin ekranı** ([platform/ai-studio-scenes](../src/angular/src/app/features/platform/ai-studio-scenes/ai-studio-scenes.ts), `/platform/ai-studio-scenes`): karo grid'i (kapak önizleme + key + sıra), kapak yükle/değiştir/kaldır (paylaşılan gizli file input), aktif/pasif toggle. Sahne içeriği (cümle, havuzlar) **bilerek düzenlenemez** — içerik seeder + AppTranslations'ta yazarlanır; UI düzenlemesi yalnız DB fallback'ini değiştirip çevirilerden sessizce koparırdı.

### 5.8 Öncesi/Sonrası Vitrini — statik public bucket (no entity, no admin ekranı)

Ürünün etkileyiciliğini göstermek için AI Studio create sayfasında gösterilen tek bir gerçek/AI-üretilmiş görsel çifti. İlk tasarımda scene-catalog deseniyle birebir aynı (entity + migration + CQRS + SuperAdmin ekranı) kurulmuştu, ama bu görseller **yılda en fazla bir kez** değişiyor — o kadar düşük cadence için tam bir DB-backed katalog + admin ekranı YAGNI'ye aykırıydı (karar: 2026-07-08). Yerine:

- **Depolama** — ayrı, dedike bir public bucket: `kuyumsmart-public` (eu-north-1, `kuyumsmart` prod bucket'ından ayrı). Bucket-level Block Public Access sadece bu bucket için gevşetildi (`BlockPublicAcls=true` kalır — kazara public ACL'e karşı; `BlockPublicPolicy=false`/`RestrictPublicBuckets=false` — bilinçli bucket policy'yi geçirir), bucket policy yalnızca `s3:GetObject`'e izin verir (ListBucket yok — dizin numaralandırma yok). Bu, uygulamanın geri kalanındaki CloudFront-imzalı-URL modelinden **bilinçli bir sapma**: içerik gerçekten hassas değil (her kullanıcıya gösterilen pazarlama görseli), imzalı URL'nin verdiği hiçbir korumaya ihtiyacı yok.
- **Sabit anahtarlar** — `showcase/before.webp`, `showcase/after.webp`. Değişiklik = aynı anahtarlara `aws s3 cp` ile üstüne yazma (örn. `aws s3 cp before.webp s3://kuyumsmart-public/showcase/before.webp --cache-control "public, max-age=3600" --content-type image/webp`), kod/deploy gerekmez. `Cache-Control: public, max-age=3600` (1 saat) — yıllık bir değişiklik bu pencerede yayılır, ekstra CDN invalidation'a gerek yok.
- **Frontend entegrasyonu** ([ai-studio.ts](../src/angular/src/app/features/ai-studio/ai-studio.ts)): `showcaseSample` artık bir API çağrısı değil, iki sabit public URL taşıyan bir `signal` sabiti. PrimeNG `p-imagecompare` (`ImageCompareModule`, `#left`/`#right` şablonları) içinde bir `p-dialog`'da gösterilir. Tarayıcı başına **yalnızca bir kez** otomatik açılır — `ShowcaseSeenFlag` ([showcase-seen-flag.ts](../src/angular/src/app/features/ai-studio/showcase-seen-flag.ts)), `LanguageManager`'daki SSR-güvenli `localStorage` desenini izler. Kapatıldıktan sonra bir daha kendiliğinden açılmaz, ama header'daki kalıcı bir buton her zaman yeniden açabilir.
- **Kapsam dışı bırakılanlar** — çoklu çift/karusel, SuperAdmin yönetim ekranı, yarım-çift validasyonu (görselleri kim yüklüyorsa ikisini de yükleme sorumluluğu onda). İleride ihtiyaç doğarsa (sık değişen/çok çiftli bir vitrin) §5.6/§5.7'deki scene-catalog deseni yeniden kullanılabilir — bu bilinçli bir "şimdilik basit" kararı, mimari bir sınırlama değil.

---

## 6. Kütüphane, Export, Favori & Ürüne Bağlama

Endpoint'ler `/api/ai-studio` altında ([AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs)), grup `SecurityExtensions.CanManageStorePolicy` (TenantAdmin **+** StockOfficer; StockOfficer yalnızca `link`'te kendi mağazasına kısıtlı):

| Method | Route                              | İş                                                                                                       |
| ------ | ----------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| POST   | `jobs`                              | Render işi kuyruğa al (multipart `file` + query skalerleri; §4) — `[FromForm]` → `.DisableAntiforgery()` |
| POST   | `jobs/from-product`                 | Ürün yolundan render kuyruğa al (JSON `CreateAiStudioJobFromProductRequest`): kaynak = `ProductImage`'ın `_source.webp` varyantı, sunucu tarafında kopyalanır (yeniden yükleme yok); `JewelryType` boşsa kategoriden `JewelryTypeResolver` ile otomatik; StockOfficer kendi mağazasına kısıtlı |
| POST   | `jobs/edit`                         | **Iterate-edit ("Düzenle")** kuyruğa al (JSON `CreateAiStudioEditJobCommand { sourceAssetId, instruction }`): bitmiş bir kütüphane görseline TEK talimat uygulanır → tek varyasyon. Kanal/tür/sahne kaynak asset'ten **miras** (oran değişemez); ücret = o kanalın 1 varyasyonu (Social 1 / Premium 2). Kaynak S3'te kopyalanmaz — job'un `SourceImageKey`'i doğrudan asset'in anahtarını gösterir |
| POST   | `jobs/upscale`                      | **Print/4K ("4K Baskı")** kuyruğa al (JSON `CreateAiStudioUpscaleJobCommand { sourceAssetId }`): bitmiş bir kütüphane görseli AYNEN piksel büyütülür — asla yeniden üretim. Sabit **1 kredi** (`AiStudioChannels.UpscaleCreditCost`); upscale'in upscale'i 409 `AlreadyUpscaled`; kaynak S3'te kopyalanmaz |
| GET    | `channels`                          | Yayın kanalı kataloğu (oran/tier/kredi) — `AiStudioChannelDto`                                           |
| GET    | `assets/{id}`                       | Tek asset özeti (`AiStudioAssetDto`: imzalı URL + `Channel`) — edit sayfa modunun yenilemede kendini yeniden kurması için (`?editFrom=` yalnız id taşır)  |
| GET    | `jobs/{id}`                         | İş durumu + varyasyon URL'leri (`AiStudioJobDto`; asset'ler `Id` de taşır → tek-tık bağla; `VariationCount` da döner — FE `assets.length < variationCount` ile kısmi başarıyı gösterir) |
| GET    | `library` (paged)                   | Tenant'ın varyasyon kütüphanesi (`AiStudioLibraryItemDto`; `favoritesOnly` filtresi)                     |
| GET    | `assets/{id}/download?format=`      | Varyasyonu (opsiyonel resize) indir — **0 kredi**                                                        |
| DELETE | `assets/{id}`                       | Kütüphaneden sil                                                                                          |
| PUT    | `assets/{id}/favorite?isFavorite=`  | Favori işaretle/kaldır (idempotent; no-op guard) — `SetAiStudioAssetFavoriteCommand`                     |
| POST   | `assets/{id}/link?productId=&replaceProductImageId=` | Varyasyonu ürünün galerisine kopyala — **0 kredi**. Varsayılan ekleme (galeri doluysa 409); opsiyonel `replaceProductImageId` = **"değiştir" akışı**: yeni görsel seçilen galeri görselinin slotunu (aynı `DisplayOrder`) devralır, eski satır aynı SaveChanges'te silinir, eski S3 objeleri commit SONRASI best-effort temizlenir (pointer-swap-before-delete). Sistem asla kendiliğinden silmez — hangi fotoğrafın yerini vereceğini her zaman kullanıcı seçer |

**Export formatları** — `AiStudioExportFormat`: `Original`, `Web2048`, `Web1024`, `Social1080`, `Preview512`, `Thumbnail256` (6 boyut, resize 0 kredi).

**Favori** — `AiStudioAsset.IsFavorite` + `PUT favorite` (hedef-durum, toggle değil → retry/sıra-bağımsız güvenli) + `GetAiStudioLibraryQuery.FavoritesOnly` (`.WhereIf`). Kütüphane cache'lenmediği için invalidation yok.

**Recipe-reuse ("bu tarzda üret")** — kütüphanedeki bir görselin tarzını yeni ürüne uygulama. Kullanıcı tetikler: library item → `recipeFrom` query + thumb state ile create sayfasına gider; create `SourceRecipeAssetId` geçer; backend sahneyi kaynaktan türetir, composer görünümü sabitler (§4, §5.5). Ekstra endpoint yok — mevcut `jobs` create akışını kullanır.

**Ürün yolu ("üründen üret", Faz 4 ②)** — ürün detayındaki ✨ butonu create sayfasını `?productId=` ile açar (query param → yenilemede hayatta kalır). Ürün modunda: dropzone yerine ürünün galeri fotoğraflarından **kaynak seçici** (arka uç `_source.webp`'yi kopyalar — istemci hiçbir bayt yüklemez); tür ipucu boş bırakılırsa kategoriden otomatik (`JewelryTypeResolver`); biten her varyasyon kartında **"Ürüne ekle"** (tek tık, hedef belli — 0 kredi). Galeri doluysa (5/5) **"değiştir" seçici** açılır: kullanıcı 5 fotoğraftan birini seçer (kapak rozeti görünür), onaylar → yeni görsel o slotu devralır. FE sayacı eskimişse arka ucun 409'u yakalanıp aynı seçiciye düşülür. Komut düzeyinde tek kaynak: `CreateAiStudioJobCommand` iki kaynak modunu taşır (`Source` stream **veya** `SourceProductImageId`), gate/kredi/persist akışı birebir aynıdır.

**Iterate-edit ("Düzenle", Faz 4 ③)** — bitmiş bir görsele **tek küçük değişiklik** ("çiçeği kaldır"), 1 varyasyon ücretine. Giriş iki yerden: kütüphane kartındaki kalem butonu ve create sayfasındaki sonuç kartlarının hover'ı — ikisi de create sayfasını `?editFrom={assetId}` ile açar (yenilemede `GET assets/{id}` ile kendini yeniden kurar; `?productId=` ile **birleşir**, düzenlenen sonuç "Ürüne ekle"sini korur). Edit modunda sol panel TEK talimat kutusuna iner: kanal/oran/tür/ücret kaynak görselden miras, sahne-ışık-varyasyon seçicileri görünmez. Arka uçta ayrı tablo yok — `AiStudioJob.Kind=Edit` + `SourceAssetId` + `EditInstruction` (migration `AiStudioIterateEdit`); runner edit dalında **arka plan kaldırma atlanır** (girdi zaten bitmiş bir render — sahneyi korumak işin kendisi), prompt `ISceneComposer.ComposeEdit` ile kurulur (güçlü fiil + "tek değişiklik" kapsam kilidi + kimlik kilidi + kısa kapanış), kaynak asset'in `Role`/`RecipeJson`/`SceneKeySnapshot`'ı düzenlenmiş varyasyona aynen geçer → "bu tarzda üret" düzenlenmiş görselden de çalışır. **Temiz-baştan deseni UX'e gömülü** (Google'ın drift çaresi): her düzenleme = somut bir görsel + TEK talimat; zincirleme değişiklik yeni sonucun üzerinden yeni bir edit job'dur, talimatlar asla birikmez.

**Print/4K ("4K Baskı", Faz 5 ②)** — beğenilen bir görselin **piksel piksel** baskı kalitesine büyütülmesi (katalog/afiş/vitrin); kural: **asla 4K'da yeniden üretme** — generative re-render onaylı görseli değiştirebilir, piksel upscale birebir korur (playbook §6). Giriş iki yerden: kütüphane kartındaki `pi-expand` butonu (kart üstünde spinner, iş bitince galeri yenilenir + toast; 4K master kartlarda buton gizli, yerine **"4K" rozeti**) ve create sayfasındaki sonuç kartlarının hover'ındaki "4K" butonu (tuval tek iskeletle yeniden başlar, sonuç normal kart gibi gelir — ürün modundaysa "Ürüne ekle" korunur). Tek tık 1 kredi çektiğinden ikisi de `ConfirmDialogHelper.confirmAction` onayından geçer. Arka uçta ayrı tablo yok — `AiStudioJob.Kind=Upscale` + `SourceAssetId` (edit'in kolonları paylaşılır, **migration gerekmedi**); model `AiStudio:FalAi:UpscaleModelId` (default `fal-ai/seedvr/upscale/image`, ≈$0.001/MP → 4K ≈ 1-2¢), hedef `UpscaleTargetLongEdge` (default 4096 px ≈ 300 DPI'da ~34 cm). Kütüphane DTO'su `IsUpscale` bayrağı taşır (rozet + buton gizleme).

**Create sayfası — galeri-öncelikli düzen (kullanıcı kararı, 2026-07-03)** ([ai-studio.ts](../src/angular/src/app/features/ai-studio/ai-studio.ts)): eski sol-panel/sağ-tuval "form" düzeni, rakip-standart desenle (Pebblely/CreatorKit: tema galerisi ekranın kendisidir) baştan yazıldı. Üç bölge: **üst şerit** (kaynak fotoğraf + ürün tipi chip'leri — Otomatik default · format · adet + çeşitlilik), **merkez sahne** (büyük kapaklı sahne galerisi — `SceneCategory` sekmeleri Tümü/Stüdyo&Renk/Premium/Doğal/Bağlam/Sezonluk, kapak üstünde isim, açıklama tooltip'te; seçili karonun altında ad + tek satır açıklama (ışık chip'leri katalog v2'de kalktı)) ve **yapışkan alt eylem çubuğu** (görsel türü chip'leri — "Otomatik" default; SelectButton null seçemediği için 'Auto' sentineli `setRole` ile null'a eşlenir — · her zaman görünür serbest metin · maliyet + Üret). İş yaşarken merkez sahne sonuçlara döner: kanal-oranlı iskelet kartlar → **rol rozetli** sonuç kartları (`AiStudioAssetDto.Role` — görsel türü rozeti kütüphaneyle aynı `aiStudio.role.*` adlarını kullanır; tek görsellik setler ortalanmış büyük kart alır, `resultGridClass`). Jargon insancalaştırıldı (ikinci tur, 2026-07-03 — "kare/Karışım" ailesi de anlaşılmadı): "Kare amacı"→**Görsel türü** (Otomatik/Kapak görseli/Yakın plan/Tepeden/Editoryal + seçime göre tek satır ipucu — katalog v2: Gerçek boyut kalktı, Tepeden geldi), "Keşfet/Tutarlı"→**Her biri farklı/Tek stil** (etiket ekseni "Çeşitlilik" — Pebblely'nin varied/similar deseninin karşılığı); ışık seçici katalog v2 ile tamamen söküldü (composer karodan çekiyor). Başlıktaki **"?" butonu** rehber drawer'ını açar ([ai-studio-guide](../src/angular/src/app/features/ai-studio/ai-studio-guide/ai-studio-guide.ts)): nasıl çalışır (3 adım) · **iyi kaynak fotoğrafı çekimi** (A/B-1 dersi — kaliteyi en çok girdi belirler; yakın çekimin ürünü büyük göstermediği notuyla) · görsel türleri · çeşitlilik · krediler (iade mekaniği anlatılmaz — "kredi yalnızca eline geçen görseller için harcanır" yeter); onboarding turu bilinçli reddedildi (bölen, atlanan, bakım yükü). Edit modu ortalanmış tek talimat kartına iner; reproduce modunda galeri gizlenir (tarz sabit — davet kartı).

**Frontend** ([library/ai-studio-library.ts](../src/angular/src/app/features/ai-studio/library/ai-studio-library.ts)): paged galeri, per-item indirme menüsü (6 boyut), sil (`ConfirmDialogHelper`), ürüne bağla (autocomplete dialog), favori yıldız overlay'i (optimistic — TableState'in per-item patch'i olmadığı için `favoriteOverrides` Map signal'i) + "favoriler" filtre butonu, "bu tarzda üret" + "Düzenle" + "4K" butonları (ilk ikisi router.navigate → create; 4K yerinde kuyruklar ve `getJob` polling'iyle izler — store'la aynı kadans/retry sözleşmesi). İndirme `HttpClient` blob ile yapılır (auth cookie taşınsın diye; NSwag binary taşıyamıyor), sonra tarayıcıda kaydet.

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

**Konfig** — `AiStudioOptions` ([dosya](../src/backend/Infrastructure/Services/AiStudio/AiStudioOptions.cs)): `Provider`, `FalAi.{BaseUrl, ApiKey, SocialModelId, PremiumModelId, BackgroundRemovalModelId, PollIntervalSeconds, PollTimeoutSeconds, SafetyTolerance}`. Edit modeli **tier başına** seçilir (`ModelForTier` → Social/Premium) — gizli global default yoktur, model tamamen config'ten gelir. **`ApiKey` secret'tir** — `src/backend/.env` dosyasında `AiStudio__FalAi__ApiKey` olarak tutulur (DotNetEnv ile yüklenir, git-ignored; prod'da gerçek env değişkeni override eder). Asla appsettings'e yazılmaz, asla commit edilmez.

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
- **Cache:** `CacheTags.cs`'te `CreditWallet`, `CreditPackages`, `AiStudioScenes` (sahne kataloğu, dil-bazlı partition + imzalı thumbnail URL'i nedeniyle UTC gece-yarısına bağlı TTL). Consume/purchase/refund/sahne CRUD → ilgili tag invalidate. Tenant-scoped query'ler `t:{tenantId}:{key}` prefix alır.
- **Lokalizasyon:** Hata kodları + statik UI etiketleri 6 dosyada (`AppTranslations.{tr,en,de}.json` + `i18n/{tr-TR,en-US,de-DE}.json`). Sahne adları/açıklamaları backend'de `AiStudio.Scene.{key}.*` anahtarlarıyla lokalize edilir (DB değeri İngilizce fallback); ışık etiketleri katalog v2'de kalktı (kullanıcıya sorulmuyor).
- **Frontend routing/menü:** `app.routes.ts` → `/ai-studio` lazy `aiStudioRoutes` (root = create, `/library`). `menu-items.ts` → `nav.aiStudio` girişi.

---

## 10. Veritabanı

`IApplicationDbContext` DbSet'leri: `CreditPackages`, `CreditLots`, `CreditTransactions`, `AiStudioJobs`, `AiStudioAssets`, `SceneFamilies`. Konfigürasyonlar [Data/Configurations/](../src/backend/Infrastructure/Data/Configurations/) altında; seeder'lar (`CreditPackageSeeder`, `SceneFamilySeeder`) `DatabaseSeeder`'da kayıtlı. Migration'lar [Data/Migrations/](../src/backend/Infrastructure/Data/Migrations/) altında — `SceneFamilyCatalog` migration'ı eski `AiStudioPresets` tablosunu düşürür, `SceneFamilies`'i kurar ve preset-dönemi job/asset satırlarını siler (ürün hiç production'a çıkmadı; kredi defteri dokunulmaz). **`SceneCatalogV2`** (2026-07-06) job'daki `LightMode` kolonunu düşürür ve emekli `Role=Scale` verisini `Main`'e taşır. **`SceneContentPlacementPool`** (2026-07-09) `SceneFamilies`'e opsiyonel `PlacementPool` JSON kolonunu ekler (§5.1). `SceneFamilySeeder` bu geçişte `SyncExistingContent=true` ile mevcut karoların içeriğini koddan senkronlar — v2 yayınlandığında bayrak false'a çevrilir (insert-only'ye dönüş; SuperAdmin düzenlemeleri o günden sonra ezilmez).

> **Kanal modeli (`AiStudioChannels`) bir tablo değildir** — kod-içi static bir reçete tablosudur (oran/tier/kredi). Job/asset'te yalnızca `Channel` enum'u (int) saklanır.

> **Hangfire tabloları EF migration'a dahil değildir.** Hangfire kendi `[HangFire]` şemasını uygulama DB'sinde ilk açılışta otomatik kurar (`PrepareSchemaIfNecessary`). DDL izni gerektirir (prod'da DB sahibi siz olduğunuz için sorun yok).

---

## 11. Konfigürasyon Referansı

```jsonc
// appsettings.json (commit edilebilir, secret YOK)
"AiStudio": {
  "Provider": "Stub",                 // veya "FalAi"
  "FalAi": {
    "BaseUrl": "https://queue.fal.run",
    "SocialModelId": "fal-ai/nano-banana-2/edit",   // ≤1080px tier
    "PremiumModelId": "fal-ai/nano-banana-2/edit",  // 2K tier
    "BackgroundRemovalModelId": "fal-ai/birefnet/v2",
    "PollIntervalSeconds": 2,
    "PollTimeoutSeconds": 180,
    "SafetyTolerance": "4",      // kod default'u; fal'ın kendi default'una hizalı ("1" en katı – "6" en serbest)
    "SkipBackgroundRemoval": false // A/B-1 anahtarı: true = BiRefNet atlanır, kaynak PNG-normalize edilip direkt edit modele gider
    // ApiKey BURADA DEĞİL → src/backend/.env (AiStudio__FalAi__ApiKey)
  }
},
"aws": { "S3": { "AiStudioKeyPrefix": "ai-studio" } }
```

**Hangfire:** Ayrı konfig gerektirmez — uygulama bağlantısını (`ProdConnection` prod / `TestConnection` diğer) paylaşır, `[HangFire]` şemasını otomatik kurar. Dashboard sabit `/hangfire` yolunda (SuperAdmin). Worker sayısı varsayılan (`Environment.ProcessorCount * 5`).

**Secret'lar / sağlayıcı seçimi:** `Provider` ve `ApiKey`, dev'de `src/backend/.env` (gitignore'da), prod'da environment değişkeni ile verilir (`__` = nested):

```ini
AiStudio__Provider=FalAi        # gerçek fal.ai (ÜCRETLİ) — Stub'a dönmek için "Stub"
AiStudio__FalAi__ApiKey=<fal-key>
```

`ApiKey` **asla** `appsettings.json`'a yazılmaz. `Provider=FalAi` iken key yoksa uygulama açılışta hata verir.

---

## 12. Kapsam Dışı Kararlar

Bilerek yapılmayan, sonraki bir ihtiyaç ortaya çıkana kadar gerekmeyen tasarım kararları. Bunlar bekleyen iş değildir.

- **Otomatik ödeme gateway'i yoktur ve olmayacaktır** (ürün kararı). Kredi satın alma manuel/elden tahsilattır: SuperAdmin subscription-view ekranından kaydeder → tek `Payment` satırı (`Purpose = CreditPurchase`, `Amount = package.Price`, abonelik ödemeleriyle simetrik `PaymentMethod` [`Manual`/`BankTransfer`/`CreditCard`] + opsiyonel `TransactionReference`) + ona bağlı `CreditLot` (`PaymentId`) + `Purchase` kredi-ledger kaydı. Üçü tek transaction'da yazılır (`BeginTransactionAsync` → all-or-nothing; yarıda çökme parasız kredi / kredisiz para bırakmaz). **Idempotency:** `TransactionReference` verilirse `Payments(TenantId, TransactionReference)` filtered unique index + ön-kontrol çift tahsilatı engeller (`Credit.Purchase.DuplicateReference` / 409). Para tek `Payment` defterinde (abonelik ödemeleriyle aynı tablo); `SubscriptionPeriodId` null olduğu için abonelik ödeme geçmişine sızmaz.
- **Çökme sonrası auto-resume yoktur** (tasarım tercihi). Worker render ortasında çökerse iş baştan devam ettirilmez; re-entrancy guard onu `AiStudio.Render.Interrupted` ile temiz kapatır ve çekilen krediyi iade eder, tenant yeniden oluşturur. Kredi güvenliği, parça-state'ten resume karmaşıklığına tercih edilmiştir.
- **Kalıcı orphan-sweep background job yoktur** (bilinçli — accept + observe). Hata yolu nesneleri kaynakta siler (`DeleteJobAssetsAsync`, best-effort); geriye yalnızca delete'in kendisi de başarısız olursa nadir, sadece-maliyet bir artık kalır. Bu artıklar aktif kurtarılmaz; tüm best-effort silmeler `IObjectStorage.DeleteManyAsync` choke-point'inden geçer ve orada `StorageDeletionsFailed` OpenTelemetry sayacı ile gözlenir/alert edilir. Periyodik reconciliation gerçek artık birikimi kanıtlanırsa — tercihen tüm modüller için tek bir iş olarak — eklenir.
- **Yazı bindirme (text overlay) — bilinçli olarak ertelenmiştir.** Temiz, kanal-boyutlu, export-hazır görsel zaten asıl çıktıdır; metin yerleşimini Canva/Photoroom zaten iyi yapar ve kötü bir overlay markayı görselden daha çok yıpratır. Yapılırsa **akıllı-şablon** yöntemiyle yapılır, serbest sürükle-bırak editör değil: (1) export anında ImageSharp ile render — non-destructive, 0 kredi, temiz master saklı, üretimden bağımsız; (2) overlap'a karşı alt/üst kenar bandı + gradient scrim, ürün merkezde kalır, band kenarda; (3) 2-3 küratörlü font (gömülü), boyut otomatik banda sığar; (4) preset renk + scrim'e göre otomatik kontrast; (5) birkaç akıllı şablon (alt marka şeridi, üst köşe indirim rozeti). İçerik kapsamı (marka / fiyat-indirim / serbest metin) yapım anında netleştirilir.
- **Görsel-referans + model A/B ertelenmiştir; recipe-reuse ("bu tarzda üret") mevcuttur.** Recipe-reuse: beğenilen kütüphane görselinin `RecipeJson`'ı (sahne/ışık/zemin/palet) yeni ürüne uygulanır — `SceneBrief.Reproduce` ile composer bu boyutları sabitler, rol/çerçevelemeyi çeşitlendirir; sahne kaynaktan türetilir; tek görsel girdi. Ertelenenler: (a) **görsel-referans** — referans görseli provider'a 2. `image_urls` olarak geçirip sahne/ışık/palet'i ondan almak (ürün kimliğini almadan); çoklu-görsel modeli gerektirir. (b) **model A/B** — Social tier için ucuz model ↔ nano-banana-2 karşılaştırması; config `SocialModelId`/`PremiumModelId` zaten per-tier sürülebilir, A/B ölçümü ileride.
- **Çoklu-ürün kompozisyonu bilinçli olarak ertelenmiştir.** N ürün yüklenir → her biri arka plan silinir → hepsi çok-görsel modele → "bu parçaları [sahne karosu] sahnesinde şık kompoze et, her birinin kimliğini koru". Provider seam (`GenerateVariationsAsync` `IReadOnlyList<Stream>` alır) zaten hazır → ileride sıfır-rework eklenir. Ertelenme gerekçesi: özelliğin tüm değeri modelin N farklı parçayı her birinin kimliğini koruyarak güvenilir kompoze edip edemediğine bağlı — bu yalnızca gerçek render'larla doğrulanır; tam multi-upload UX'i önce kurmak, kimlikler birbirine karışırsa boşa iş olur. nano-banana-2 (Premium) çok-görsel destekli; Social tier modeli A/B'ye bağlı.
- **Fallback edit modeli (MAI) — bilinçli olarak YOK (kullanıcı kararı, 2026-07-02).** Plan Faz 2'de "pasif fallback iskeleti" vardı; YAGNI gerekçesiyle iptal edildi: (a) "kesin red" sınıfının gerçek sıklığını gösteren üretim verisi yok — loglar (`AiStudio.Provider.Rejected`) önce bunu göstersin; (b) moderation'a takılan prompt büyük ihtimalle fallback modelde de takılır; (c) geri eklemek ucuz (~30 dk), çünkü zor kısım — "red = fatura yok" sınıflandırması — retry(1) için zaten kodda. Nano-banana kesintisinde job'lar temiz fail olur + tam iade çalışır.
- **fal webhook'u yoktur — iki bacakta da polling (kullanıcı onaylı karar, 2026-07-02).** Backend→fal: kuyruk polling (submit/poll/download); FE→backend: 2 sn'lik durum polling'i. Webhook dışa açık endpoint + imza doğrulaması ister ve kaybolabilir — ciddi sistemler webhook'un arkasına yine reconciliation polling koyar, yani webhook polling'i silmez, parça ekler. Mevcut ölçekte 2 sn polling'in kullanıcıya ve sunucuya yükü hissedilmez. Eşik: dakikada onlarca eşzamanlı render'a ulaşılırsa webhook (fal) + SSE push (FE — altyapı `SSE-SCALING.md`'de hazır) değerlendirilir.
- **Cutout cache yoktur (kullanıcı onaylı YAGNI, 2026-07-02).** BiRefNet kuruşluk ve saniyelik; içerik-hash'li S3 cache'i karşılığında obje ömrü yönetimi taşıyacaktı. Telemetri "aynı kaynak sürekli yeniden kesiliyor ve bekleme hissediliyor" derse geri gelir.
- **Faz 5 ① kimlik QA / ③ A/B-2 / ④ style-lock — kanıt-bekliyor rafta (kullanıcı kararı, 2026-07-02).** Faz 5'ten yalnız ② Print/4K yapıldı. ① otomatik kimlik hakemi (VLM karşılaştırma → FidelityWarning + ücretsiz re-render) ertelendi: hakem de hata yapan bir modeldir (özellikle pavé taş sayımı zayıf — yanlış alarm güveni sapmanın kendisinden çok yıpratır), yeni composer'ın gerçek sapma oranı henüz ölçülmedi, ve mevcut ölçekte kalite kontrol zaten kullanıcının gözü. **Geri gelme şartı:** "ürünü bozmuş" görseller düzenli çıkarsa, ya da sistem başka mağazalara açılmadan önce — o gün ilk adım tam otomatik hakem değil, karta manuel "ürün bozulmuş → ücretsiz yeniden üret" butonudur. ③ A/B-2 (nano-banana vs Seedream) motoru değiştirmek için somut sebep doğunca koşulur (~$1-2, yarım gün); ④ marka style-lock çok kiracılı ölçekte satılır — ikisi de iptal değil, tetikleyici-bekliyor.
- **Create sayfası galeri-öncelikli düzene taşındı (kullanıcı kararı, 2026-07-03).** Faz 4 ①'in sol-panel/sağ-tuval düzeni kullanıcı tarafından reddedildi ("form gibi okunuyor; sahne galerisi ekranın kalbi olmalı — rakipler gibi"). Yeni düzen §6'da. Beraberinde: `SceneCategory` galeri-sekme ekseni (yalnız görünüm — composer okumaz, nested grup dönüşü değil), jargon insancalaştırma, ürün tipi dropdown→chip, sonuç kartlarına rol rozeti (`AiStudioAssetDto.Role`), "?" rehber drawer'ı (onboarding turu bilinçli reddedildi). Görsel türü seçicisi TARTIŞILDI ve kaldırılmadı — "1 görsel + yakın plan isterim" senaryosu gerçek; çözüm silmek değil insanca adlandırmaktı. **İnsancalaştırmanın ikinci turu (2026-07-03, kullanıcı geri bildirimi):** ilk turun "kare/Karışım/Farklı fikirler-Uyumlu seri" sözlüğü de anlaşılmadı → "görsel" ailesine geçildi: **Görsel türü / Otomatik / Kapak görseli** ve çeşitlilik ekseni **Her biri farklı / Tek stil** (rakip karşılığı: Pebblely'nin varied/similar toggle'ı); rehber gövde metni `text-sm`→`text-base` büyütüldü, kredi metninden iade mekaniği çıkarıldı (başarısızlık fikrini daha ilk kullanımda öne çıkarıyordu), kaynak-fotoğraf ipucuna "yakın çekim ürünü büyük göstermez" güvencesi eklendi (composer zaten `true real-world size` talimatı gönderir — `TemplateSceneComposer.cs`). Ürün tipinde sıradaki adım (kullanıcıyla konuşuldu, henüz yapılmadı): upload'da ucuz görüntü-sınıflandırma ile otomatik ön-seçim, düşük güvende Unknown'a düşer, chip düzeltilebilir kalır. Bunun için Faz 1'de konmuş `Classification` config iskeleti **YAGNI ile silindi (kullanıcı kararı, 2026-07-05)** — hiçbir kod okumuyordu, "açınca bir şey oluyormuş gibi duran" ölü bir anahtar options sınıfını gerçek VLM çağrısıyla aynı değişiklikte eklemekten daha pahalıydı.
- **"Kalanları tekrar dene" butonu KALDIRILDI (kullanıcı kararı, 2026-07-03).** Buton kısmi başarıda eksik adetle aynı ayarlı YENİ bir job açıyordu; ama composer rol dağıtımına her job'da baştan başlar (`TemplateSceneComposer` — `roleOrder[i % n]`, `i=0`'dan), yani görsel türü "Otomatik"ken retry eksik türü değil listenin İLK türünü üretiyordu (örn. Editoryal eksikken ikinci bir Kapak). Kullanıcının baştaki itirazı ("nadir bir durum için neden karmaşıklık?") haklı çıktı — düzeltme yönü de aynı ilkeyle seçildi: butonu akıllandırmak (backend'e "üretilen roller" taşımak) %2-4'lük bir durum için yeni karmaşıklık olurdu; onun yerine buton silindi, kısmi teslim + patlayan varyasyonun otomatik iadesi (para mekaniği doğruydu) aynen kaldı, uyarı mesajı manuel doğru yolu tarif eder oldu ("adet 1 + görsel türünü seç + Üret" — bu yol pinnedRole ile her zaman doğru türü üretir). Gerçek sıklık artık ölçülür: `LogPartialSuccess` tek satırlık sayılabilir Warning'e kanal + patlayan hata kodları eklendi (Grafana'dan "kaç kez, nerede, neden" süzülür).
- **Sağlayıcı girdileri URL-tabanlı yapıldı + fal anahtarı istek-başına (kullanıcı kararı, 2026-07-05).** Eski seam her girdiyi `Stream` alıyordu; edit ve upscale bu yüzden S3'te zaten duran görseli sunucuya indirip base64 (+%33) olarak fal'a geri yüklüyordu — kullanıcının izlediği işlere görsel başına ~1-3 MB gereksiz transfer. Yeni seam `ProviderImageInput` (kapalı union): S3'teki nesne → `Url` (fal kendisi çeker), yalnız bellekte doğan cutout → `InMemory` (base64 tek kaçınılmaz durum); `UpscaleAsync` artık URL alır ve boyutu **ranged GET ile sadece başlık baytlarından** okur (Width/Height kolonu + migration bilinçli reddedildi — YAGNI). Bu iş sırasında gizli bir hata da çıktı: fal API anahtarı `DefaultRequestHeaders`'daydı, yani istemcinin S3 presigned URL indirmelerine de gidiyordu — S3 query-imzası + `Authorization` başlığını birlikte reddeder (`SkipBackgroundRemoval` A/B yolu bu yüzden sessizce 400'dü) ve anahtar fal-dışı host'lara sızıyordu; anahtar artık yalnız kuyruk isteklerine istek-başına ekleniyor.
- **Sahne Kataloğu v2 — kart sözleşmesi (kullanıcı süreci: araştırma → veto → kod; 2026-07-06).** Üç turlu kanıt taraması (15+ rehber, 2 rakip envanteri, 25 gerçek karenin gözle incelenmesi + Hogan/Cartier "güzellik kanıtı") sonrası karo İÇİ içerik sıfırdan yazıldı: poz havuzları tip başına 4→4-6 GERÇEK kompozisyona çıktı (yüzükte yatık/yaslı/profil/tepeden geldi — eski havuzun 4 satırından 3'ü aynı dik pozdu), sahne kartları karo başına 3-8 (toplam 109; her kart ≤3 seçkin unsur + bir derinlik ipucu, ürün pozuna karışmaz), gift-box'ın "opened" dayatması kanıtla çürüyüp nötrleşti (kapalı-kutu-kaide dahil 7 kart). Kullanıcı vetosu: "kapaktan sızan ışık" kartı fantastik-risk nedeniyle çizildi. Çekiliş altın-oran adımlı yapıldı (4'lü set havuzun dört ayrı bölgesinden çeker). Kanıt/karar dosyaları: `docs/superpowers/specs/2026-07-05-scene-catalog-v2-design.md`, `2026-07-06-scene-catalog-v2-evidence.md`, `2026-07-06-scene-catalog-v2-cards-draft.md`.
- **Işık seçici kullanıcıdan kaldırıldı (kullanıcı kararı, 2026-07-06).** 12 rakip aracın hiçbiri kullanıcıya ışık sormuyor; kuyumcuya "softbox mı rim mi" sorusu değer değil karar yorgunluğu katıyordu. Işık artık karonun `CompatibleLightModes` listesinden çekilişin 4. kutusu (Explore'da varyasyon başına değişebilir); recipe cümleyi aynen pinlediği için reproduce bozulmadı. İç mekanizma (enum, karo listeleri, `LightClause`) yerinde — seçiciyi geri koymak ~1 günlük iş; o güne kadarki supap serbest metin ("gün batımı ışığında").
- **Scale kadrajı emekli, TopDown geldi (2026-07-06).** Scale, Main'in %90 kopyasıydı ve "gerçek boyut" güvencesi zaten her prompt'ta cümle olarak vardı; hiçbir kaynak "ölçek karesi" diye ayrı bir ürün karesi tanımlamıyor. Tepeden (flat-lay) ise kanıtla ayrı bir kompozisyon TÜRÜ (adanmış rehberler; 25 karenin 5'i) — Hogan'ın "düz-cansız seriliş lüksü ucuzlatır" uyarısıyla rol cümlesi boyut dayatır. Enum disiplini: 2 değeri asla yeniden kullanılmaz; eski veri migration'la Main'e taşındı (geri ayrıştırılamaz — kabul edilmiş bedel).
- **Guard güçlendirmeleri (2026-07-06, harici değerlendirmeden alınan düzeltmelerle).** Kimlik kilidine poz-sadakati cümlesi eklendi (prompt BAŞINDA: "istenen sunum ürünü yeniden çizmeden kurulamıyorsa kaynak açıyı koru") + EndGuard'a evrensel prop kuralı ("prop'lar ikincil; ürünün silüetini asla örtmez/kesmez" — dokunma yasağı DEĞİL, drape/kutu-üstü pozlar temas gerektirir). Poz-değişimli karelerin kimlik bozulması planlı direkt-edit vs cutout A/B'sinde ayrıca izlenecek; sonuç kötüyse poz havuzu kaynak-poz-korur moduna daraltılır.
- **Asset silme soft-delete oldu (kullanıcı talimatı, 2026-07-06).** Eski davranış hem satırı hem S3 nesnesini kalıcı siliyordu — kredi ödenmiş bir görsel için telafisizdi ve "beğenilmedi" kanıtını tarihten siliyordu. `AiStudioAsset` artık `FullAuditableEntity`; `Remove` çağrısını SoftDeleteInterceptor işaretlemeye çevirir, S3 baytları geri-getirme için korunur (`SoftDeleteAiStudioAssets` migration'ı). Kütüphane/link/export global filtreyle sileneni görmez; çöp-kutusu/geri-al ekranı ileriye bırakıldı.
- **Beğeni analitiği: append-only olay defteri + SuperAdmin istatistik ekranı (2026-07-06).** Her varyasyonun doğumu (`Produced`) ve kuyumcunun her eylemi (favori/ürüne bağlama/indirme/4K/edit/reproduce/silme) `AiStudioAssetEvents` tablosuna, görselin doğum künyesinin (sahne/poz/kart/palet/ışık/kadraj/kanal/tip) kopyasıyla yazılır — analitik, asset satırının ömründen bağımsızdır ve her çapraz kesit ("yatık poz yüzükte %X") sorgulanabilir. Yazım deseni: komutlar `AiStudioAssetEventOccurred` (MediatR notification, `SubscriptionStatusChangedEvent` deseni) yayınlar; tek dinleyici (`RecordAiStudioAssetEvent`) yazar; `AiStudioAssetEventNotifier` best-effort'tür — analitik iş akışını asla bozamaz. İndirme sinyali bilinçli olarak QUERY handler'ında yazılır (tek gözlem noktası). Ekran: `/platform/ai-studio-stats` (SuperAdmin; sahne-önce, poz merceği tip seçtirir, n<30 satırlar "veri az" rozetiyle). `GetAiStudioLikeStatsQuery` üç basit gruplu sorguyu bellekte birleştirir.
- **Hoş geldin + hediye kredileri; lansman fiyatı B (kullanıcı kararları, 2026-07-06).** (a) Yeni tenant kaydında config-güdümlü promo lot (`AiStudio:WelcomeCredit`, default 150 kredi/30 gün, `PromoGrant` + `welcome:{lot}` referansı — RegisterUserCommand transaction'ı içinde). (b) SuperAdmin elle hediye: `POST api/ai-studio/credits/grants` (`GrantAiStudioCreditsCommand`; para kaydı YOK — PromoGrant defter satırı denetim izidir) + abonelik görünümündeki kredi cüzdanına "Hediye Ver" formu. Kupon KODU sistemi bilinçli YAGNI (pazarlama ihtiyacı doğarsa). (c) Paket seeder varsayılanları B seviyesine çekildi: Starter 100/$25 · Plus 300/$69 · Pro 800/$159 (~$0.20-0.25/kredi — Pebblely bandının 2-3 katı, kuyum-özel konumla; rakip taraması 2026-07-06); lansman "+%50 kredi" kampanyası kod değil SuperAdmin operasyonudur, mevcut dev DB paketleri elle güncellenir.
- **Çıktı-kalitesi değerlendirme döngüsü — future.** "Dünyanın en iyi jewelry AI görsel üreticisi" hedefi yalnızca gerçek render kalitesi ölçülürse kanıtlanabilir; pipeline'ın yeşil olması yeterli değil. İleride: (a) kuyumcu geri-bildirim sinyali (favori/indir/ürüne-bağla zaten proxy metrik — bunları kalite skoruna bağla), (b) sahne/kanal/model başına kazanan-varyasyon istatistiği (asset provenance: `SceneKeySnapshot`/`Channel`/`Tier`/`ModelId` zaten kayıtlı), (c) model A/B'yi (yukarıda) bu metrikle sürmek. Önce sinyal toplanır, sonra composer/model kararları veriyle ayarlanır — tahminle değil.

### Playbook standardına göre açık boşluklar & yol haritası

[AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md) **v2** (§5 yaratıcı standart) hedefi tanımlar; Faz 1-3 ile composer + katalog o standarda taşındı. Fazlar gold-standard plana bağlıdır:

| Faz | İş | Playbook | Durum |
| --- | --- | --- | --- |
| **0 — Doküman** | Playbook v2 (kanıt tabanı sıfırdan: n=22 sayımlar, vendor reçetesi, çift-eksenli katalog + kapsam matrisi, iddia-etiketli TAM URL kaynak listesi) + bu dokümandaki 2 doc-kod düzeltmesi (recipe-reuse preset çözümü §4; `SafetyTolerance` §11) | tamamı | **tamam (2026-07-02)** |
| **1 — Beyin** | Composer+rules **sıfırdan**: vendor-hizalı şablon (kimlik kilidi ÖNde + sonda kısa tekrar); `JewelryType` (+migration `AiStudioBrainV2`, Category-map `JewelryTypeResolver`, VLM config iskeleti); Framing→**kompozisyon rolleri** (Floating üretimden çıktı); job-bazlı recipe-seed + distinct-draw; **RecipeV2** (UserDirection dahil); **fal şeması doğrulandı: `seed` şemada VAR** (temizlik gerekmedi; determinizm garanti değil — tutarlılık Recipe'den) | §4, §5.1–5.4, §5.6 | **tamam (2026-07-02)** |
| **2 — Şasi + A/B** | **Kısmi başarı** + varyasyon-bazlı iade (`RefundConsumedAsync` tutar overload'u, ledger-cap'li) ✓; yalnız **red-cevaplı** submit'e retry(1) — çifte-fatura koruması aynen ✓; fallback iskeleti **iptal** (YAGNI, §12 karar defteri) ✓; **A/B-1 koşuldu** (`tools/Ab1Harness`, 5 gerçek foto × 2 yol): temiz girdide başa baş, dağınık fotoğrafta direkt yol `no_media_generated` ile reddetti + cutout yanlış kesti → **karar: BiRefNet kalır** (geri dönüş = `SkipBackgroundRemoval` config anahtarı); asıl ders girdi kalitesi (playbook §2) | §2 | **tamam (2026-07-02)** |
| **3 — Katalog** | **SceneFamily** entity+seeder+migration (**26 düz karo** + 3 ışık modu ekseni; eski `AiStudioPreset`/`PresetGroup`/`SeasonalTheme` tamamen söküldü — ürün production'a çıkmadığı için temiz sıfırdan, `SceneFamilyCatalog` migration'ı) ✓; sahneye-özel prop/palet havuzları + `CompatibleLightModes` create-doğrulaması ✓; FE **tek evrensel akış** (tek-tık/gelişmiş çatalı kaldırıldı — karo grid'in kendisi basit yol): düz karo grid + ışık modu seçici (karonun uyumlu modları, ilki default) + Consistent/Explore + her zaman görünür serbest metin ✓; **kısmi başarı rozeti** ("X/Y üretildi — kredi iade") ✓ + "kalanları tekrar dene" butonu (eksik adetle aynı ayarlı yeni job — **2026-07-03'te hatalı bulunup KALDIRILDI**, §12); sahne adları backend 3-dil + FE ışık/rozet etiketleri 3-dil ✓; SuperAdmin sahne kataloğu ekranı (`/platform/ai-studio-scenes`: kapak yükle/değiştir/kaldır — versiyonlu S3 anahtarı — + aktif/pasif) ✓; **kart kapakları**: kullanıcı gerçek AI Studio akışıyla üretir (impersonation ile test tenant'ı, aynı ürün × 26 sahne, Kare kanal) ve SuperAdmin ekranından yükler — ayrı üretim aracı bilinçli iptal | §5.5, §5.7 | **tamam (2026-07-02)** — kapaklar elle yüklenecek |
| **4 — Giriş + verim** | Kapsam 2026-07-02'de kullanıcıyla netleşti: ① **sayfa yeniden tasarımı** (pro-araç düzeni: sol sürekli ayar paneli + sağda yapışkan büyük sonuç tuvali; sürükle-bırak upload; progress bar yerine **kanal-oranlı iskelet varyasyon kartları**) ✓ tamam (2026-07-02) — **2026-07-03'te galeri-öncelikli düzenle DEĞİŞTİRİLDİ** (kullanıcı kararı; §6 + §12); ② **ürün yolu** ✓ tamam (2026-07-02): ürün detay ✨ butonu → `?productId=` ile create; kaynak = galeri seçici (`jobs/from-product`, sunucu tarafı kopya — yeniden yükleme yok); tür kategoriden otomatik (`JewelryTypeResolver` artık canlı); sonuç kartında **tek-tık "Ürüne ekle"** (`AiStudioAssetDto.Id` job DTO'suna eklendi) + dolu galeride **"değiştir" seçici** (`link?replaceProductImageId=`, slot devralma, kullanıcı seçer — sistem asla kendiliğinden silmez; §6); ③ **iterate-edit** ✓ tamam (2026-07-02): kütüphane + sonuç kartlarından "Düzenle" → `?editFrom=` modu (tek talimat kutusu); `jobs/edit` + `GET assets/{id}`; `AiStudioJob.Kind/SourceAssetId/EditInstruction` (migration `AiStudioIterateEdit`); runner edit dalı BG-removal'ı atlar, kaynak asset'in görüntüsü yerinde referanslanır (S3 kopyasız), rol/reçete/sahne-anlık-görüntüsü mirası; ücret = kaynak kanalın 1 varyasyonu; temiz-baştan deseni UX'te (tek talimat/hop; §6). **Kapsamdan çıkanlar:** cutout cache **iptal** (YAGNI — kuruşluk/saniyelik işlem, S3 ömür yönetimine değmez; telemetri aksini gösterirse döner); upload'da kırpma adımı **future** (rakiplerde yaygın değil — otomatik algılamaya güveniyorlar; ürün yolu dağınık-girdi payını zaten küçültüyor) | §2 | **tamam (2026-07-02)** |
| **5 — Hendek** | Kapsam 2026-07-02'de kullanıcıyla yeniden çizildi — yalnız ② yapıldı: ② **Print/4K ("4K Baskı")** ✓ tamam (2026-07-02): `jobs/upscale` + `AiStudioJob.Kind=Upscale` (edit kolonları paylaşıldı, migration gerekmedi); SeedVR2 piksel büyütme (`UpscaleModelId`/`UpscaleTargetLongEdge` config; gerçek boyuttan ×1–×4 faktör; Q95 `PrintQuality` WebP); sabit 1 kredi (`UpscaleCreditCost`); upscale'in upscale'i 409; FE kütüphane + sonuç kartı "4K" butonları (confirm dialog) + "4K" rozeti + `IsUpscale` bayrağı (§6). ① kimlik QA · ③ A/B-2 · ④ style-lock → **kanıt-bekliyor rafta** (gerekçe + geri gelme şartları §12 karar defterinde) | §5.7, §6 | **② tamam (2026-07-02)** — ①③④ rafta |

Her faz kapanışı: `dotnet build` sıfır hata · migration · NSwag rejen · `npm run lint`+`build` · `update-reference`. Her karar **kendi feedback verimizle** doğrulanır (favori/indir/ürüne-bağla + kazanan-varyasyon istatistiği), tahminle değil.

---

## 13. Anahtar Dosya Haritası

**Backend** — Domain: [Credits/](../src/backend/Domain/AiStudio/Credits/), [Studio/](../src/backend/Domain/AiStudio/Studio/) · Application: [AiStudio/](../src/backend/Application/AiStudio/), seam [IAiStudioJobQueue.cs](../src/backend/Application/Common/Interfaces/AiStudio/IAiStudioJobQueue.cs) · Servisler: [Services/AiStudio/](../src/backend/Infrastructure/Services/AiStudio/) · Orchestration: [Background/AiStudioJobRunner.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobRunner.cs), [Background/AiStudioJobQueue.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobQueue.cs), [Background/CreditExpirySweeper.cs](../src/backend/Infrastructure/Services/Background/CreditExpirySweeper.cs) · DI/pipeline: [DependencyInjection.cs](../src/backend/Infrastructure/DependencyInjection.cs), [Extensions/HangfireExtensions.cs](../src/backend/Api/Extensions/HangfireExtensions.cs) · Endpoint'ler: [AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs), [AiStudioCredits.cs](../src/backend/Api/Endpoints/AiStudioCredits.cs), [AiStudioScenes.cs](../src/backend/Api/Endpoints/AiStudioScenes.cs)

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
- **Satılan birim kredi, "görsel sayısı" değil** — kullanıcı yalnızca seçtiği final görseli sayar, ama sistem maliyeti üretilen TÜM varyasyonlarda oluşur (reroll dahil). "1 kredi = 1 varyasyon" dili maliyeti doğru temsil eder; "30 görsel" dili etmez.
- Cüzdanın lot + hareket defteri implementasyonu §3'te; paket kataloğu DB-driven (SuperAdmin CRUD).

### 14.3 Başarı ölçütleri (hedef tanımları — henüz ölçülmüyor)

| Metrik                                      | Hedef                 |
| ------------------------------------------- | --------------------- |
| İlk varyasyona ulaşma süresi                | < 20 sn               |
| Varyasyon seçme oranı (favori/indir/bağla)  | %25+                  |
| Consistency failure oranı ("ürün bozulmuş") | < %5                  |
| İlk 90 gün paket satın alma oranı           | uygun tenant'larda anlamlı büyüme |

Ölçüm altyapısı §12'deki "çıktı-kalitesi değerlendirme döngüsü" maddesine bağlanır — proxy sinyaller (favori/indir/ürüne-bağla) ve provenance alanları zaten kayıtlı, skorlama future.
