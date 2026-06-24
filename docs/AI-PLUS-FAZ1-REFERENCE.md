# KuyumSmart AI+ — Faz 1 (AI Studio) Sistem Referansı

> **Bu dosya Faz 1'in tek kaynak referansıdır.** AI Studio üzerinde yapılacak her değişiklik bu dosyayı temel alır.
> Strateji/vizyon için: [KUYUMSMART-AI-PLUS-STRATEJI-VE-URUN-VIZYONU.md](KUYUMSMART-AI-PLUS-STRATEJI-VE-URUN-VIZYONU.md).
> Master roadmap (dilim planı): `.claude/plans/dostum-faz-1-i-in-moonlit-waffle.md`.

**Son güncelleme:** 2026-06-17 · **Hedef:** .NET 10 / C# 14 / Angular 22 · **Durum:** Faz 1 (AI Studio MVP) backend + frontend **tamamlandı** — Hangfire orchestration ve gerçek fal.ai sağlayıcı dahil. Görsel depolama `Infrastructure/Services/Images/` paylaşılan çekirdeğine (ImageDecoder/WebpEncoding) refactor edildi; source kalitesi product ile Q90'da birleştirildi; frontend WebP ön-sıkıştırma eklendi. Render hata yolu sertleştirildi: defter-otoriteli idempotent iade (`RefundConsumedAsync`), consume sonrası job re-fetch (detach koruması) ve `Failed`'da best-effort S3 prefix temizliği. Cüzdan ve sweeper concurrency sertleştirmesi: `RefundAsync`'in lot-mint dalı `CreditTransaction.Lot` navigasyonuyla tek `SaveChangesAsync`'e indirildi; `CreditExpirySweeper` artık bounded concurrency-retry + `[DisableConcurrentExecution]` ile korunuyor.

---

## 1. Amaç & Kapsam

AI Studio, tek bir ürün fotoğrafından preset'e dayalı premium görsel varyasyonlar üreten, prepaid kredi ile satılan bir modüldür. Strateji dokümanındaki **Faz 1 gereksinimleri** ve karşılık gelen durum:

| Faz 1 gereksinimi (strateji §17) | Karşılık | Durum |
| --- | --- | --- |
| upload | `POST /api/ai-studio/jobs` (multipart) + frontend WebP ön-sıkıştırma (`compressImageToWebp`) | ✅ |
| kalite doğrulama | `AiStudioAssetService.UploadSourceAsync` (paylaşılan `ImageDecoder` validate/normalize + `WebpEncoding` Q90/EXIF-strip) | ✅ |
| preset seçimi | `AiStudioPreset` katalog + picker | ✅ |
| gerekirse ürün temizleme | `IAiImageProvider.RemoveBackgroundAsync` (Stub passthrough; FalAi = BiRefNet v2) | ✅ |
| çoklu varyasyon üretimi | `GenerateVariationsAsync` (1–4), job lifecycle | ✅ |
| export formatları | 6 boyut, 0 kredi (`AiStudioExportFormat`) | ✅ |
| kredi sistemi | Lot + ledger cüzdanı, FIFO tüketim/iade/expiry | ✅ |

**Faz 1 kapsamı dışında (sonraki fazlar):** içerik/caption üretimi (Faz 2), batch (Faz 3), marka kiti (Faz 4), kampanya motoru (Faz 5), reel/video (Faz 6).

---

## 2. Mimari Genel Bakış

Clean Architecture katmanlarına yerleşim (Domain → Application → Infrastructure → Api):

