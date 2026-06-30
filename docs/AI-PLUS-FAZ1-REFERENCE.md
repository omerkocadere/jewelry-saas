# KuyumSmart AI+ — Faz 1 (AI Studio) Sistem Referansı

> **Bu dosya Faz 1'in tek kaynak referansıdır.** AI Studio üzerinde yapılacak her değişiklik bu dosyayı temel alır.
> Strateji/vizyon için: [KUYUMSMART-AI-PLUS-STRATEJI-VE-URUN-VIZYONU.md](KUYUMSMART-AI-PLUS-STRATEJI-VE-URUN-VIZYONU.md).
> Master roadmap (dilim planı): `.claude/plans/dostum-faz-1-i-in-moonlit-waffle.md`.

**Son güncelleme:** 2026-06-30 · **Hedef:** .NET 10 / C# 14 / Angular 22 · **Durum:** Faz 1 (AI Studio MVP) backend + frontend **tamamlandı** — Hangfire orchestration ve gerçek fal.ai sağlayıcı dahil. **Yaratıcı katman (render) sıfırdan yeniden tasarlandı** (jewelry AI image creation'da 1 numara hedefi): yalın preset modeli (`PresetStyle`) + tek-beyin **composer** (`ISceneComposer`/`TemplateSceneComposer` + paylaşılan `JewelryRenderRules`) + **kanal** modeli (`AiStudioChannel` → oran/tier/kredi) + per-asset provenance (`ModelId`/`Seed`/`ComposedPrompt`/`RecipeJson`/`Channel`/`Tier`) + favori + **recipe-reuse** ("bu tarzda üret"). Eski 32-preset kataloğu + `PromptComposer` kaldırıldı; küratörlü 12 preset seed'lendi. Provider artık **tier başına config'le sürülen edit modeli** (varsayılan nano-banana-2; eski "FLUX.2 Pro edit" değil) kullanıyor. Görsel depolama `Infrastructure/Services/Images/` paylaşılan çekirdeğine (ImageDecoder/WebpEncoding) refactor edildi; source kalitesi product ile Q90'da birleştirildi; frontend WebP ön-sıkıştırma eklendi. Render hata yolu sertleştirildi: defter-otoriteli idempotent iade (`RefundConsumedAsync`), cüzdanın işlem-başına **izole `DbContext`'i** (paylaşılan-tracker detach sorununu kökten çözer; varyasyonlar artık `Task.WhenAll` ile **eşzamanlı** render edilir) ve `Failed`'da best-effort S3 prefix temizliği. Cüzdan ve sweeper concurrency sertleştirmesi: `RefundAsync`'in lot-mint dalı `CreditTransaction.Lot` navigasyonuyla tek `SaveChangesAsync`'e indirildi; `CreditExpirySweeper` artık bounded concurrency-retry + `[DisableConcurrentExecution]` ile korunuyor. Son sadeleştirme turu: `RenderRecipe` yalnızca reproduce'un pinlediği **5 mood boyutuna** indirildi (yapısal eksenler — preset/kanal/framing/sezon — recipe'de tekrar edilmiyor; preset & kanal zaten asset kolonlarında); kullanıcı-yönü **kelime kara listesi (`[GeneratedRegex]` denylist) kaldırıldı** — dilden-bağımsız `Guardrails` + sağlayıcı `safety_tolerance` asıl, tek savunma; `RefundAsync` seam'den (`IAiStudioCreditService`) çıkarılıp `RefundConsumedAsync`'in private primitifi yapıldı; cüzdan iç-helper'ları (`WithContextAsync`/`WithRetryAsync`) tek izolasyon noktasına indirildi. Model adları (FLUX/BiRefNet) doc/yorumlardan temizlendi — **model-agnostic**, tier başına config'den çözülür.

---

## 1. Amaç & Kapsam

AI Studio, tek bir ürün fotoğrafından preset'e dayalı premium görsel varyasyonlar üreten, prepaid kredi ile satılan bir modüldür. Strateji dokümanındaki **Faz 1 gereksinimleri** ve karşılık gelen durum:

| Faz 1 gereksinimi (strateji §17) | Karşılık                                                                                                                | Durum |
| -------------------------------- | ----------------------------------------------------------------------------------------------------------------------- | ----- |
| upload                           | `POST /api/ai-studio/jobs` (multipart) + frontend WebP ön-sıkıştırma (`compressImageToWebp`)                            | ✅    |
| kalite doğrulama                 | `AiStudioAssetService.UploadSourceAsync` (paylaşılan `ImageDecoder` validate/normalize + `WebpEncoding` Q90/EXIF-strip) | ✅    |
| preset seçimi                    | `AiStudioPreset` katalog + picker                                                                                       | ✅    |
| gerekirse ürün temizleme         | `IAiImageProvider.RemoveBackgroundAsync` (Stub passthrough; FalAi = config'le sürülen arka plan kaldırma modeli)        | ✅    |
| çoklu varyasyon üretimi          | `GenerateVariationsAsync` (1–4), job lifecycle                                                                          | ✅    |
| export formatları                | 6 boyut, 0 kredi (`AiStudioExportFormat`)                                                                               | ✅    |
| kredi sistemi                    | Lot + ledger cüzdanı, FIFO tüketim/iade/expiry                                                                          | ✅    |

**Faz 1 kapsamı dışında (sonraki fazlar):** içerik/caption üretimi (Faz 2), batch (Faz 3), marka kiti (Faz 4), kampanya motoru (Faz 5), reel/video (Faz 6).

---

## 2. Mimari Genel Bakış

Clean Architecture katmanlarına yerleşim (Domain → Application → Infrastructure → Api):

```
Domain/AiStudio/
├── Credits/          → CreditPackage, CreditLot, CreditTransaction + enum'lar + CreditErrors
└── Studio/
    ├── AiStudioJob, AiStudioJobStatus, AiStudioAsset, AiStudioExportFormat, AiStudioErrors
    ├── AiStudioChannel(+AiStudioChannels tablosu), AiImageTier, AiStudioShotType, JewelryFraming, SeasonalTheme  ← yaratıcı katman
    └── Presets/      → AiStudioPreset, PresetStyle, PresetGroup, PresetErrors

Application/
├── Common/Interfaces/AiStudio/  → IAiStudioCreditService, IAiImageProvider, IAiStudioStorage,
│                                   ISceneComposer, SceneBrief, RenderVariation, RenderRecipe, RenderSpec  ← composer seam
└── AiStudio/
    ├── Credits/      → Purchase, Packages (CRUD), GetBalance, GetLedger, Common (DTO'lar)
    └── Studio/       → Create, GetJob, Library, Download, Delete, Link, Favorite, Channels, Presets (CRUD), Common

Infrastructure/
├── Services/AiStudio/        → CreditWalletService, AiStudioAssetService,
│                               TemplateSceneComposer + JewelryRenderRules (composer beyni + paylaşılan kuyum bilgisi),
│                               StubAiImageProvider, FalAiImageProvider (+ FalEditModels: model-başına istek profilleri), AiStudioOptions
├── Services/Images/          → ImageDecoder, WebpEncoding, ImageErrors (product ile paylaşılan görsel çekirdeği)
├── Services/Background/      → AiStudioJobRunner + AiStudioJobQueue (Hangfire), CreditExpirySweeper
├── Data/Configurations/      → CreditPackage/Lot/Transaction + AiStudioJob/Asset/Preset configs
└── Data/Seeders/             → CreditPackageSeeder, AiStudioPresetSeeder (12 küratörlü preset)

Api/Endpoints/    → AiStudio.cs, AiStudioCredits.cs, AiStudioPresets.cs

Angular/features/ai-studio/                 → create flow (iki mod), channel-picker, preset-picker, store, library
Angular/features/admin/subscription/subscription-view/credit-wallet/  → bakiye kartı + cüzdan (defter) + satın alma
```

### İki eksenli erişim modeli

AI Studio erişimi **iki bağımsız eksenin** kesişimidir:

1. **Modül flag'i** — `TenantModules.AiStudio = 1 << 5` ([TenantModules.cs:30](../src/backend/Domain/Subscriptions/TenantModules.cs)). Tenant'ın abonelik planının `EnabledModules`'ünde bu bayrak yoksa AI Studio'ya erişim yoktur (`CreateAiStudioJobCommand` ilk olarak `subscription.GetEffectiveModules().HasFlag(TenantModules.AiStudio)` kontrolü yapar → yoksa `AiStudio.Create.ModuleNotEnabled` / 403).
2. **Kredi bakiyesi** — modül açık olsa bile üretim için kredi gerekir (1 kredi = 1 varyasyon). Kredi cüzdanı abonelikten **tamamen bağımsızdır**.

> Modül = "AI Studio'ya erişim/görünürlük (planla açılır)". Kredi = "üretim hakkı (prepaid ayrı satılır)". İkisi de gerekir.

---

## 3. S1 — Kredi Cüzdanı & Prepaid Paketler

### Entity'ler ([Domain/AiStudio/Credits/](../src/backend/Domain/AiStudio/Credits/))

| Entity              | Tip                                                   | Sorumluluk                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| ------------------- | ----------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `CreditPackage`     | `BaseAuditableEntity<int>` (tenant'a bağlı **değil**) | Katalog şablonu. `Name`, `Credits`, `ValidityDays` (default 365), `Price` (USD, `HasPrecision(18,2)`), `IsActive`. `EffectivePricePerCredit` runtime hesaplanır (saklanmaz). SuperAdmin CRUD + soft-deactivate.                                                                                                                                                                                                                                                                                                                                                                                          |
| `CreditLot`         | `BaseAuditableEntity<int>`, `ITenantEntity`           | **Bakiyenin kaynağı.** Bir satın alma/promo/iade partisi. `InitialCredits`, `RemainingCredits` (asla < 0), `PurchasedAt`, `ExpiresAt`, `Status`, `Source`, `PackageNameSnapshot`, `UnitPriceSnapshot`, opsiyonel `PaymentId` (satın alma lot'ları için ilgili `Payment` satırına bağ; promo/manuel/iade lot'larında null). **`RowVersion` (rowversion)** ile eşzamanlı tüketimde lost-update koruması. Davranış: `ConsumeUpTo(amount)`, `Refund(amount)`, `Expire()`. (Kullanılabilirlik predikatı EF tarafından çevrilebilmesi için `CreditWalletService.ActiveLots` içinde sorgu olarak ifade edilir.) |
| `CreditTransaction` | `BaseAuditableEntity<int>`, `ITenantEntity`           | **Değişmez hareket defteri** (denetim izi). `LotId?`, `Type`, `Amount` (signed: + grant, − consume), `Reference` (korelasyon: job id / purchase id), `Description`. Tek mantıksal işlem birden çok lot'a dokunursa lot başına bir kayıt; `Reference` ile ilişkilenir.                                                                                                                                                                                                                                                                                                                                    |

**Enum'lar:** `CreditLotStatus { Active, Depleted, Expired }`, `CreditSource { Purchase, Promo, ManualAdjustment, Refund }`, `CreditTransactionType { Purchase, Consumption, Refund, Expiry, PromoGrant, ManualAdjustment }`.

### Cüzdan servisi — `IAiStudioCreditService` → `CreditWalletService`

Render hattının kullandığı seam ([Infrastructure/Services/AiStudio/CreditWalletService.cs](../src/backend/Infrastructure/Services/AiStudio/CreditWalletService.cs)):

- `ConsumeAsync(tenantId, amount, reference, ct)` — **FIFO**: en erken `ExpiresAt` lot'tan başlayarak düşer; gerekirse birden çok lota yayılır; her dokunulan lot için bir ledger kaydı; tek `SaveChangesAsync` (atomik). `DbUpdateConcurrencyException` → bounded retry (reload). Yetersiz bakiye → `Credit.Consume.InsufficientBalance`.
- `RefundConsumedAsync`'in **private primitifi** `RefundAsync(tenantId, amount, reference, ct)` (artık seam'de değil — `IAiStudioCreditService`'ten kaldırıldı; dışarıdan kimse çağırmıyordu): sabit miktar iade; ledger'a `Refund` hareketi (hâlâ kullanılabilen lota geri, yoksa yeni refund lot mint eder — `CreditTransaction.Lot` navigasyonu sayesinde mint+ledger tek `SaveChangesAsync` ile, ekstra transaction'a gerek yok).
- `RefundConsumedAsync(tenantId, consumeReference, refundReference, ct)` — **defter-otoriteli, idempotent iade.** `consumeReference` altındaki tüketimi `refundReference` altında önceden yapılmış iadelere karşı netler (signed `Amount` toplamı) ve yalnızca kalan borcu iade eder. Render hata yolu bunu kullanır: çağıran tarafça tutulan bir miktara (`CreditsCharged`) güvenmez — o alan defterden lag'leyebilir — ve iki kez çağrılsa net 0 olur, çift iade etmez.
- `GetBalanceAsync(tenantId, ct)` — toplam kalan kredi + en yakın expiry (`CreditBalanceDto`).

Açık DB-transaction yok; rowversion + tek-SaveChanges yeterli. Her işlem **kendi izole `DbContext`'inde** (taze DI scope, `IServiceScopeFactory`) koşar — cüzdan kendi kendine yeten bir transaction sınırıdır: `SaveChanges`'i yalnızca cüzdan entity'lerini yazar ve concurrency-retry'daki `ChangeTracker.Clear()` çağıranın (örn. arka plan runner'ının `job`'u) izlediği entity'lere asla dokunamaz.

### Expiry sweep — `CreditExpirySweeper` (Hangfire recurring job)

`ICreditExpirySweeper` → `CreditExpirySweeper`: `IgnoreQueryFilters()` ile tüm tenant'larda `Status==Active && ExpiresAt<now` lot'larını bulur, `Expire()` (kalan krediler için `Expiry` ledger kaydı), `Status=Expired`. **Hangfire recurring job** olarak çalışır (`Cron.Daily`, kayıt `Program.cs` → `UseAiStudioBackgroundJobs`) — eski per-instance `BackgroundService` yerine, böylece çoklu-instance'ta tek worker süpürür (çift `Expiry` kaydı riski kapanır). Açılışta bir kez de fire-and-forget tetiklenir (down iken lapse olan lot'ları yakalar); `[DisableConcurrentExecution]` bu açılış-tetikli koşunun bir recurring run'la (veya başka bir instance'ın koşusuyla) çakışmasını engeller. `SweepAsync` artık `CreditWalletService.RetryOnConcurrencyAsync` ile aynı tehlikeye (eşzamanlı `ConsumeAsync`/`RefundAsync` lot'un rowversion'ını değiştirir) karşı bounded retry (3 deneme, `ChangeTracker.Clear()`) yapıyor; retry tükenirse `CreditExpirySweepConcurrencyException` fırlatıp run'ı Hangfire dashboard'da failed olarak işaretliyor (sessizce atlamıyor). Sweep idempotent → Hangfire retry çift-forfeit yapamaz.

### Endpoint'ler — `/api/ai-studio/credits` ([AiStudioCredits.cs](../src/backend/Api/Endpoints/AiStudioCredits.cs))

| Method | Route                      | Policy                                           |
| ------ | -------------------------- | ------------------------------------------------ |
| GET    | `packages?activeOnly=`     | `.RequireAuthorization()`                        |
| POST   | `packages`                 | SuperAdmin                                       |
| PUT    | `packages/{id}`            | SuperAdmin                                       |
| POST   | `packages/{id}/set-active` | SuperAdmin                                       |
| POST   | `purchases`                | SuperAdmin (manuel kayıt, subscription-view'dan) |
| GET    | `balance/{tenantId}`       | TenantAdmin **veya** SuperAdmin                  |
| GET    | `ledger` (paged)           | TenantAdmin **veya** SuperAdmin                  |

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

## 4. S2 — Render Hattı Çekirdeği

### Uçtan uca akış (submit → render → kredi)

Kullanıcı "Üret"e bastığı andan görselin hazır olmasına kadar üç eşzamanlı katman çalışır: tarayıcı (submit + poll), senkron `createJob` (ön-kontrol + kuyruğa atma) ve arka planda Hangfire render hattı (asıl iş + **kredi tüketimi**).

> **Kredi ne zaman düşer?** Submit anında **DEĞİL.** `createJob` yalnızca bakiye **ön-kontrolü** yapar (yetmezse iş hiç başlamaz, 0 kredi gider). Asıl tüketim (`ConsumeAsync`) arka planda, **arka plan silme'den sonra, render'dan hemen önce** olur. Render herhangi bir adımda patlarsa kredi **iade** edilir (`RefundConsumedAsync`). Export/resize **0 kredi**.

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
     2. Preset geçerli mi? (recipe-reuse'da kaynaktan türetilir)
     3. ★ BAKİYE ÖN-KONTROL ★  maliyet = varyasyon × kanal_kredisi
          bakiye < maliyet → 'InsufficientBalance' (iş başlamaz)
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

> **`AwaitingSource = 6`** int değeri yüksek olsa da yaşam döngüsünde `Queued`'dan **önce** gelir. Create handler işi önce `AwaitingSource` olarak ekler; kaynak S3'e yazıldıktan **sonra** `MarkQueued()` ile `Queued`'a çevirir. Böylece **keyless (kaynaksız) bir Queued job asla oluşamaz** (aşağıdaki "empty-key" düzeltmesi). EF enum'u `int` sakladığı için bu üye **migration gerektirmedi**.

### Create akışı — `CreateAiStudioJobCommand` ([dosya](../src/backend/Application/AiStudio/Studio/Create/CreateAiStudioJobCommand.cs))

`ICommand<int>, ITenantScoped`. Zorunlu alanlar: `Source`, `FileName`, `VariationCount`, `PresetId`, **`Channel`** (yayın kanalı → oran/tier/kredi). Opsiyonel (ileri mod, `init`): `ShotType` (=`Auto`), `UserDirection` (serbest yön, ≤500), `SeasonalTheme`, **`SourceRecipeAssetId`** ("bu tarzda üret"). Endpoint'te `file` multipart gövdeden, kalan tüm skalerler query-string'den bağlanır. Sıra:

1. **Modül gate** — `TenantModules.AiStudio` flag'i (yoksa 403).
2. **Preset çözümleme (iki dal):**
   - **Normal job** — `PresetId` var mı + `IsActive` mi (yoksa 404 / 409).
   - **Recipe-reuse** (`SourceRecipeAssetId` set) — kaynak asset yüklenir (tenant-filter: kuyumcu yalnızca kendi render'ını tekrar üretebilir), preset **kaynağın `PresetKeySnapshot`'ından türetilir** (`IsActive` bilinçli kontrol edilmez — kullanıcı mevcut bir görünümü yeniden kullanıyor, canlı katalogdan seçmiyor); `PresetId` yok sayılır (0 geçilebilir).
3. **Bakiye ön-kontrolü** — maliyet = `VariationCount × AiStudioChannels.CreditCost(Channel)` (Social=1, Premium=2 — tek doğruluk kaynağı `AiStudioChannels`; render'da çekilen formülün aynısı). `balance.TotalCredits < cost` ise `InsufficientBalance` (fail-fast; gerçek tüketim render başında). Premium job'un Social maliyetiyle eksik-kontrol edilmesini de engeller.
4. Job'u **`AwaitingSource`** olarak ekle (Channel/ShotType/UserDirection[blank→null]/SeasonalTheme/SourceRecipeAssetId dahil) → SaveChanges (id'yi al; kaynak key'i job id'sini gömer).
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

0. **Plan kur (composer):** preset yüklenir; `AiStudioChannels.Definition(job.Channel)` ile kanal reçetesi **bir kez** çözülür (output size = `image_size`, tier, kredi maliyeti, `falOptions.ModelForTier(tier)` ile per-tier model). Recipe-reuse ise (`job.SourceRecipeAssetId`) kaynak asset'in `RecipeJson`'ı `RenderRecipe.FromJson` ile yüklenir (`IgnoreQueryFilters`; null/bozuk → normal taze örneklemeye düşer). `SceneBrief` (preset + kanal + adet + shotType + userDirection + seasonalTheme + reproduce) → `composer.Compose(brief)` → **N adet `RenderVariation{Prompt, Seed, RecipeJson}`**. Her biri `RenderSpec`'e map'lenir (ortak `ModelId`/`Width`/`Height` eklenir).
1. `StartValidating` → **keyless guard** (boş `SourceImageKey` ise `AiStudio.Render.SourceMissing` ile temiz fail) → `storage.GetExternalDownloadUrl` ile 15 dakikalık S3 presigned URL üretilir (sunucu indirmez).
2. `StartBackgroundRemoval` → `provider.RemoveBackgroundAsync(sourceUrl)` — fal.ai URL'i direk S3'ten çeker.
3. **Kredi tüketimi** (`ConsumeAsync`, `VariationCount × channelDef.CreditCost` = kanal-tier maliyeti) → `StartRendering(totalCredits)`.
   > `CreditWalletService` her işlemini **kendi izole `DbContext`'inde** çalıştırdığından, kredi çekimi runner'ın change-tracker'ına dokunmaz — `job` attach kalır ve baştan sona **tek referansla** taşınır (Complete'e kadar). Eski "consume sonrası `job` re-fetch" (paylaşılan-context'te `ChangeTracker.Clear()` detach koruması) workaround'u kaldırıldı.
4. `GenerateVariationsAsync([cleanedSource], specs)` → N varyasyon **eşzamanlı** render edilir (`Task.WhenAll`; her biri bağımsız bir fal kuyruğu turu, çıktı sırası = spec sırası, "ya hep ya hiç"), her spec kendi prompt/seed/size'ıyla bir çıktı. `PersistVariationsAsync` iki fazlı: **(1)** tüm varyasyonlar S3'e **eşzamanlı** yüklenir (`Task.WhenAll`, bağımsız PUT'lar, index hizalı `assetKeys`), **(2)** her `AiStudioAsset` satırı **sıralı** eklenir (EF `ChangeTracker` thread-safe değil; provenance: `ModelId`, `Seed`, `ComposedPrompt`, `RecipeJson`, `PresetKeySnapshot`, `Channel`, `Tier` — hepsi o varyasyonun plan girdisinden). Asset satırları bu metoddan sonra tek `SaveChanges`'te yazılır → kısmi yüklemede yarım DB satırı kalmaz. (Görsel girdi `IReadOnlyList<Stream>` seam'i: bugün tek temiz ürün; ileride stil-referansı / çoklu ürün aynı seam'den, provider değişikliği olmadan.)
5. `Complete`.

Hata yönetimi: `FailJobAsync` **taze scoped DbContext** ile reload eder (yarı-uygulanmış tracked değişiklikler bozmasın), ardından:

- **İade defterden** yapılır — `RefundConsumedAsync(ConsumeRef(id), RefundRef(id))`. `CreditsCharged` alanına bağlı değildir: tüketim commit olup job'un `CreditsCharged` yazımı (ayrı `SaveChanges`) düşmese bile doğru iade eder; idempotenttir.
- `FailureReason`'ı 1024'e truncate ederek yazar.
- **S3 prefix temizliği (best-effort):** `assets.DeleteJobAssetsAsync(tenantId, id, variationCount)` — başarısız denemenin yazdığı nesneleri (source + kısmi varyasyon yüklemeleri) deterministik aday anahtarlarla (`source.webp` + `0..n-1.webp`) `DeleteManyAsync` ile siler. DB satırları hiç commit olmadığından bu nesnelere başka kimse referans vermez. Fail-write'tan **sonra** ve **asla fırlatmadan** çalışır → işin `Failed` yazılmasını engelleyemez.

`EnsureSuccess(result, step)` başarısızlıkta `[{step}] {Error.Code}: {Error.DeveloperMessage}` fırlatır → bu metin `FailureReason`'a düşer (adım-etiketli teşhis).

### Asset — `AiStudioAsset` ([dosya](../src/backend/Domain/AiStudio/Studio/AiStudioAsset.cs))

`ITenantEntity`. Temel: `JobId`, `AssetKey` (tam S3 key), `VariationNumber` (1-based, 1..N — S3 key/dosya adı ve kullanıcıya gösterilen sıra). Tenant kütüphanesinin satırı.

**Per-varyasyon provenance (yaratıcı katmanla eklendi):** her varyasyonun KENDİ prompt/seed'i olduğundan bu alanlar job'da değil **asset'te** durur — `ModelId` (üreten model, ör. `fal-ai/nano-banana-2/edit`), `Seed` (iç/teknik; kuyumcuya gösterilmez), `ComposedPrompt` (≤2000), `RecipeJson` (yapılandırılmış tarif — recipe-reuse'in kaynağı), `PresetKeySnapshot` (preset sonradan rename/deactivate olsa da satır kendini açıklar), `Channel` + `Tier` (oran/maliyet denetimi), `SourceRecipeAssetId?` (bu varyasyon başka bir asset'in tarzında üretildiyse), `IsFavorite` (kütüphane "favoriler" filtresi).

---

## 5. Yaratıcı Katman — Preset · Kanal · Composer

> Sıfırdan tasarlanan yaratıcı katman. **İlke:** preset yalnızca **ana estetik yön** verir; tüm çeşitlilik/kuyum-zekası/guardrail tek beyinde (composer) toplanır. **İnsan içermeyen**, ürün kimliği birebir korunan, kanallar arası tutarlı görseller hedefi.

### 5.1 Preset modeli — `AiStudioPreset` + `PresetStyle` ([dosya](../src/backend/Domain/AiStudio/Studio/Presets/AiStudioPreset.cs))

Global katalog (tenant'a bağlı **değil**), SuperAdmin/seed yönetimli; soft-deactivate (`IsActive`). UI/katalog alanları: `Key` (kararlı, URL-safe, değişmez), `DisplayName`, `Description`, `Group` (`PresetGroup`), `SortOrder`, `IsActive`, opsiyonel `ThumbnailKey`.

**`PresetStyle` (value object — yalın "imza yön", düz kolonlar):**

- `Surface` — imza yüzey/zemin
- `Lighting` — imza ışık
- `Mood` — kısa stil/palet
- `Avoid` — presete-özel negatifler (evrensel insan-yok/kimlik-koru kuralları burada **değil** — composer guardrail'inde)
- `RecommendedChannels` (`IReadOnlyList<AiStudioChannel>`) — galeri "uygun preset öne çık" + tek-tık set (EF primitive collection → JSON kolon)

> **Eski şemadan atılanlar:** `BasePrompt`, `SceneIntent`, `CropSafety`, `NegativePack`, `PresetRenderProfile` value object'i ve `IPromptComposer`/`PromptComposer`. Temel cümleyi artık composer kurar; kırpma/negatif-alan kanal+rol işidir.

### 5.2 Kanal modeli — `AiStudioChannel` / `AiStudioChannels` ([dosya](../src/backend/Domain/AiStudio/Studio/AiStudioChannel.cs))

Kanal = "görseli **nerede** kullanacaksın" → oran + kalite **tier** (`AiImageTier` Social/Premium) + kredi. Görünümle (preset) **bağımsız eksen**. `AiStudioChannels` static tablosu **tek doğruluk kaynağıdır**: kredi ön-kontrol, tahsilat ve provider isteği (oran→`aspect_ratio`, tier→`resolution`) aynı tabloyu okur. (fal edit modellerinin **piksel boyut alanı yoktur** — W×H yalnızca orana ve tier'a çevrilir; §7.)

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

`Compose(SceneBrief) → IReadOnlyList<RenderVariation>` (N × `RenderVariation{Prompt, Seed, Framing, RecipeJson}`). Framing (`JewelryFraming`) hem prompt'un açılış cümlesine gömülü **hem de** yapısal alan olarak taşınır → runner onu asset'e **audit kolonu** (`AiStudioAsset.Framing`; görüntüleme/denetim için, library DTO'da da yüzeyler) olarak yazar. Ama reproduce **`RecipeJson`'ına konmaz** — recipe mood-only kalır; reproduce framing'i yeni job'a göre yeniden çeşitlendirir, pinlemez.

- **`TemplateSceneComposer`** (varsayılan, **LLM'siz, saf/deterministik**): aynı brief → aynı plan. Per-varyasyon seed = preset key'in kararlı FNV-1a hash'i + varyasyon index'i → reproducible + reviewable. **Asıl kazanım burada** ([dosya](../src/backend/Infrastructure/Services/AiStudio/TemplateSceneComposer.cs)).
- **`LlmSceneComposer`** (opsiyonel, gelecek dilim): aynı seam, brief'i LLM ile açar; aynı guardrail'leri kullanır (bypass edemez).

**`SceneBrief`** = { `PresetBrief` (composer'ın ihtiyacı olan preset alanları — entity yükleme bağımlılığı yok), `Channel`, `VariationCount`, `ShotType`, `UserDirection?`, `SeasonalTheme?`, `Reproduce?` (recipe-reuse) }.

### 5.4 `JewelryRenderRules` — paylaşılan kuyum bilgisi + guardrails ([dosya](../src/backend/Infrastructure/Services/AiStudio/JewelryRenderRules.cs))

Template + (gelecekteki) LLM composer'ın **ikisinin de** kullandığı static bilgi tabanı:

- **`Guardrails`** (sabit, her prompt'un **EN SONUNA** eklenir → sanitize edilmiş UserDirection'ı bile ezer): ürün kimliğini koru (metal tonu/taş rengi-sayısı-dizilimi/oran/form/kalınlık değiştirme; detay ekleme-silme); **insan/el/manken yok**; **AI içine yazı/logo/watermark yok**; fotorealist, yumuşak difüz ışık, kontrollü specular, yumuşatılmış (silinmemiş) yansıma, ürün net dominant hero. (İnsan-yok kuralı **nötr** ifade edilir; gerekçe asla görselde/kullanıcıda görünmez.)
- **`NormalizeDirection(userDirection)`** — serbest yönü prompt'a sokmadan önce yalnızca **normalleştirir**: boşlukları sadeleştirir (çok satırlı yön tek temiz cümle kalır, prompt yapısını bozamaz), boşsa null. **Kelime kara listesi yok** — çok dilli denylist kazanılamaz oyundur (Almanca/Çince "model ekle" her keyword filtresini geçer) ve yanlış güven verir. Asıl, **dilden-bağımsız** savunma: `Guardrails` (en sonda, modelin davranışını kısıtlar) + sağlayıcı `safety_tolerance`. (Eski TR+EN `[GeneratedRegex]` denylist kaldırıldı — birinci-sınıf destekli Almanca'yı bile kapsamıyordu.)
- **`MetalGuidance`** (sabit) — modele "**gördüğün** gerçek metale göre ışık sıcaklığını ve tamamlayıcı yüzey tonlarını uyarla (altın → sıcak, pırlanta/gümüş/beyaz → soğuk-temiz), ürünün gerçek metal rengini koru" der. **Keyword eşleştirme yok**: caller'dan gelen ton string'ini her dilde (altın/gold/Gold/金…) eşleştirmek, kaldırdığımız denylist ile aynı kazanılamaz oyun ve kanonik bir sözlüğü de yok. Model temizlenmiş ürünü zaten gördüğü için metal tonunu kendi çıkarır — dilden-bağımsız, ve yanlış tahminle yanlış sıcaklık dayatmaz. (Eski `metalTone` parametresi + TR/EN keyword dalları kaldırıldı — `ProductMetalTone` her zaman null geliyordu, yani ölü koddu.)
- **Çeşitlilik boyut havuzları** (`SurfaceTone`/`LightDirection`/`Depth`/`Palette`/`Effect` — her biri seed+salt ile bağımsız & deterministik örneklenir), **`SeasonalFlavor(theme)`**, **`FramingOpener(framing)`** (prompt açılış cümlesi — kamera açısı) + **`CompositionFor(channel, framing)`** (framing kadrajı — her framing kendi kamera açısını kodlar: flat-lay = overhead top-down, editorial = floating + drop shadow — dikey kanalda üst negatif alan; ikisi de bilinmeyen framing'de fırlatır, sessiz fallback yok), **`StableSeed(key)`** (FNV-1a).

### 5.5 Çeşitlilik motoru — kadrajlar + reproduce

**`JewelryFraming`** (dengeli set; tek preset → 4 gerçekten farklı ama aile-içi): `Hero` (temiz/sadık ¾), `FlatLay` (tepeden overhead), `Macro` (aşırı yakın), `Floating` (havada + gölge). ShotType pinliyse hepsi aynı framing'e gider (**aynı isim, birebir**: `Hero→Hero`, `FlatLay→FlatLay`, `Macro→Macro`, `Floating→Floating`); Auto'da öncelik sırası **kanala göre** belirlenir (`JewelryRenderRules.FramingOrderFor(channel)`).

> **JewelryFraming = AiStudioShotType eksi `Auto`.** Dört somut kadraj **aynı isimlerle** iki tipte yaşar: `AiStudioShotType` kullanıcı girdisidir (`Auto` + 4 kadraj; kontrat/DB/i18n tipi, kolayca değişemez), `JewelryFraming` ise tek bir varyasyonun somut kadrajıdır — `Auto` bu tipte **temsil edilemez**, yani bir varyasyon asla "Auto" olamaz ve prompt kurucu sessizce genel bir çekime düşemez. Eşleme aynı-isim olduğundan çeviri tablosu yok. Her framing'in hem `FramingOpener` (açılış cümlesi) hem `CompositionFor` metni **gerçek kamera açısını** taşır: `Hero` = ¾ açı hero, `Macro` = aşırı yakın makro, `FlatLay` = **tepeden (overhead) flat-lay**, `Floating` = **havada asılı ürün + yumuşak gölge**. (Önceden flat-lay/floating kadrajı prompt'a hiç yansımıyordu — pinlenen ShotType sessizce düşüyordu; düzeltildi.)
>
> **Auto deterministik + kanal-duyarlıdır — "rastgele çeşitlilik" değildir.** Kadrajı kanal belirler (görseli nerede kullanacağın = en değerli çekim önce gelir): satış yüzeyleri (`Ecommerce`/`Website`) hero ile başlar (Ecommerce'de hemen ardından makro detay), sosyal yüzeyler (`InstagramFeed`/`StoryReels`/`Square`) styled/editorial ile başlar (hero yine sette), `Magazine` editorial ile başlar. Hero hiç düşmez — pozisyonu kanala göre kayar. Aynı kanal+preset'te seed sabit → birebir tekrarlanabilir. Bu nedenle frontend `shotType.Auto` etiketi "çeşitli/varied" değil **"sistem seçer / system picks / System wählt"** der — söz fazla vermez.

**Reproduce (recipe-reuse "bu tarzda üret"):** `SceneBrief.Reproduce` set ise composer sahne boyutlarını (`SurfaceTone`/`Lighting`/`DepthOfField`/`Palette`/`Effect`) **kaynak tariften sabitler** (taze örneklemez) → yeni ürün aynı görünümü alır; çerçeveleme (framing) yine varyasyon başına **yeni job'a göre** değişir (faydalı açı çeşitliliği). `RenderRecipe` **tam olarak bu 5 mood boyutudur** — yapısal eksenler (preset/kanal/framing/sezon) bilinçli **saklanmaz**: reproduce onları yeni job'dan alır (kullanıcı oran/shot/preset kontrolünü korur), ayrıca preset & kanal zaten `AiStudioAsset`'in kendi kolonlarında (`PresetKeySnapshot`/`Channel`) — recipe'de tekrar değil. Tek tip serialize+parse → saklanan şekil ile okuyucu kilitli (rename'de sessiz kırılma olmaz; eski JSON'daki fazla anahtarlar parse'ta yok sayılır).

### 5.6 Preset kataloğu (12 — `AiStudioPresetSeeder`, idempotent)

Küratörlü 12 preset (eski 32 silindi). Makro = **rol** (preset değil); sezon = tek **Kampanya** preseti + `SeasonalTheme` alt-tema.

| Key                     | DisplayName            | Grup            |
| ----------------------- | ---------------------- | --------------- |
| `studio-white`          | Pure White Studio      | Ecommerce       |
| `studio-grey`           | Soft Grey Studio       | Ecommerce       |
| `studio-black-contrast` | Black Contrast         | Ecommerce       |
| `luxe-black-mirror`     | Luxury Black Mirror    | LuxuryEditorial |
| `luxe-velvet`           | Velvet                 | LuxuryEditorial |
| `luxe-silk`             | Champagne Silk         | LuxuryEditorial |
| `luxe-golden-warm`      | Golden Hour            | LuxuryEditorial |
| `natural-marble`        | Marble                 | NatureOrganic   |
| `natural-wood`          | Natural Wood           | NatureOrganic   |
| `natural-floral`        | Floral Romance         | NatureOrganic   |
| `campaign-occasion`     | Campaign / Special Day | Seasonal        |
| `social-pastel`         | Pastel & Colour        | SocialMedia     |

**`SeasonalTheme`** (Kampanya alt-teması): `GeneralGift`(default) · `Religious` · `Bridal` · `Winter` · `Valentines` · `MothersDay` · `Autumn`. **Otomatik seçim YOK** (tarih yalnızca UI sıralaması); seçilmezse `GeneralGift` (din/tarih iddiası yok); hicri-takvim bağımlılığı yok.

> `PresetGroup` enum'u 5 değer içerir (`Ecommerce`, `SocialMedia`, `LuxuryEditorial`, `NatureOrganic`, `Seasonal`). Makro bilinçli olarak **grup değildir** — herhangi bir preset içinde uygulanan kesişen bir **varyasyon kadrajıdır** (`JewelryFraming.Macro` / `AiStudioShotType.Macro`); preset'i olmayan bir grup yalnızca boş bir kova olurdu.

### 5.7 Endpoint'ler — `/api/ai-studio/presets` ([AiStudioPresets.cs](../src/backend/Api/Endpoints/AiStudioPresets.cs))

GET `?activeOnly=` (authenticated) · POST / PUT `{id}` / POST `{id}/set-active` (SuperAdmin). Preset DTO'su `RecommendedChannels`'ı da projeksiyon eder (galeri öne-çıkarma). Kanal kataloğu ayrı: `GET /api/ai-studio/channels` (§5.2 → `AiStudioChannelDto`, read-only, tüm roller).

---

## 6. S4 — Kütüphane, Export, Favori & Ürüne Bağlama

Endpoint'ler `/api/ai-studio` altında ([AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs)), grup `SecurityExtensions.CanManageStorePolicy` (TenantAdmin **+** StockOfficer; StockOfficer yalnızca `link`'te kendi mağazasına kısıtlı):

| Method | Route                              | İş                                                                                                       |
| ------ | ---------------------------------- | -------------------------------------------------------------------------------------------------------- |
| POST   | `jobs`                             | Render işi kuyruğa al (multipart `file` + query skalerleri; §4) — `[FromForm]` → `.DisableAntiforgery()` |
| GET    | `channels`                         | Yayın kanalı kataloğu (oran/tier/kredi) — `AiStudioChannelDto`                                           |
| GET    | `jobs/{id}`                        | İş durumu + varyasyon URL'leri (`AiStudioJobDto`)                                                        |
| GET    | `library` (paged)                  | Tenant'ın varyasyon kütüphanesi (`AiStudioLibraryItemDto`; `favoritesOnly` filtresi)                     |
| GET    | `assets/{id}/download?format=`     | Varyasyonu (opsiyonel resize) indir — **0 kredi**                                                        |
| DELETE | `assets/{id}`                      | Kütüphaneden sil                                                                                         |
| PUT    | `assets/{id}/favorite?isFavorite=` | Favori işaretle/kaldır (idempotent; no-op guard) — `SetAiStudioAssetFavoriteCommand`                     |
| POST   | `assets/{id}/link?productId=`      | Varyasyonu ürünün galerisine kopyala — **0 kredi** (mevcut `ProductImage` reuse)                         |

**Export formatları** — `AiStudioExportFormat`: `Original`, `Web2048`, `Web1024`, `Social1080`, `Preview512`, `Thumbnail256` (6 boyut, resize 0 kredi).

**Favori** — `AiStudioAsset.IsFavorite` + `PUT favorite` (hedef-durum, toggle değil → retry/sıra-bağımsız güvenli) + `GetAiStudioLibraryQuery.FavoritesOnly` (`.WhereIf`). Kütüphane cache'lenmediği için invalidation yok.

**Recipe-reuse ("bu tarzda üret")** — kütüphanedeki bir görselin tarzını yeni ürüne uygulama. Kullanıcı tetikler: library item → `recipeFrom` query + thumb state ile create sayfasına gider; create `SourceRecipeAssetId` geçer; backend preset'i kaynaktan türetir, composer görünümü sabitler (§4, §5.5). Ekstra endpoint yok — mevcut `jobs` create akışını kullanır.

**Frontend** ([library/ai-studio-library.ts](../src/angular/src/app/features/ai-studio/library/ai-studio-library.ts)): paged galeri, per-item indirme menüsü (6 boyut), sil (`ConfirmDialogHelper`), ürüne bağla (autocomplete dialog), **favori yıldız overlay'i** (optimistic — TableState'in per-item patch'i olmadığı için `favoriteOverrides` Map signal'i) + "favoriler" filtre butonu, **"bu tarzda üret"** butonu (router.navigate → create). İndirme `HttpClient` blob ile yapılır (auth cookie taşınsın diye; NSwag binary taşıyamıyor), sonra tarayıcıda kaydet.

---

## 7. S5 — Görsel Sağlayıcı (Stub + fal.ai)

`IAiImageProvider` seam ([dosya](../src/backend/Application/Common/Interfaces/AiStudio/IAiImageProvider.cs)): `RemoveBackgroundAsync(imageUrl)` (URL-in/stream-out) + `GenerateVariationsAsync(imageInputs, specs)` — **her spec için bir çıktı** (her spec kendi composed prompt'u + seed'i taşır; `ModelId`/`Width`/`Height` spec'ler arası ortak). `imageInputs` modelin `image_urls` dizisidir: bugün tek temiz ürün; aynı seam ileride stil-referansı / çoklu ürün taşır.

| Impl                  | Ne zaman                               | Davranış                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| --------------------- | -------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `StubAiImageProvider` | **Default** (`AiStudio:Provider=Stub`) | Deterministik placeholder. `RemoveBackgroundAsync` presigned URL'den indirir, `GenerateVariationsAsync` spec başına deterministik hue/brightness/contrast kayması uygular.                                                                                                                                                                                                                                                                       |
| `FalAiImageProvider`  | `AiStudio:Provider=FalAi` + key        | Gerçek fal.ai queue API: **tier başına config'le sürülen edit modeli** (varsayılan `fal-ai/nano-banana-2/edit`; `ModelForTier`) + BiRefNet v2 (arka plan). `RemoveBackgroundAsync` presigned URL'i direk `image_url` field'ına koyar — sunucu byte'a dokunmaz. Variations için temiz stream base64 data URI olarak `image_urls`'e gönderilir (S3'te saklanmadığı için URL yolu yok); her spec'in istek gövdesi **model-başına profil** ile şekillenir (aşağı). |

**Model-başına istek profilleri** — `FalEditModels.cs` ([dosya](../src/backend/Infrastructure/Services/AiStudio/FalEditModels.cs)). fal modelleri queue protokolünü ve `{ images: [{ url }] }` yanıt şeklini paylaşır ama **istek şemaları farklıdır**, dolayısıyla tek bir sabit payload hepsine uymaz. Provider model-agnostiktir; gövdeyi `IFalEditModel` seam'i kurar (`FalEditModelResolver` config'teki model id'sine göre profili seçer — yenisi = tek profil eklemek):

| Profil | `image_urls` | Oran | Boyut | Determinizm/Moderasyon |
| ------ | ------------ | ---- | ----- | ---------------------- |
| **`NanoBananaEditModel`** (`nano-banana*`) | ✓ | `aspect_ratio` (kanal oranı → en yakın enum) | `resolution`: Premium→`2K`, Social→`1K` | `seed` + `safety_tolerance` (live config) |
| **`MaiImageEditModel`** (`mai-image*`) | ✓ | `aspect_ratio` (4:5 yok → en yakın `3:4`) | yok (model kendi seçer) | yok — sunucu-tarafı, ayarlanamaz moderasyon |

> **Kritik düzeltme:** Eskiden tüm modellere tek payload'da `image_size {w,h}` gönderiliyordu — **fal'da iki modelde de böyle bir alan yok**; fal sessizce yok sayıyordu, yani render'lar kanal oranı yerine modelin **varsayılanında (1K, "auto")** çalışıyordu. Artık Nano `resolution`/`aspect_ratio`, MAI yalnız `aspect_ratio` alır; MAI'ye geçersiz alan göndermek de (422 "could not process") ortadan kalkar.

**DI seçimi** ([DependencyInjection.cs:46-71](../src/backend/Infrastructure/DependencyInjection.cs)): `AiStudio:Provider=FalAi` ise key zorunlu (yoksa startup'ta exception); `AddHttpClient` ile typed client (120 sn timeout, `Authorization: Key {apiKey}`). Submit POST **bilerek retry edilmez** (bir network blip ikinci, faturalanan render yaratmasın). Aksi halde `StubAiImageProvider`.

**Konfig** — `AiStudioOptions` ([dosya](../src/backend/Infrastructure/Services/AiStudio/AiStudioOptions.cs)): `Provider`, `FalAi.{BaseUrl, ApiKey, SocialModelId, PremiumModelId, BackgroundRemovalModelId, PollIntervalSeconds, PollTimeoutSeconds, SafetyTolerance}`. **Edit modeli tier başına** seçilir (`ModelForTier` → Social/Premium; varsayılan ikisi de `fal-ai/nano-banana-2/edit`) — gizli global default yoktur, model tamamen config'ten gelir. **`ApiKey` secret'tir** — `src/backend/.env` dosyasında `AiStudio__FalAi__ApiKey` olarak tutulur (DotNetEnv ile yüklenir, git-ignored; prod'da gerçek env değişkeni override eder). Asla appsettings'e yazılmaz, asla commit edilmez.

---

## 8. Görsel Depolama & CDN

`IAiStudioAssetService` → `AiStudioAssetService` ([dosya](../src/backend/Infrastructure/Services/AiStudio/AiStudioAssetService.cs)). S3-backed.

- **Key şeması:** `{prefix}/{tenantId}/{jobId}/source.webp` ve `.../{index}.webp`. Prefix: `aws.S3.AiStudioKeyPrefix` (default `ai-studio`).
- `UploadSourceAsync` — paylaşılan `ImageDecoder` ile validate + normalize (EXIF-strip), `WebpEncoding.EncodeResizedAsync` ile **Q90 + 2048px cap** (`WebpEncoding.SourceMaxDimension`; product source ile birebir aynı standart; eski Q95 + resize-yok yerine). Böylece frontend'siz direct API upload'larda çok-megapiksel kaynak fal.ai'a gönderilmez (sağlayıcı zaten ~2MP'de çalışıp küçültüyor). `UploadVariationAsync`, `DownloadResizedAsync` (`WebpEncoding.EncodeResizedAsync`, Q85), `PutAsync`. `DownloadAsync` **private** — sadece `DownloadResizedAsync` tarafından kullanılır.
- **Paylaşılan görsel çekirdeği:** decode/validate/encode mantığı `Infrastructure/Services/Images/` altında (`ImageDecoder`, `WebpEncoding`) — `ProductImageService` ile bire bir aynı kod yolu, tekrar yok.
- **Hata teşhisi:** `PutAsync` hataları `AiStudioErrors.StorageFailed(operation, exception)` döner → S3 nedeni (`AccessDenied` vs `NoSuchKey` vs `ArgumentException`) `failureReason`'da görünür (self-diagnosing; sunucu log'u gerekmez).
- **URL'ler:** `GetAssetUrl` → CloudFront imzalı URL (browser teslimi, CDN caching — bkz. [IMAGE-MANAGEMENT.md](IMAGE-MANAGEMENT.md)). `GetExternalDownloadUrl` → 15 dakika TTL'li S3 presigned GET URL (fal.ai gibi harici servisler için; CF'ten bağımsız, her ortamda çalışır).

---

## 9. Cross-Cutting

- **Güvenlik:** Job/channels/library/download/favorite/link → `CanManageStorePolicy` (TenantAdmin **+** StockOfficer; StockOfficer yalnızca `link`'te kendi mağazasına kısıtlı, gerisi tenant-scoped). Paket/preset CRUD → `SuperAdminPolicy`. Bakiye/defter → `TenantAdminOrSuperAdminPolicy`. Tenant izolasyonu global query filter ile otomatik. `[FromForm]` create endpoint'i `.DisableAntiforgery()` (SameSite=Lax + CORS ile CSRF). **`/hangfire` dashboard** sadece SuperAdmin (`SuperAdminDashboardAuthorizationFilter`).
- **Cache:** `CacheTags.cs`'te `CreditWallet`, `CreditPackages` (+ preset tag'i). Consume/purchase/refund → ilgili tag invalidate. Tenant-scoped query'ler `t:{tenantId}:{key}` prefix alır.
- **Lokalizasyon:** Hata kodları + statik UI etiketleri 6 dosyada (`AppTranslations.{tr,en,de}.json` + `i18n/{tr-TR,en-US,de-DE}.json`). DB içeriği (paket adı, preset DisplayName/Description) lokalize **edilmez**.
- **Frontend routing/menü:** `app.routes.ts` → `/ai-studio` lazy `aiStudioRoutes` (root = create, `/library`). `menu-items.ts` → `nav.aiStudio` girişi.

---

## 10. Veritabanı

6 migration ([Data/Migrations/](../src/backend/Infrastructure/Data/Migrations/)):

| Migration                                      | Tablolar / Değişiklik                                                                                                                                                                                                                                                                                                                                                                                                                 |
| ---------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `20260601060341_AddAiStudioCredits`            | `CreditPackages`, `CreditLots` (rowversion + FIFO index), `CreditTransactions`                                                                                                                                                                                                                                                                                                                                                        |
| `20260601080054_AddAiStudioJobs`               | `AiStudioJobs`, `AiStudioAssets`                                                                                                                                                                                                                                                                                                                                                                                                      |
| `20260601132042_AddAiStudioPresets`            | `AiStudioPresets`                                                                                                                                                                                                                                                                                                                                                                                                                     |
| `20260602111418_AddPaymentPurpose`             | `Payments` tablosuna `Purpose` kolonu (NOT NULL, default 0=`Subscription` → mevcut satırları backfill). Kredi satın almayı tek `Payment` para defterine taşır.                                                                                                                                                                                                                                                                        |
| `20260628043843_AddAiStudioRenderMetadata`     | Yaratıcı katman metadata: `AiStudioJobs` → `Channel`/`ShotType`/`SeasonalTheme?`/`UserDirection`/`SourceRecipeAssetId?`; `AiStudioAssets` → `ModelId`/`Seed`/`ComposedPrompt`/`RecipeJson`/`PresetKeySnapshot`/`Channel`/`Tier`/`SourceRecipeAssetId?`/`IsFavorite`.                                                                                                                                                                  |
| `20260628082548_RebuildAiStudioCreativeLayer`  | Preset şeması yeniden: `BasePrompt` + job `ComposedPrompt` drop; `SceneIntent→Surface`, `NegativePack→Avoid`, `CropSafety→MetalAffinity` (int pun) rename; `Mood` + `RecommendedChannels` (JSON) ekle. **Pre-prod reset:** AI Studio prod'da hiç çalışmadığı için asset→job→preset satırları silinir (FK-safe; eski 32-preset + dev render'lar atılır, 12-preset seeder temiz başlar). **Kredi cüzdanı/defter tabloları dokunulmaz.** |
| `20260628160432_RemoveMetalAffinityFromPreset` | `AiStudioPresets.MetalAffinity` kolonu kaldırıldı. Gerekçe: ürünün gerçek metalini bilmeden preset bazlı sıcak/soğuk ışık tahmini yanlıştı; composer `MetalGuidance` artık modelin **gördüğü** ürün metaline göre ışığı uyarlar (preset affinity yok).                                                                                                                                                                                |
| `20260630173552_AddAiStudioAssetFraming`       | `AiStudioAssets` → `Framing` (nullable int enum) kolonu. Her varyasyonun somut kadrajını (`JewelryFraming`: Hero/FlatLay/Macro/Floating) görüntüleme/denetim için saklar; eski satırlar `NULL`. Reproduce `RecipeJson`'ı mood-only kalır (framing pinlenmez).                                                                                                                                                                          |

> **Kanal modeli (`AiStudioChannels`) bir tablo değildir** — kod-içi static bir reçete tablosudur (oran/tier/kredi). Migration gerektirmez; job/asset'te yalnızca `Channel` enum'u (int) saklanır.

`IApplicationDbContext`: `CreditPackages`, `CreditLots`, `CreditTransactions`, `AiStudioJobs`, `AiStudioAssets`, `AiStudioPresets` DbSet'leri. Seeder'lar `DatabaseSeeder`'da kayıtlı (`CreditPackageSeeder`, `AiStudioPresetSeeder`).

> **Hangfire tabloları EF migration'a dahil değildir.** Hangfire kendi `[HangFire]` şemasını uygulama DB'sinde ilk açılışta otomatik kurar (`PrepareSchemaIfNecessary`). DDL izni gerektirir (prod'da DB sahibi siz olduğunuz için sorun yok).

---

## 11. Kapsam Tamamlanma Durumu

Faz 1'in tüm dikey dilimleri kod olarak tamamlanmıştır.

| Dilim                        | İçerik                                                                       | Durum |
| ---------------------------- | ---------------------------------------------------------------------------- | ----- |
| **S0** Orchestration         | Hangfire (SQL-backed): durable render + dashboard + recurring expiry sweep   | ✅    |
| **S1** Kredi cüzdanı         | Entity'ler, FIFO servis, expiry sweep, endpoint'ler, seeder, frontend cüzdan | ✅    |
| **S2** Render hattı          | Job lifecycle, runner, storage, create akışı                                 | ✅    |
| **S3** Preset                | Entity + profil, gruplar, seeder, CRUD endpoint'leri, picker                 | ✅    |
| **S4** Kütüphane/export/link | Listele/sil/indir (6 format)/ürüne bağla + frontend                          | ✅    |
| **S5** Gerçek fal.ai         | `FalAiImageProvider`, options/secrets, config ile geçiş                      | ✅    |
| **S6** Frontend feature      | Create flow, preset picker, progress, kütüphane, cüzdan                      | ✅    |

### Yaratıcı katman yeniden tasarımı (jewelry AI image creation #1 hedefi)

Orijinal Faz 1'in üstüne, render/yaratıcı katmanı sıfırdan yeniden tasarlandı (build+lint 0/0; 2 migration uygulandı):

| Dilim                                              | İçerik                                                                                                                                                                                                            | Durum |
| -------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----- |
| Metadata + kanal + provider                        | `AiStudioChannel`/tablosu, per-asset provenance (`RecipeJson` dahil), `SeasonalTheme`, per-tier model config, provider N-görsel + model-başına istek profilleri (`FalEditModels`: Nano `resolution`/`aspect_ratio`, MAI yalnız `aspect_ratio`)                                                                    | ✅    |
| Yalın preset + composer                            | Yeni `PresetStyle` şeması, 12 küratörlü preset, `ISceneComposer`/`TemplateSceneComposer` + paylaşılan `JewelryRenderRules` (kuyum zekası + çeşitlilik + roller + guardrails + sanitize); `PromptComposer` silindi | ✅    |
| İki UX modu + create                               | Tek-tık + ileri mod, kanal/seasonal girişi, kanal-tier kredi, channel-picker                                                                                                                                      | ✅    |
| Favori                                             | `IsFavorite` + endpoint + `favoritesOnly` filtre + optimistic overlay                                                                                                                                             | ✅    |
| Recipe-reuse ("bu tarzda üret")                    | `RenderRecipe` + `SceneBrief.Reproduce` (composer görünümü sabitler), kaynaktan preset türetme, "bu tarzda üret" akışı                                                                                            | ✅    |
| Overlay · görsel-referans · model A/B · çoklu-ürün | Bilinçli **ERTELENDİ** → §12 (future)                                                                                                                                                                             | ⏸️    |
| `LlmSceneComposer`                                 | Opsiyonel; aynı seam + aynı guardrails (gelecek)                                                                                                                                                                  | ⏸️    |

---

## 12. Bilinçli Kapsam Kararları

Faz 1'de **bilerek yapılmayan**, sonraki bir ihtiyaç ortaya çıkana kadar gerekmeyen tasarım kararları. Bunlar bekleyen iş değildir.

- **Otomatik ödeme gateway'i yoktur ve olmayacaktır** (ürün kararı). Kredi satın alma manuel/elden tahsilattır: SuperAdmin subscription-view ekranından kaydeder → tek `Payment` satırı (`Purpose = CreditPurchase`, `Amount = package.Price`, abonelik ödemeleriyle simetrik `PaymentMethod` [`Manual`/`BankTransfer`/`CreditCard`] + opsiyonel `TransactionReference`) + ona bağlı `CreditLot` (`PaymentId`) + `Purchase` kredi-ledger kaydı. **Üçü tek transaction'da yazılır** (`BeginTransactionAsync` → all-or-nothing; yarıda çökme parasız kredi / kredisiz para bırakmaz). **Idempotency:** `TransactionReference` verilirse `Payments(TenantId, TransactionReference)` filtered unique index + ön-kontrol çift tahsilatı engeller (`Credit.Purchase.DuplicateReference` / 409). Para tek `Payment` defterinde (abonelik ödemeleriyle aynı tablo); `SubscriptionPeriodId` null olduğu için abonelik ödeme geçmişine sızmaz.
- **Çökme sonrası auto-resume yoktur** (tasarım tercihi). Worker render ortasında çökerse iş baştan devam ettirilmez; re-entrancy guard onu `AiStudio.Render.Interrupted` ile temiz kapatır ve çekilen krediyi iade eder, tenant yeniden oluşturur. Kredi güvenliği, parça-state'ten resume karmaşıklığına tercih edilmiştir.
- **Kalıcı orphan-sweep background job yoktur** (bilinçli — _accept + observe_). Hata yolu nesneleri kaynakta siler (`DeleteJobAssetsAsync`, best-effort); geriye yalnızca delete'in kendisi de başarısız olursa nadir, **sadece-maliyet** bir artık kalır. Bu artıklar aktif kurtarılmaz; tüm best-effort silmeler `IObjectStorage.DeleteManyAsync` choke-point'inden geçer ve orada `StorageDeletionsFailed` OpenTelemetry sayacı ile gözlenir/alert edilir (kapsama çağırana bağlı değil). (Eski yarım `OrphanedS3Image` tablo+retry altyapısı kaldırıldı — ürün ve AI tarafı artık aynı metrik duruşunda.) Periyodik reconciliation gerçek artık birikimi kanıtlanırsa — tercihen tüm modüller için tek bir iş olarak — eklenir; o zaman bu metrik tablo yerine geçer.
- **Yazı bindirme (text overlay) — şimdilik bilinçli olarak ERTELENDİ (future).** Temiz, kanal-boyutlu, export-hazır görsel zaten asıl çıktıdır; metin yerleşimini Canva/Photoroom zaten iyi yapar ve **kötü bir overlay markayı görselden daha çok yıpratır** (net zararlı). Yapılırsa **akıllı-şablon** yöntemiyle yapılır (Photoroom'un da yaptığı), **serbest sürükle-bırak editör DEĞİL**: (1) export anında ImageSharp ile render — **non-destructive, 0 kredi**, temiz master saklı, üretimden bağımsız (her render'a uygulanabilir); (2) overlap'a karşı alt/üst **kenar bandı + gradient scrim**, ürün merkezde kalır, band kenarda; (3) 2-3 **küratörlü font** (gömülü), boyut **otomatik banda sığar** (taşma imkânsız); (4) **preset renk** + scrime göre otomatik kontrast; (5) birkaç akıllı şablon (alt marka şeridi, üst köşe indirim rozeti). İçerik kapsamı (marka / fiyat-indirim / serbest metin) yapım anında netleştirilir.
- **Referans — "bu tarzda üret" (recipe-reuse) YAPILDI; görsel-referans + model A/B future.** Recipe-reuse: beğenilen kütüphane görselinin `RecipeJson`'ı (sahne/ışık/zemin/palet) yeni ürüne uygulanır — `SceneBrief.Reproduce` ile composer bu boyutları **sabitler**, rol/çerçevelemeyi çeşitlendirir; preset kaynaktan türetilir; tek görsel girdi. **Ertelenenler:** (a) **görsel-referans** — referans görseli provider'a 2. `image_urls` olarak geçirip sahne/ışık/palet'i ondan almak (ürün kimliğini ALMADAN); çoklu-görsel modeli gerektirir (Premium=Nano Banana 2 destekli, Social tier modeli A/B'ye bağlı). (b) **model A/B** — Social tier için ucuz model (ör. mai-2.5) ↔ nano-banana-2 karşılaştırması; config `SocialModelId`/`PremiumModelId` zaten per-tier sürülebilir, A/B ölçümü ileride.
- **Çoklu-ürün kompozisyonu — bilinçli olarak ERTELENDİ (future).** N ürün yüklenir → her biri arka plan silinir → hepsi çok-görsel modele → "bu parçaları [preset] sahnesinde şık kompoze et, her birinin kimliğini koru". Provider seam (`GenerateVariationsAsync` `IReadOnlyList<Stream>` alır) **zaten hazır** → ileride sıfır-rework eklenir. Ertelenme gerekçesi: özelliğin tüm değeri modelin N farklı parçayı **her birinin kimliğini koruyarak** güvenilir kompoze edip edemediğine bağlı — bu yalnızca gerçek render'larla (kuyumcunun değerlendireceği) doğrulanır, daha çok kodla değil; tam multi-upload UX'i önce kurmak, kimlikler birbirine karışırsa boşa iş olur. nano-banana-2 (Premium) çok-görsel destekli; Social tier modeli A/B'ye bağlı.
- **Kanal-duyarlı Auto kadraj sıralaması — YAPILDI.** Auto modunda kadraj önceliği artık kanala göre (`JewelryRenderRules.FramingOrderFor`): satış kanalları hero+makro önce, sosyal styled/editorial önce, dergi editorial önce (§5.5). Önceki kanal-kör sabit sıra kaldırıldı.
- **Çıktı-kalitesi değerlendirme döngüsü — future (north-star'ın ölçüm ayağı).** "Dünyanın en iyi jewelry AI görsel üreticisi" hedefi yalnızca **gerçek render kalitesi ölçülürse** kanıtlanabilir; pipeline'ın yeşil olması yeterli değil. İleride: (a) kuyumcu geri-bildirim sinyali (favori/indir/ürüne-bağla zaten proxy metrik — bunları kalite skoruna bağla), (b) preset/kanal/model başına kazanan-varyasyon istatistiği (asset provenance: `PresetKeySnapshot`/`Channel`/`Tier`/`ModelId` zaten kayıtlı → kör nokta yok), (c) model A/B'yi (yukarıda) bu metrikle sürmek. Önce sinyal toplanır, sonra composer/model kararları veriyle ayarlanır — tahminle değil.

---

## 13. Konfigürasyon Referansı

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

**Frontend** — [features/ai-studio/](../src/angular/src/app/features/ai-studio/), [features/admin/subscription/subscription-view/credit-wallet/](../src/angular/src/app/features/admin/subscription/subscription-view/credit-wallet/)

**Plan** — [plans/2026-06-28-ai-studio-render-slice-1.md](superpowers/plans/2026-06-28-ai-studio-render-slice-1.md), [plans/2026-06-28-ai-studio-render-slice-2-creative-layer.md](superpowers/plans/2026-06-28-ai-studio-render-slice-2-creative-layer.md)