```
Domain/AiStudio/
├── Credits/          → CreditPackage, CreditLot, CreditTransaction + enum'lar + CreditErrors
└── Studio/
    ├── AiStudioJob, AiStudioJobStatus, AiStudioAsset, AiStudioExportFormat, AiStudioErrors
    └── Presets/      → AiStudioPreset, PresetRenderProfile, PresetGroup, CropSafety, PresetErrors

Application/
├── Common/Interfaces/AiStudio/  → IAiStudioCreditService, IAiImageProvider, IAiStudioStorage,
│                                   IPromptComposer, RenderSpec
└── AiStudio/
    ├── Credits/      → Purchase, Packages (CRUD), GetBalance, GetLedger, Common (DTO'lar)
    └── Studio/       → Create, GetJob, Library, Download, Delete, Link, Presets (CRUD), Common

Infrastructure/
├── Services/AiStudio/        → CreditWalletService, AiStudioAssetService, PromptComposer,
│                               StubAiImageProvider, FalAiImageProvider, AiStudioOptions
├── Services/Images/          → ImageDecoder, WebpEncoding, ImageErrors (product ile paylaşılan görsel çekirdeği)
├── Services/Background/      → AiStudioJobRunner + AiStudioJobQueue (Hangfire), CreditExpirySweeper
├── Data/Configurations/      → CreditPackage/Lot/Transaction + AiStudioJob/Asset/Preset configs
└── Data/Seeders/             → CreditPackageSeeder, AiStudioPresetSeeder

Api/Endpoints/    → AiStudio.cs, AiStudioCredits.cs, AiStudioPresets.cs

Angular/features/ai-studio/                 → create flow, preset-picker, store, library
Angular/features/admin/subscription/credit-wallet/  → bakiye kartı + cüzdan (defter) + satın alma
```

### İki eksenli erişim modeli

AI Studio erişimi **iki bağımsız eksenin** kesişimidir:

1. **Modül flag'i** — `TenantModules.AiStudio = 1 << 5` ([TenantModules.cs:30](../src/backend/Domain/Subscriptions/TenantModules.cs)). Tenant'ın abonelik planının `EnabledModules`'ünde bu bayrak yoksa AI Studio'ya erişim yoktur (`CreateAiStudioJobCommand` ilk olarak `subscription.GetEffectiveModules().HasFlag(TenantModules.AiStudio)` kontrolü yapar → yoksa `AiStudio.Create.ModuleNotEnabled` / 403).
2. **Kredi bakiyesi** — modül açık olsa bile üretim için kredi gerekir (1 kredi = 1 varyasyon). Kredi cüzdanı abonelikten **tamamen bağımsızdır**.

> Modül = "AI Studio'ya erişim/görünürlük (planla açılır)". Kredi = "üretim hakkı (prepaid ayrı satılır)". İkisi de gerekir.

---

## 3. S1 — Kredi Cüzdanı & Prepaid Paketler

### Entity'ler ([Domain/AiStudio/Credits/](../src/backend/Domain/AiStudio/Credits/))

| Entity | Tip | Sorumluluk |
| --- | --- | --- |
| `CreditPackage` | `BaseAuditableEntity<int>` (tenant'a bağlı **değil**) | Katalog şablonu. `Name`, `Credits`, `ValidityDays` (default 365), `Price` (USD, `HasPrecision(18,2)`), `IsActive`. `EffectivePricePerCredit` runtime hesaplanır (saklanmaz). SuperAdmin CRUD + soft-deactivate. |
| `CreditLot` | `BaseAuditableEntity<int>`, `ITenantEntity` | **Bakiyenin kaynağı.** Bir satın alma/promo/iade partisi. `InitialCredits`, `RemainingCredits` (asla < 0), `PurchasedAt`, `ExpiresAt`, `Status`, `Source`, `PackageNameSnapshot`, `UnitPriceSnapshot`, opsiyonel `PaymentId` (satın alma lot'ları için ilgili `Payment` satırına bağ; promo/manuel/iade lot'larında null). **`RowVersion` (rowversion)** ile eşzamanlı tüketimde lost-update koruması. Davranış: `ConsumeUpTo(amount)`, `Refund(amount)`, `Expire()`. (Kullanılabilirlik predikatı EF tarafından çevrilebilmesi için `CreditWalletService.ActiveLots` içinde sorgu olarak ifade edilir.) |
| `CreditTransaction` | `BaseAuditableEntity<int>`, `ITenantEntity` | **Değişmez hareket defteri** (denetim izi). `LotId?`, `Type`, `Amount` (signed: + grant, − consume), `Reference` (korelasyon: job id / purchase id), `Description`. Tek mantıksal işlem birden çok lot'a dokunursa lot başına bir kayıt; `Reference` ile ilişkilenir. |

**Enum'lar:** `CreditLotStatus { Active, Depleted, Expired }`, `CreditSource { Purchase, Promo, ManualAdjustment, Refund }`, `CreditTransactionType { Purchase, Consumption, Refund, Expiry, PromoGrant, ManualAdjustment }`.

### Cüzdan servisi — `IAiStudioCreditService` → `CreditWalletService`

Render hattının kullandığı seam ([Infrastructure/Services/AiStudio/CreditWalletService.cs](../src/backend/Infrastructure/Services/AiStudio/CreditWalletService.cs)):

- `ConsumeAsync(tenantId, amount, reference, ct)` — **FIFO**: en erken `ExpiresAt` lot'tan başlayarak düşer; gerekirse birden çok lota yayılır; her dokunulan lot için bir ledger kaydı; tek `SaveChangesAsync` (atomik). `DbUpdateConcurrencyException` → bounded retry (reload). Yetersiz bakiye → `Credit.Consume.InsufficientBalance`.
- `RefundAsync(tenantId, amount, reference, ct)` — sabit miktar iade; ledger'a `Refund` hareketi (hâlâ kullanılabilen lota geri, yoksa yeni refund lot mint eder — `CreditTransaction.Lot` navigasyonu sayesinde mint+ledger tek `SaveChangesAsync` ile, ekstra transaction'a gerek yok).
- `RefundConsumedAsync(tenantId, consumeReference, refundReference, ct)` — **defter-otoriteli, idempotent iade.** `consumeReference` altındaki tüketimi `refundReference` altında önceden yapılmış iadelere karşı netler (signed `Amount` toplamı) ve yalnızca kalan borcu iade eder. Render hata yolu bunu kullanır: çağıran tarafça tutulan bir miktara (`CreditsCharged`) güvenmez — o alan defterden lag'leyebilir — ve iki kez çağrılsa net 0 olur, çift iade etmez.
- `GetBalanceAsync(tenantId, ct)` — toplam kalan kredi + en yakın expiry (`CreditBalanceDto`).

Açık DB-transaction yok; rowversion + tek-SaveChanges yeterli.

### Expiry sweep — `CreditExpirySweeper` (Hangfire recurring job)

`ICreditExpirySweeper` → `CreditExpirySweeper`: `IgnoreQueryFilters()` ile tüm tenant'larda `Status==Active && ExpiresAt<now` lot'larını bulur, `Expire()` (kalan krediler için `Expiry` ledger kaydı), `Status=Expired`. **Hangfire recurring job** olarak çalışır (`Cron.Daily`, kayıt `Program.cs` → `UseAiStudioBackgroundJobs`) — eski per-instance `BackgroundService` yerine, böylece çoklu-instance'ta tek worker süpürür (çift `Expiry` kaydı riski kapanır). Açılışta bir kez de fire-and-forget tetiklenir (down iken lapse olan lot'ları yakalar); `[DisableConcurrentExecution]` bu açılış-tetikli koşunun bir recurring run'la (veya başka bir instance'ın koşusuyla) çakışmasını engeller. `SweepAsync` artık `CreditWalletService.RetryOnConcurrencyAsync` ile aynı tehlikeye (eşzamanlı `ConsumeAsync`/`RefundAsync` lot'un rowversion'ını değiştirir) karşı bounded retry (3 deneme, `ChangeTracker.Clear()`) yapıyor; retry tükenirse `CreditExpirySweepConcurrencyException` fırlatıp run'ı Hangfire dashboard'da failed olarak işaretliyor (sessizce atlamıyor). Sweep idempotent → Hangfire retry çift-forfeit yapamaz.

### Endpoint'ler — `/api/ai-studio/credits` ([AiStudioCredits.cs](../src/backend/Api/Endpoints/AiStudioCredits.cs))

| Method | Route | Policy |
| --- | --- | --- |
| GET | `packages?activeOnly=` | `.RequireAuthorization()` |
| POST | `packages` | SuperAdmin |
| PUT | `packages/{id}` | SuperAdmin |
| POST | `packages/{id}/set-active` | SuperAdmin |
| POST | `purchases` | SuperAdmin (manuel kayıt, subscription-view'dan) |
| GET | `balance/{tenantId}` | TenantAdmin **veya** SuperAdmin |
| GET | `ledger` (paged) | TenantAdmin **veya** SuperAdmin |

### Seed — `CreditPackageSeeder` (düzenlenebilir)

| Ad | Kredi | Geçerlilik | Fiyat |
| --- | --- | --- | --- |
| Studio Starter | 60 | 365 gün | 45$ |
| Studio Plus | 180 | 365 gün | 120$ |
| Studio Pro | 450 | 365 gün | 270$ |

> Paket adları kullanıcı tarafından girilen DB değerleridir → lokalize edilmez.

### Frontend — `credit-wallet` ([features/admin/subscription/credit-wallet/](../src/angular/src/app/features/admin/subscription/credit-wallet/))

`CreditBalanceCard` (bakiye + en yakın expiry), `CreditWallet` (hareket defteri tablosu + SuperAdmin manuel satın alma kaydı), `CreditWalletStore`. **subscription-view ekranına** entegre: Overview'daki bakiye kartı ve "AI+" sekmesi aynı `CreditWalletStore.tenantId`'yi paylaşır.

---

## 4. S2 — Render Hattı Çekirdeği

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

> **`AwaitingSource = 6`** int değeri yüksek olsa da yaşam döngüsünde `Queued`'dan **önce** gelir. Create handler işi önce `AwaitingSource` olarak ekler; kaynak S3'e yazıldıktan **sonra** `MarkQueued()` ile `Queued`'a çevirir. Böylece **keyless (kaynaksız) bir Queued job asla oluşamaz** (aşağıdaki "empty-key" düzeltmesi). EF enum'u `int` sakladığı için bu üye **migration gerektirmedi**.

### Create akışı — `CreateAiStudioJobCommand` ([dosya](../src/backend/Application/AiStudio/Studio/Create/CreateAiStudioJobCommand.cs))

`ICommand<int>, ITenantScoped`. Sıra:
1. **Modül gate** — `TenantModules.AiStudio` flag'i (yoksa 403).
2. **Preset gate** — preset var mı + `IsActive` mi (yoksa 404 / 409).
3. **Bakiye ön-kontrolü** — `balance.TotalCredits < variationCount` ise `InsufficientBalance` (fail-fast; gerçek tüketim render başında).
4. Job'u **`AwaitingSource`** olarak ekle → SaveChanges (id'yi al; kaynak key'i job id'sini gömer).
5. `UploadSourceAsync` (validate + normalize + WebP). Başarısızsa job'u sil (orphan yok).
6. `SourceImageKey`'i yaz + `MarkQueued()` → tek SaveChanges. İş artık işlenebilir.
7. `IAiStudioJobQueue.Enqueue(job.Id)` — commit'ten **sonra** Hangfire'a kuyruğa atar (worker başka instance'ta olsa bile tam persist edilmiş satırı görür).

### Orchestration — Hangfire (SQL-backed)

Render işleri **Hangfire** ile yürütülür (eski 5 sn polling `BackgroundService` kaldırıldı). Akış:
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

#### Render adımları (`RunAsync` → `RenderAsync`):
1. `StartValidating` → **keyless guard** (boş `SourceImageKey` ise `AiStudio.Render.SourceMissing` ile temiz fail) → `storage.GetExternalDownloadUrl` ile 15 dakikalık S3 presigned URL üretilir (sunucu indirmez).
2. `StartBackgroundRemoval` → `provider.RemoveBackgroundAsync(sourceUrl)` — fal.ai URL'i direk S3'ten çeker.
3. **Kredi tüketimi** (`ConsumeAsync`, 1/varyasyon) → **job context'ten yeniden yüklenir** → `StartRendering` (charged kaydı) → `ComposedPrompt` saklanır.
   > `ConsumeAsync` bu scoped `DbContext`'i paylaşır ve concurrency-retry'da `ChangeTracker.Clear()` çağırır → izlenen `job` **detach olabilir**, sonraki geçişleri sessizce persist edilmezdi. Consume'dan hemen sonra `job` re-fetch edilerek izlenen örnek garanti edilir (job DB'de `RemovingBackground`).
4. `GenerateVariationsAsync` → her varyasyonu `UploadVariationAsync` + `AiStudioAsset` ekle (asset satırları döngü sonrası tek `SaveChanges`'te yazılır → kısmi yüklemede yarım DB satırı kalmaz).
5. `Complete`.

Hata yönetimi: `FailJobAsync` **taze scoped DbContext** ile reload eder (yarı-uygulanmış tracked değişiklikler bozmasın), ardından:
- **İade defterden** yapılır — `RefundConsumedAsync(ConsumeRef(id), RefundRef(id))`. `CreditsCharged` alanına bağlı değildir: tüketim commit olup job'un `CreditsCharged` yazımı (ayrı `SaveChanges`) düşmese bile doğru iade eder; idempotenttir.
- `FailureReason`'ı 1024'e truncate ederek yazar.
- **S3 prefix temizliği (best-effort):** `assets.DeleteJobAssetsAsync(tenantId, id, variationCount)` — başarısız denemenin yazdığı nesneleri (source + kısmi varyasyon yüklemeleri) deterministik aday anahtarlarla (`source.webp` + `0..n-1.webp`) `DeleteManyAsync` ile siler. DB satırları hiç commit olmadığından bu nesnelere başka kimse referans vermez. Fail-write'tan **sonra** ve **asla fırlatmadan** çalışır → işin `Failed` yazılmasını engelleyemez.

`EnsureSuccess(result, step)` başarısızlıkta `[{step}] {Error.Code}: {Error.DeveloperMessage}` fırlatır → bu metin `FailureReason`'a düşer (adım-etiketli teşhis).

### Asset — `AiStudioAsset` ([dosya](../src/backend/Domain/AiStudio/Studio/AiStudioAsset.cs))

`ITenantEntity`. `JobId`, `AssetKey` (tam S3 key), `VariationNumber` (1-based, 1..N — S3 key/dosya adı ve kullanıcıya gösterilen sıra). Tenant kütüphanesinin satırı.

---

## 5. S3 — Preset Sistemi

### `AiStudioPreset` ([dosya](../src/backend/Domain/AiStudio/Studio/Presets/AiStudioPreset.cs))

Global katalog (tenant'a bağlı değil), SuperAdmin/seed yönetimli. Alanlar: `Key` (kararlı, URL-safe, değişmez), `DisplayName`, `Description`, `Group`, `SortOrder`, `IsActive`, opsiyonel `ThumbnailKey`. **Yapılandırılmış model profili (düz kolonlar):** `SceneIntent`, `Lighting`, `CropSafety`, `NegativePack`, `BasePrompt` — bunlar `PresetRenderProfile` value object'i ile validate edilir.

**Gruplar:** `PresetGroup` — Social/Campaign ve Catalog/Ecommerce. Seed: `AiStudioPresetSeeder` iki grupta preset kataloğu basar.

`IPromptComposer` → `PromptComposer` preset profilini `RenderSpec`'e (`Prompt` + `Seed`) dönüştürür; provider bu spec'i tüketir. `ConsistencyWeight` alanı kaldırıldı — fal.ai API'si bu parametreyi desteklemiyor.

### Endpoint'ler — `/api/ai-studio/presets` ([AiStudioPresets.cs](../src/backend/Api/Endpoints/AiStudioPresets.cs))

GET `?activeOnly=` (authenticated) · POST / PUT `{id}` / POST `{id}/set-active` (SuperAdmin).

---

## 6. S4 — Kütüphane, Export & Ürüne Bağlama

Endpoint'ler `/api/ai-studio` altında ([AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs)), hepsi `TenantAdminPolicy`:

| Method | Route | İş |
| --- | --- | --- |
| GET | `library` (paged) | Tenant'ın varyasyon kütüphanesi (`AiStudioLibraryItemDto`) |
| GET | `assets/{id}/download?format=` | Varyasyonu (opsiyonel resize) indir — **0 kredi** |
| DELETE | `assets/{id}` | Kütüphaneden sil |
| POST | `assets/{id}/link?productId=` | Varyasyonu ürünün galerisine kopyala — **0 kredi** (mevcut `ProductImage` reuse) |

**Export formatları** — `AiStudioExportFormat`: `Original`, `Web2048`, `Web1024`, `Social1080`, `Preview512`, `Thumbnail256` (6 boyut, resize 0 kredi).

**Frontend** ([library/ai-studio-library.ts](../src/angular/src/app/features/ai-studio/library/ai-studio-library.ts)): paged galeri, per-item indirme menüsü (6 boyut), sil (`ConfirmDialogHelper`), ürüne bağla (autocomplete dialog). İndirme `HttpClient` blob ile yapılır (auth cookie taşınsın diye; NSwag binary taşıyamıyor), sonra tarayıcıda kaydet.

---

## 7. S5 — Görsel Sağlayıcı (Stub + fal.ai)

`IAiImageProvider` seam ([dosya](../src/backend/Application/Common/Interfaces/AiStudio/IAiImageProvider.cs)): `RemoveBackgroundAsync(imageUrl)` (URL-in/stream-out) + `GenerateVariationsAsync(stream, count, spec)` (stream-in/stream-out).

| Impl | Ne zaman | Davranış |
| --- | --- | --- |
| `StubAiImageProvider` | **Default** (`AiStudio:Provider=Stub`) | Deterministik placeholder. `RemoveBackgroundAsync` presigned URL'den indirir, `GenerateVariationsAsync` deterministik hue/brightness/contrast kayması uygular. |
| `FalAiImageProvider` | `AiStudio:Provider=FalAi` + key | Gerçek fal.ai queue API: FLUX.2 Pro edit (varyasyon) + BiRefNet v2 (arka plan). `RemoveBackgroundAsync` presigned URL'i direk `image_url` field'ına koyar — sunucu byte'a dokunmaz. Variations için cleaned stream base64 data URI olarak gönderilir (S3'te saklanmadığı için URL yolu yok). |

**DI seçimi** ([DependencyInjection.cs:46-71](../src/backend/Infrastructure/DependencyInjection.cs)): `AiStudio:Provider=FalAi` ise key zorunlu (yoksa startup'ta exception); `AddHttpClient` ile typed client (120 sn timeout, `Authorization: Key {apiKey}`). Submit POST **bilerek retry edilmez** (bir network blip ikinci, faturalanan render yaratmasın). Aksi halde `StubAiImageProvider`.

**Konfig** — `AiStudioOptions` ([dosya](../src/backend/Infrastructure/Services/AiStudio/AiStudioOptions.cs)): `Provider`, `FalAi.{BaseUrl, ApiKey, EditModelId, BackgroundRemovalModelId, PollIntervalSeconds, PollTimeoutSeconds, SafetyTolerance}`. **`ApiKey` secret'tir** — `src/backend/.env` dosyasında `AiStudio__FalAi__ApiKey` olarak tutulur (DotNetEnv ile yüklenir, git-ignored; prod'da gerçek env değişkeni override eder). Asla appsettings'e yazılmaz, asla commit edilmez.

---

## 8. Görsel Depolama & CDN

`IAiStudioAssetService` → `AiStudioAssetService` ([dosya](../src/backend/Infrastructure/Services/AiStudio/AiStudioAssetService.cs)). S3-backed.

- **Key şeması:** `{prefix}/{tenantId}/{jobId}/source.webp` ve `.../{index}.webp`. Prefix: `aws.S3.AiStudioKeyPrefix` (default `ai-studio`).
- `UploadSourceAsync` — paylaşılan `ImageDecoder` ile validate + normalize (EXIF-strip), `WebpEncoding.EncodeResizedAsync` ile **Q90 + 2048px cap** (`WebpEncoding.SourceMaxDimension`; product source ile birebir aynı standart; eski Q95 + resize-yok yerine). Böylece frontend'siz direct API upload'larda çok-megapiksel kaynak fal.ai'a gönderilmez (sağlayıcı zaten ~2MP'de çalışıp küçültüyor). `UploadVariationAsync`, `DownloadResizedAsync` (`WebpEncoding.EncodeResizedAsync`, Q85), `PutAsync`. `DownloadAsync` **private** — sadece `DownloadResizedAsync` tarafından kullanılır.
- **Paylaşılan görsel çekirdeği:** decode/validate/encode mantığı `Infrastructure/Services/Images/` altında (`ImageDecoder`, `WebpEncoding`) — `ProductImageService` ile bire bir aynı kod yolu, tekrar yok.
- **Hata teşhisi:** `PutAsync` hataları `AiStudioErrors.StorageFailed(operation, exception)` döner → S3 nedeni (`AccessDenied` vs `NoSuchKey` vs `ArgumentException`) `failureReason`'da görünür (self-diagnosing; sunucu log'u gerekmez).
- **URL'ler:** `GetAssetUrl` → CloudFront imzalı URL (browser teslimi, CDN caching — bkz. [CLOUDFRONT-SIGNED-URLS.md](CLOUDFRONT-SIGNED-URLS.md)). `GetExternalDownloadUrl` → 15 dakika TTL'li S3 presigned GET URL (fal.ai gibi harici servisler için; CF'ten bağımsız, her ortamda çalışır).

---

## 9. Cross-Cutting

- **Güvenlik:** Job/library/download/link → `TenantAdminPolicy`. Paket/preset CRUD → `SuperAdminPolicy`. Bakiye/defter → `TenantAdminOrSuperAdminPolicy`. Tenant izolasyonu global query filter ile otomatik. `[FromForm]` create endpoint'i `.DisableAntiforgery()` (SameSite=Lax + CORS ile CSRF). **`/hangfire` dashboard** sadece SuperAdmin (`SuperAdminDashboardAuthorizationFilter`).
- **Cache:** `CacheTags.cs`'te `CreditWallet`, `CreditPackages` (+ preset tag'i). Consume/purchase/refund → ilgili tag invalidate. Tenant-scoped query'ler `t:{tenantId}:{key}` prefix alır.
- **Lokalizasyon:** Hata kodları + statik UI etiketleri 6 dosyada (`AppTranslations.{tr,en,de}.json` + `i18n/{tr-TR,en-US,de-DE}.json`). DB içeriği (paket adı, preset DisplayName/Description) lokalize **edilmez**.
- **Frontend routing/menü:** `app.routes.ts` → `/ai-studio` lazy `aiStudioRoutes` (root = create, `/library`). `menu-items.ts` → `nav.aiStudio` girişi.

---

## 10. Veritabanı

4 migration ([Data/Migrations/](../src/backend/Infrastructure/Data/Migrations/)):

| Migration | Tablolar / Değişiklik |
| --- | --- |
| `20260601060341_AddAiStudioCredits` | `CreditPackages`, `CreditLots` (rowversion + FIFO index), `CreditTransactions` |
| `20260601080054_AddAiStudioJobs` | `AiStudioJobs`, `AiStudioAssets` |
| `20260601132042_AddAiStudioPresets` | `AiStudioPresets` |
| `20260602111418_AddPaymentPurpose` | `Payments` tablosuna `Purpose` kolonu (NOT NULL, default 0=`Subscription` → mevcut satırları backfill). Kredi satın almayı tek `Payment` para defterine taşır. |

`IApplicationDbContext`: `CreditPackages`, `CreditLots`, `CreditTransactions`, `AiStudioJobs`, `AiStudioAssets`, `AiStudioPresets` DbSet'leri. Seeder'lar `DatabaseSeeder`'da kayıtlı (`CreditPackageSeeder`, `AiStudioPresetSeeder`).

> **Hangfire tabloları EF migration'a dahil değildir.** Hangfire kendi `[HangFire]` şemasını uygulama DB'sinde ilk açılışta otomatik kurar (`PrepareSchemaIfNecessary`). DDL izni gerektirir (prod'da DB sahibi siz olduğunuz için sorun yok).

---

## 11. Kapsam Tamamlanma Durumu

Faz 1'in tüm dikey dilimleri kod olarak tamamlanmıştır.

| Dilim | İçerik | Durum |
| --- | --- | --- |
| **S0** Orchestration | Hangfire (SQL-backed): durable render + dashboard + recurring expiry sweep | ✅ |
| **S1** Kredi cüzdanı | Entity'ler, FIFO servis, expiry sweep, endpoint'ler, seeder, frontend cüzdan | ✅ |
| **S2** Render hattı | Job lifecycle, runner, storage, create akışı | ✅ |
| **S3** Preset | Entity + profil, gruplar, seeder, CRUD endpoint'leri, picker | ✅ |
| **S4** Kütüphane/export/link | Listele/sil/indir (6 format)/ürüne bağla + frontend | ✅ |
| **S5** Gerçek fal.ai | `FalAiImageProvider`, options/secrets, config ile geçiş | ✅ |
| **S6** Frontend feature | Create flow, preset picker, progress, kütüphane, cüzdan | ✅ |

---

## 12. Bilinçli Kapsam Kararları

Faz 1'de **bilerek yapılmayan**, sonraki bir ihtiyaç ortaya çıkana kadar gerekmeyen tasarım kararları. Bunlar bekleyen iş değildir.

- **Otomatik ödeme gateway'i yoktur ve olmayacaktır** (ürün kararı). Kredi satın alma manuel/elden tahsilattır: SuperAdmin subscription-view ekranından kaydeder → tek `Payment` satırı (`Purpose = CreditPurchase`, `Amount = package.Price`, abonelik ödemeleriyle simetrik `PaymentMethod` [`Manual`/`BankTransfer`/`CreditCard`] + opsiyonel `TransactionReference`) + ona bağlı `CreditLot` (`PaymentId`) + `Purchase` kredi-ledger kaydı. **Üçü tek transaction'da yazılır** (`BeginTransactionAsync` → all-or-nothing; yarıda çökme parasız kredi / kredisiz para bırakmaz). **Idempotency:** `TransactionReference` verilirse `Payments(TenantId, TransactionReference)` filtered unique index + ön-kontrol çift tahsilatı engeller (`Credit.Purchase.DuplicateReference` / 409). Para tek `Payment` defterinde (abonelik ödemeleriyle aynı tablo); `SubscriptionPeriodId` null olduğu için abonelik ödeme geçmişine sızmaz.
- **Çökme sonrası auto-resume yoktur** (tasarım tercihi). Worker render ortasında çökerse iş baştan devam ettirilmez; re-entrancy guard onu `AiStudio.Render.Interrupted` ile temiz kapatır ve çekilen krediyi iade eder, tenant yeniden oluşturur. Kredi güvenliği, parça-state'ten resume karmaşıklığına tercih edilmiştir.
- **Kalıcı orphan-sweep background job yoktur** (bilinçli — *accept + observe*). Hata yolu nesneleri kaynakta siler (`DeleteJobAssetsAsync`, best-effort); geriye yalnızca delete'in kendisi de başarısız olursa nadir, **sadece-maliyet** bir artık kalır. Bu artıklar aktif kurtarılmaz; tüm best-effort silmeler `IObjectStorage.DeleteManyAsync` choke-point'inden geçer ve orada `StorageDeletionsFailed` OpenTelemetry sayacı ile gözlenir/alert edilir (kapsama çağırana bağlı değil). (Eski yarım `OrphanedS3Image` tablo+retry altyapısı kaldırıldı — ürün ve AI tarafı artık aynı metrik duruşunda.) Periyodik reconciliation gerçek artık birikimi kanıtlanırsa — tercihen tüm modüller için tek bir iş olarak — eklenir; o zaman bu metrik tablo yerine geçer.

---

## 13. Konfigürasyon Referansı

```jsonc
// appsettings.json (commit edilebilir, secret YOK)
"AiStudio": {
  "Provider": "Stub",                 // veya "FalAi"
  "FalAi": {
    "BaseUrl": "https://queue.fal.run",
    "EditModelId": "fal-ai/flux-2-pro/edit",
    "BackgroundRemovalModelId": "fal-ai/birefnet/v2",
    "PollIntervalSeconds": 2,
    "PollTimeoutSeconds": 180,
    "SafetyTolerance": "2"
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

## 14. Anahtar Dosya Haritası

**Backend** — Domain: [Credits/](../src/backend/Domain/AiStudio/Credits/), [Studio/](../src/backend/Domain/AiStudio/Studio/) · Application: [AiStudio/](../src/backend/Application/AiStudio/), seam [IAiStudioJobQueue.cs](../src/backend/Application/Common/Interfaces/AiStudio/IAiStudioJobQueue.cs) · Servisler: [Services/AiStudio/](../src/backend/Infrastructure/Services/AiStudio/) · Orchestration: [Background/AiStudioJobRunner.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobRunner.cs), [Background/AiStudioJobQueue.cs](../src/backend/Infrastructure/Services/Background/AiStudioJobQueue.cs), [Background/CreditExpirySweeper.cs](../src/backend/Infrastructure/Services/Background/CreditExpirySweeper.cs) · DI/pipeline: [DependencyInjection.cs](../src/backend/Infrastructure/DependencyInjection.cs), [Extensions/HangfireExtensions.cs](../src/backend/Api/Extensions/HangfireExtensions.cs) · Endpoint'ler: [AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs), [AiStudioCredits.cs](../src/backend/Api/Endpoints/AiStudioCredits.cs), [AiStudioPresets.cs](../src/backend/Api/Endpoints/AiStudioPresets.cs)

**Frontend** — [features/ai-studio/](../src/angular/src/app/features/ai-studio/), [features/admin/subscription/credit-wallet/](../src/angular/src/app/features/admin/subscription/credit-wallet/)

**Spec/Plan** — [specs/2026-06-01-ai-studio-render-pipeline-s2-design.md](superpowers/specs/2026-06-01-ai-studio-render-pipeline-s2-design.md), [plans/2026-06-01-ai-studio-render-pipeline-s2.md](superpowers/plans/2026-06-01-ai-studio-render-pipeline-s2.md), [plans/2026-06-02-ai-studio-fal-provider-s5.md](superpowers/plans/2026-06-02-ai-studio-fal-provider-s5.md)
