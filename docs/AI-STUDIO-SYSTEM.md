# AI Studio Sistemi

Tek bir ürün fotoğrafından yaratıcı yöne (`CreativeDirection`) dayalı görsel varyasyonlar üreten, prepaid
kredi ile satılan AI+ modülü: kredi cüzdanı (decimal), Hangfire render hattı, DB-seed'li 10 yaratıcı yön
(+ gizli `auto`), kanal ekseni, vision-LLM plan katmanı, fal.ai/kie.ai sağlayıcıları, tenant kütüphanesi
ve küratörlü İlham Galerisi.

> **Görsel üretim standardı** (kanıt tabanı, model seçimi, girdi çekimi, yaratıcı kurallar):
> [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md). **Bu doküman o standardın
> implementasyonudur.** Değişiklik tarihçesi git log'unda — burada yalnız bugünkü hâl yazılıdır.

**Hedef:** .NET 10 / C# 14 / Angular 22 · **Son güncelleme:** 2026-08-16

## İçindekiler

[1 Kapsam](#1-kapsam) · [2 Mimari](#2-mimari) · [3 Kredi Cüzdanı](#3-kredi-cüzdanı) ·
[4 Render Hattı](#4-render-hattı) · [5 Yaratıcı Katman](#5-yaratıcı-katman) ·
[6 Kütüphane & Export](#6-kütüphane--export) · [6.1 İlham Galerisi](#61-i̇lham-galerisi) ·
[7 Görsel Sağlayıcı](#7-görsel-sağlayıcı) · [8 Depolama & CDN](#8-depolama--cdn) ·
[9 Cross-Cutting](#9-cross-cutting) · [10 Veritabanı](#10-veritabanı) · [11 Konfigürasyon](#11-konfigürasyon) ·
[12 Kapsam Dışı Kararlar](#12-kapsam-dışı-kararlar) · [13 Dosya Haritası](#13-dosya-haritası) ·
[14 Ticari Model](#14-ticari-model)

---

## 1. Kapsam

| Yetenek | Karşılık |
| --- | --- |
| Upload | `POST /api/ai-studio/jobs` (multipart) + frontend WebP ön-sıkıştırma (`compressImageToWebp`) |
| Ürün yolu | `POST jobs/from-product` (JSON) — kaynak mevcut `ProductImage`, sunucuda kopyalanır; tür kategoriden otomatik |
| Iterate-edit | `POST jobs/edit` — bitmiş varyasyon + TEK talimat → tek düzenlenmiş varyasyon; kanal/tür/ücret kaynaktan miras |
| Print/4K | `POST jobs/upscale` — bitmiş varyasyon AYNEN piksel büyütülür (~4K uzun kenar, SeedVR2); asla yeniden üretim; sabit 1 kredi |
| Kalite doğrulama | `AiStudioAssetService.UploadSourceAsync` (paylaşılan `ImageDecoder` + `WebpEncoding` Q90/EXIF-strip) |
| Yaratıcı yön | `CreativeDirection` kataloğu (10 somut sunum + gizli `auto`) — donmuş sahne değil, gevşek bir "dünya" |
| Arka plan temizleme | `IAiImageProvider.PrepareSourceAsync` (BiRefNet — **varsayılan KAPALI**) |
| Çoklu varyasyon | `GenerateVariationsAsync` (1–4, `ICreativeSetPlanner`'ın job-başına planı) |
| Export | 6 boyut, **0 kredi** (`AiStudioExportFormat`) |
| Kredi | Lot + ledger cüzdanı (**decimal**), FIFO tüketim/iade/expiry |

**Kapsam dışı (sonraki fazlar):** içerik/caption üretimi, batch üretim, marka kiti, kampanya motoru, reel/video.

---

## 2. Mimari

```
Domain/AiStudio/
├── Credits/          → CreditPackage, CreditLot, CreditTransaction (decimal), CreditGrant, CreditErrors
└── Studio/
    ├── AiStudioJob, AiStudioJobStatus, AiStudioJobKind, AiStudioAsset, AiStudioExportFormat, AiStudioErrors
    ├── AiStudioChannel (+AiStudioChannels tablosu), AiImageTier, JewelryType, MetalColour, AngleFreedom
    ├── Directions/     → CreativeDirection, CreativeDirectionErrors
    ├── Inspirations/   → AiStudioInspiration, AiStudioInspirationFavorite, AiStudioInspirationErrors
    └── Events/         → AiStudioAssetEvent(+Type), AiStudioAssetEventOccurred

Application/
├── Common/Interfaces/AiStudio/  → IAiStudioCreditService, IAiImageProvider, IAiStudioAssetService,
│                                  IAiStudioJobQueue, ICreditExpirySweeper, ISceneComposer,
│                                  ICreativeSetPlanner, IPlannerClient
└── AiStudio/
    ├── Credits/     → Purchase, Grant, CreditPackages (CRUD), GetBalance, GetLedger
    ├── Stats/       → GetAiStudioLikeStatsQuery (SuperAdmin beğeni analitiği)
    └── Studio/      → Create, GetJob, GetAsset, Library, Download, Delete, Link, Favorite, ProductChanged,
                       Channels, Directions (Get/SetActive/Thumbnail), Inspirations (Promote/Get/GetCuration/Favorite/…),
                       Rendering (CreativeBrief/EditBrief/RenderRecipe/RenderVariation/RenderSpec/
                       CreativeScenePlan/AngleFreedom)

Infrastructure/
├── Services/AiStudio/           → CreditWalletService, AiStudioAssetService,
│                                  DirectionComposer + JewelryIdentityRules,
│                                  CreativeSetPlanner + Anthropic/OpenAiPlannerClient,
│                                  FallbackScenePlanner + CreativeScenePlanValidator,
│                                  StubAiImageProvider, AiStudioOptions
├── Services/AiStudio/Providers/ → QueuedImageProvider (satıcı-nötr hat) + IAiImageDialect;
│                                  FalAi/, KieAi/, IImageModelProfile + ImageModelCatalog
├── Services/Images/             → ImageDecoder, WebpEncoding (product ile paylaşılan çekirdek)
├── Services/Background/         → AiStudioJobRunner, AiStudioJobQueue (Hangfire), AiStudioJobSweeper,
│                                  CreditExpirySweeper
└── Data/                        → Configurations/, Seeders/ (CreditPackageSeeder, CreativeDirectionSeeder)

Api/Endpoints/    → AiStudio.cs, AiStudioCredits.cs, AiStudioDirections.cs, AiStudioInspirations.cs

Angular/features/ai-studio/                      → create flow, channel/direction-picker, guide, store,
                                                   library (+promote-dialog), inspirations, download-menu
Angular/features/platform/ai-studio-directions/  → SuperAdmin yön kataloğu
Angular/features/platform/ai-studio-inspirations/→ SuperAdmin küratörlük ekranı
Angular/features/admin/subscription/…/credit-wallet/ → bakiye kartı + defter + satın alma
```

### İki eksenli erişim

Erişim **iki bağımsız eksenin kesişimidir** — ikisi de gerekir:

1. **Modül flag'i** — `TenantModules.AiStudio = 1 << 5`. Planın `EnabledModules`'ünde yoksa
   `AiStudio.Create.ModuleNotEnabled` / 403.
2. **Kredi bakiyesi** — modül açık olsa bile üretim kredi ister (standart 1.0 · premium 2K 1.5 ·
   4K upscale 1.0). Cüzdan abonelikten **tamamen bağımsızdır**.

---

## 3. Kredi Cüzdanı

### Entity'ler ([Domain/AiStudio/Credits/](../src/backend/Domain/AiStudio/Credits/))

| Entity | Tip | Sorumluluk |
| --- | --- | --- |
| `CreditPackage` | `BaseAuditableEntity<int>` (tenant'a bağlı **değil**) | Katalog şablonu: `Name`, `Credits`, `ValidityDays` (365), `Price` (USD, `HasPrecision(18,2)`), `IsActive`. `EffectivePricePerCredit` runtime hesaplanır. SuperAdmin CRUD + soft-deactivate. |
| `CreditLot` | `BaseAuditableEntity<int>`, `ITenantEntity` | **Bakiyenin kaynağı** — bir satın alma/promo/iade partisi. `RemainingCredits` **`decimal(9,2)`**, asla < 0 (premium 1.5 kesirli bakiye bırakır). `ExpiresAt`, `Status`, `Source`, snapshot alanları, opsiyonel `PaymentId`. **`RowVersion`** ile lost-update koruması. Davranış: `ConsumeUpTo`, `Refund`, `Expire`. |
| `CreditTransaction` | `BaseAuditableEntity<int>`, `ITenantEntity` | **Değişmez hareket defteri.** `LotId?`, `Type`, `Amount` (signed `decimal(9,2)`), `Reference`, `Description`. Tüketim/iade akışlarında `Reference` korelasyon taşır; grant akışlarında bilerek null (ekranda `LotId` fallback). Tek mantıksal işlem birden çok lota dokunursa lot başına bir kayıt. |

**Enum'lar:** `CreditLotStatus { Active, Depleted, Expired }` · `CreditSource { Purchase, Promo,
ManualAdjustment, Refund }` · `CreditTransactionType { Purchase, Consumption, Refund, Expiry, PromoGrant,
ManualAdjustment }`.

**`CreditGrant.Create`** — yeni `CreditLot` + eşleşen `CreditTransaction`'ı birlikte üretir; hoşgeldin
kredisi, SuperAdmin hediyesi ve paket satın almanın paylaştığı tek şekil. İkisi tek `SaveChangesAsync` ile
yazılır (navigasyon FK'yi aynı çağrıda çözer, ayrı round-trip yok).

### `IAiStudioCreditService` → `CreditWalletService`

- **`ConsumeAsync`** — FIFO: en erken `ExpiresAt` lot'tan başlar, gerekirse birden çok lota yayılır, her
  dokunulan lot için bir ledger kaydı, tek `SaveChangesAsync`. `DbUpdateConcurrencyException` → bounded
  retry. Yetersiz bakiye → `Credit.Consume.InsufficientBalance`.
- **`RefundConsumedAsync`** — **defter-otoriteli, idempotent.** `consumeReference` altındaki tüketimi
  `refundReference` altındaki mevcut iadelere karşı netler ve yalnız kalan borcu iade eder: çağıranın
  tuttuğu bir miktara güvenmez, iki kez çağrılsa net 0 olur. Opsiyonel `amount` (varyasyon-bazlı kısmi
  iade) her zaman kalan borçla cap'lenir ve aynı `refundReference` altına yazıldığı için sonradan çalışan
  tam-netting yalnız kalanı iade eder — **iki yol birleşir, üst üste binmez**. Okuma + yazma tek retry
  kapsamında koşar; bayat bir cap asla uygulanmaz.
- **`GetBalanceAsync`** — toplam kalan + en yakın expiry (`CreditBalanceDto`).

Açık DB-transaction yok; rowversion + tek-SaveChanges yeterli. Her işlem **kendi izole `DbContext`'inde**
(taze DI scope) koşar — cüzdan kendi transaction sınırıdır, çağıranın izlediği entity'lere dokunmaz.

### `CreditExpirySweeper`

Hangfire recurring (`Cron.Daily`, kayıt `UseAiStudioBackgroundJobs`) + açılışta bir fire-and-forget tur
(down iken lapse olan lot'lar için). `IgnoreQueryFilters()` ile tüm tenant'larda `Status==Active &&
ExpiresAt<now` lot'larını `Expire()` eder (kalan krediler için `Expiry` ledger kaydı).
`[DisableConcurrentExecution]` açılış turunun recurring run ile çakışmasını engeller. Eşzamanlı
consume/refund lot rowversion'ını değiştirirse bounded retry (3 deneme, `ChangeTracker.Clear()`); tükenirse
`CreditExpirySweepConcurrencyException` ile run failed işaretlenir. Sweep idempotent → Hangfire retry
çift-forfeit yapamaz.

### Endpoint'ler — `/api/ai-studio/credits`

| Method | Route | Policy |
| --- | --- | --- |
| GET | `packages?activeOnly=` | `.RequireAuthorization()` |
| POST/PUT | `packages` · `packages/{id}` · `packages/{id}/set-active` | SuperAdmin |
| POST | `purchases` | SuperAdmin (manuel kayıt) |
| GET | `balance/{tenantId}` | `CanManageStoreOrSuperAdmin` — render edebilen herkes create sayfasındaki bakiyeyi okumalı; handler SuperAdmin dışındakileri kendi tenant'ına sabitler |
| GET | `ledger` (paged) | TenantAdmin **veya** SuperAdmin — defter idari konu, create akışının ihtiyacı yok |

### Seed & hoş-geldin kredisi

`CreditPackageSeeder` (düzenlenebilir): **Starter 50/365g/$25 · Plus 200/$80 · Pro 500/$175.** Paket
adları DB değeri → lokalize edilmez.

`WelcomeCreditOptions` (`AiStudio:WelcomeCredit`): her yeni **trial** tenant'a tek seferlik promo lot,
**100 kredi / 30 gün**, provisioning transaction'ı içinde `CreditGrant.Create` ile. Kısa ömür bilinçli —
hediye aciliyet yaratmalı. Application katmanında yaşar çünkü `TenantProvisioningService` tüketir.

### Frontend

`CreditBalanceCard` + `CreditWallet` (defter tablosu + SuperAdmin manuel satın alma) + `CreditWalletStore`,
**subscription-view** ekranına entegre; Overview kartı ve "AI+" sekmesi aynı `tenantId`'yi paylaşır.

---

## 4. Render Hattı

### Uçtan uca akış

```
KULLANICI "ÜRET"  →  createJob (SENKRON)              →  HANGFIRE (ARKA PLAN)
                     1. Modül gate                       0. Plan kur (planlayıcı → composer → N prompt)
                     2. Yaratıcı yön çözümle             1. Validating: presigned URL
                     3. ★ BAKİYE ÖN-KONTROL ★           2. RemovingBackground (varsayılan: atlanır)
                        yetmezse 402, iş başlamaz        3. ★★ KREDİ DÜŞER ★★ ConsumeAsync
                        — kredi DÜŞMEZ                   4. Varyasyonları üret + asset kaydet
                     4. Job 'AwaitingSource' → id        5. Complete ✅
                     5. Kaynağı S3'e yükle               ✗ hata → Fail + iade + S3 temizliği
                     6. MarkQueued + Enqueue
                     7. return jobId
                          │
                     TARAYICI: startPolling(jobId) — 2 sn'de bir getJob, terminal görünce bakiye yenilenir
```

**Kredi submit anında düşmez.** `createJob` yalnız **ön-kontrol** yapar; asıl `ConsumeAsync` arka planda,
render'dan hemen önce olur. Render patlarsa iade edilir; varyasyonların yalnız bir kısmı patlarsa
başarılılar teslim edilir ve **sadece patlayanların** kredisi iade edilir. Export/resize **0 kredi**.

**Poll kopması ≠ render başarısız.** Render tarayıcıdan bağımsız sürer; poll kalıcı koparsa (`pollLost`)
UI "bağlantı koptu, kütüphaneni kontrol et" der — kullanıcı çift-tahsilatlı yeniden gönderime itilmez.

### Job yaşam döngüsü — `AiStudioJobStatus`

İleri-yönlü; geçişler `AiStudioJob` üzerindeki korumalı metotlarla.

```
AwaitingSource(6) ─MarkQueued→ Queued(0) ─StartValidating→ Validating(1) ─┐
                                                                          ↓
   StartBackgroundRemoval → RemovingBackground(2) ─ConsumeAsync→ Rendering(3) ─Complete→ Completed(4)
                                       └─ herhangi bir adımda hata → Failed(5)  (iade + S3 temizliği)
```

> `AwaitingSource = 6` int değeri yüksek olsa da `Queued`'dan **önce** gelir. Create handler işi önce
> `AwaitingSource` ekler, kaynak S3'e yazıldıktan sonra `MarkQueued()` çağırır — keyless bir `Queued` job
> asla oluşamaz.

### Create — `CreateAiStudioJobCommand`

`ICommand<int>, ITenantScoped, IRequiresModule`. Zorunlu: `VariationCount`, **`Channel`** + **tam bir
kaynak** (`Source` stream **veya** `SourceProductImageId` — validator tam birini zorlar). Opsiyonel:
`CreativeDirectionKey?` (blank → gizli `auto`), `UserDirection?` (≤500), `SourceRecipeAssetId?`,
`SourceInspirationId?` (son ikisi **karşılıklı dışlayıcı**). **`JewelryType` komutta YOK** — ürün yolunda
kategoriden (`JewelryTypeResolver.FromCategoryCode`), upload yolunda `Unknown` başlar ve planlayıcının
vision tespitiyle geri-doldurulur.

Sıra:

1. **Modül gate** (`IRequiresModule`).
2. **Yaratıcı yön çözümleme** (`ResolveDirectionAsync`, üç dal, sırayla):
   - **İlham** (`SourceInspirationId`) — anahtar ilham satırından okunur; tenant yüklemi gerekmez
     (`AiStudioInspiration` `ITenantEntity` değil) ve **aktiflik kontrolü atlanır**.
   - **Recipe-reuse** (`SourceRecipeAssetId`) — anahtar kaynak asset'in `CreativeDirectionKey`
     kolonundan; yön sonradan pasifleşse bile çalışır. Asset yoksa `AssetNotFound` (404).
   - **Normal** — katalogda var mı (yoksa 404), pasif mi (409). `auto` aktiflik kontrolünden **muaftır**.
3. **Bakiye ön-kontrolü** — maliyet = `VariationCount × AiStudioChannels.CreditCost(Channel)`; yetmezse
   `InsufficientBalance` (402). Tek doğruluk kaynağı `AiStudioChannels` — premium job'un Social maliyetiyle
   kontrol edilmesini de engeller.
4. Job'u **`AwaitingSource`** ekle → SaveChanges (id kaynak key'ine gömülür).
5. `UploadSourceAsync`. Başarısızsa job'u sil (orphan yok).
6. `SourceImageKey` + `MarkQueued()` → tek SaveChanges.
7. `IAiStudioJobQueue.Enqueue(job.Id)` — commit'ten **sonra**.
8. **Commit sonrası:** `SourceInspirationId` varsa `UseCount` atomik +1 (§6.1).

### Orchestration — Hangfire (SQL-backed)

`IAiStudioJobQueue` (Application seam) → `AiStudioJobQueue` (Infrastructure) →
`BackgroundJob.Enqueue<IAiStudioJobRunner>`. Application Hangfire'ı görmez. Hangfire iş başına DI scope
açar; SQL storage restart'a dayanıklı, tek-worker dequeue çift-kapmayı engeller. `[HangFire]` şeması ilk
açılışta otomatik kurulur — **EF migration gerekmez**. Dashboard `/hangfire`, sadece SuperAdmin.

#### `AiStudioJobRunner` — re-entrancy guard

`[AutomaticRetry(Attempts = 0)]`: render kredi tüketir ve forward-only'dir, kör retry çift-tüketim riski
taşır. `RunAsync` girişindeki guard job `null` veya terminal ise no-op. **İki teslim türü ayrı** — fark,
işi fail etmenin güvenli olup olmadığıdır:

*Sweeper teslimi* (`redelivered: true`, yalnız **yaşa** bakılarak üretilmiştir):

- `IsPreQueue` **değil** → **hiçbir şey yapmaz**. Bu iş bir worker'da claim edilmiş: ya hâlâ render ediyor
  (dokunulmamalı), ya öldü ve Hangfire onu kendi zamanaşımıyla `redelivered: false` geri getirecek.
- `IsPreQueue` ve bütçe içinde → no-op (sweep ile pickup arasında yetişmiş).
- `IsPreQueue` ve bütçeyi aşmış → `Queued` ise `Render.NeverStarted`, `AwaitingSource` ise
  `Render.SourceUploadIncomplete` ile fail. Render etmek yanlış olurdu: kuyumcu dakikalar önce vazgeçip
  yeniden göndermiş ve onun için ödemiştir. Ücret hiç çekilmediği için fail bedava.

*Normal teslim* (Hangfire'ın kendi dağıtımı):

- `Queued` **değil** → `Render.Interrupted` ile temiz fail + (çekildiyse) iade. Burada güvenli, çünkü yaşa
  değil Hangfire'ın kilit yenilemeyi bırakmasına dayanıyor.
- `Queued` → normal akış.

`OperationCanceledException` (shutdown) yukarı fırlatılır → yeniden kuyruğa alınır → sonraki pickup'ta
guard interrupted olarak kapatır. İş hataları (provider/storage) yakalanır, `Fail`+iade edilir,
**yeniden fırlatılmaz** — Hangfire failed-list'i yalnız gerçek altyapı hataları için temiz kalır.

#### `AiStudioJobSweeper` — kuyruk kaydı hiç oluşmamış işler

Job satırının commit'i ile `Enqueue` **iki ayrı yazma**; arada proses ölürse commit edilmiş bir job'a
hiçbir kuyruk kaydı karşılık gelmez ve kimse ona bir daha bakmaz. Sweeper (singleton `BackgroundService`,
1 dk tick + açılışta bir tur, `IgnoreQueryFilters()`) bütçesini aşmış **kuyruk-öncesi** (`Queued` /
`AwaitingSource`) işleri bulup **yalnızca yeniden kuyruğa atar** — fail/iade/silme yapmaz.

> **Neden yalnız bu iki durum.** Sweep başta bütün terminal-olmayan durumları tarıyordu; `StalledAfter`'ı
> aşan **sağlıklı** bir render yeniden kuyruğa giriyor, runner da onu "kesilmiş" sayıp hâlâ render eden
> worker'ın altından fail+iade ediyordu. Yaş ancak hiçbir worker'ın işi tutamayacağı durumlarda "kayıp"
> demektir. Şemada "bu iş kuyruğa ulaştı mı" bilgisi yok; sweeper'ın elindeki tek dürüst ifade "bu satır
> bitmemiş ve bütçesini aşmış". Sonucu runner'ın guard'ları verir, böylece iade ve S3 temizliği tek nüsha
> (`FailJobAsync`) kalır. Her iş **bir kez** yeniden teslim edilir (in-memory set); çift enqueue riskini
> `AiStudioJob.RowVersion` claim'i kapatır.

Tarama tam tablo değil: `IX_AiStudioJobs_Created` filtreli (`HasFilter("[Status] <> 4 AND [Status] <> 5")`),
"bitmemiş" geçici bir durum olduğundan indeks neredeyse hep boş kalır — tick'in bu kadar sık olabilmesinin
sebebi bu. **Uyarı:** filtreli indeks yüzünden `AiStudioJobs`'a **ham SQL ile yazarken**
`QUOTED_IDENTIFIER ON` gerekir (sqlcmd `-I`); EF her zaman ON gönderir, harici script'ler göndermez.

#### Devam eden işin kurtarılması

Job id yalnız tarayıcı belleğinde yaşıyordu ve `AiStudioStore` component-scoped: yenileme/restart, iş
sunucuda sürerken ve kredi çekilmişken ekranda hiçbir iz bırakmıyordu.

`GET jobs/active` bunu kırar. `AiStudioJobDto` `Id` + `Channel` + `Kind` + `SourceAssetId` taşır — id
polling için, kanal iskeletleri işin gerçek oranında çizmek için, kind upscale/render ayrımı için,
`SourceAssetId` ise işin hangi görselden doğduğu için: **kurtarılmış bir sayfa taze submit edilmiş bir
sayfadan ayırt edilemez.** `jobs/{id}` ile aynı şekli döndürdüğünden projeksiyon tek yerde:
`AiStudioJobProjection`.

İki tüketici, aynı okuma: create sayfasında `AiStudioStore.resumeActiveJob()` (kanvası geri kurar),
kütüphanede `injectUpscaleTracker` (yalnız `Kind == Upscale` işini benimser — render create sayfasının
kanvasına aittir). Kütüphane bir **ızgara** olduğu için `Kind` tek başına yetmez: "bir şey büyütülüyor"
diyebilir ama işareti hangi karta koyacağını bilemez; `SourceAssetId` bu yüzden sözleşmede. İkisi de
best-effort — hata toast'lanmaz ve okuma uçarken submit başladıysa kurtarma atlanır (taze eylem kazanır).

#### Bayatlık bütçeleri

İki eşik var, çünkü bir işin neyi beklediği durumuna göre değişir:

| sabit | değer | neyi bekliyor | meşru süresi |
| --- | --- | --- | --- |
| `UnclaimedAfter` | 2 dk | kuyruktan alınmayı | saniyenin altı |
| `StalledAfter` | 7 dk | render'ın kendisini | 300 sn sağlayıcı + ~2 dk indirme/kodlama |

Tek sayı ikincisini birincisine rehin ediyordu. Ayrımla kayıp bir iş **en kötü 3 dakikada** (2 dk + 1 dk
tick) dürüst bir hata kartına döner, sağlıklı bir render'a dokunulmaz. `StalledAfter`
`AiStudio:Queue:PollTimeoutSeconds` tavanından (300 sn) türer; ikisi `AiStudioStalenessBudgetTests` ile
kilitlidir ve `[Range]` tavanı 300'de tutulur.

Poll timeout 180 sn iken üretimde dardı: kayıtlı altı kısmi teslimin üçü varyasyonunu **182 / 184 / 187
sn**'de kaybetti (duvarın kendisi, sağlayıcı hatası değil), buna karşılık hepsini teslim eden en yavaş iş
178 sn sürdü. Sınır 300 sn'ye çıkarıldı. Yeni duvara dayanan hatalar görülürse çözüm sayıyı yine büyütmek
değildir — sağlayıcı işi düşürüyor demektir ve doğru cevap beklemek yerine yeniden göndermektir.

Kural **tek yerde**, `AiStudioJob` üzerinde: runner `IsPastBudget(now)`, sweeper ve `jobs/active` ise
`PastBudget(now)` / `WithinBudget(now)` expression'ları. Sweeper'ın "öldü" dediği bir işi ekranın
"çalışıyor" göstermesi bu yüzden mümkün değil.

### Üç render dalı

**Normal (`RenderAsync`):**

0. **Plan kur** — yön çözülür (`job.CreativeDirectionKey`, blank/silinmiş → `auto`; hard-fail yok).
   `AiStudioChannels.Definition(job.Channel)` kanal reçetesini bir kez verir (oran, tier, kredi, per-tier
   model). Reproduce ise (`SourceRecipeAssetId` / `SourceInspirationId`) kaynağın `RecipeJson`'ı
   `RenderRecipe.FromJson` ile yüklenir (tolerant; bozuk → taze render) ve **planlayıcı hiç çağrılmaz**.
   Aksi halde `ICreativeSetPlanner.PlanSetAsync` tek çağrıda `VariationCount` kadar `CreativeScenePlan` +
   set-seviyesi `jewelryType`/`metalColour` tespitini üretir; hata → **iş `Render.ScenePlanningFailed` ile
   düşer ve kredi iade edilir** (fallback yalnız `ThrowOnFailure=false` ile). Tip kategori-önceliklidir:
   `job.JewelryType` hâlâ `Unknown` ise planlayıcının tespiti job'a geri yazılır (asset'ler persist
   edilmeden önce, stats bozulmaz). Sonra `CreativeBrief` → `composer.Compose` → N `RenderVariation` →
   `RenderSpec`.
1. `StartValidating` → keyless guard (`Render.SourceMissing`) → 15 dk'lık S3 presigned URL (sunucu indirmez).
2. `StartBackgroundRemoval` → `provider.PrepareSourceAsync(sourceUrl)`. **Varsayılan
   `SkipBackgroundRemoval=true`**: cutout çağrılmaz, presigned URL **aynen** taşınır — tek bayt sunucudan
   geçmez. Durum makinesi yine bu durumdan geçer. `false` = BiRefNet cutout'u; o zaman temiz görüntü
   bellekte doğar ve yalnız inline veri kabul eden satıcılar tüketebilir (§7).
3. **Kredi tüketimi** → `StartRendering(totalCredits)`. Cüzdan izole `DbContext`'te koştuğundan runner'ın
   change-tracker'ına dokunmaz; `job` attach kalır.
4. `GenerateVariationsAsync` → N varyasyon **eşzamanlı** (`Task.WhenAll`, çıktı sırası = spec sırası).
   Dönüş **varyasyon-başına `Result<Stream>`**: hepsi patlarsa job klasik yoldan fail (tam netting iadesi);
   en az biri başarılıysa başarılılar teslim edilir. `PersistVariationsAsync` iki fazlı — **(1)** yalnız
   başarılılar S3'e eşzamanlı yüklenir (patlayanın slotu korunur, ordinal `index+1` değişmez), **(2)** her
   `AiStudioAsset` satırı **sıralı** eklenir (EF `ChangeTracker` thread-safe değil) ve tek `SaveChanges`'te
   yazılır → kısmi yüklemede yarım DB satırı kalmaz.
   > **Varyasyon-bazlı iade** `RefundConsumedAsync`'in `amount` sınırıyla, Complete `SaveChanges`'inden
   > **önce** koşar: süreç tam o arada ölürse job non-terminal kalır → guard → `FailJobAsync` netting ile
   > tamamlar. İade Result-failure verirse loglanır ama job fail edilmez — teslim edilen görseller gerçek.
5. `Complete`.

**Edit (`RenderEditAsync`, `Kind=Edit`):** yön çözülmez, reproduce yoktur, **arka plan kaldırma atlanır**
(girdi zaten bitmiş bir render; `StartBackgroundRemoval` + `StartRendering` art arda, ara durum persist
edilmez). Kaynak **indirilmez** — `job.SourceImageKey` presigned URL olarak verilir. Tek prompt
`ComposeEdit(EditBrief)`; ücret = kanalın 1 varyasyonu; persist aynı yol (kaynağın
`RecipeJson`/`CreativeDirectionKey`'i düzenlenmiş varyasyona geçer, planlayıcı tekrar çağrılmaz).

**Upscale (`RenderUpscaleAsync`, `Kind=Upscale`):** sahne yok, prompt yok, arka plan kaldırma yok — içerik
girdiyle BİREBİR aynı, sadece büyük. Kaynak indirilmez. Ücret **sabit
`AiStudioChannels.UpscaleCreditCost` (1 kredi)** — iş kanaldan bağımsız aynıdır. `UpscaleAsync(imageUrl)`:
fal implementasyonu kaynağın gerçek boyutunu **ranged GET ile yalnız başlık baytlarından** okur
(`Image.IdentifyAsync`; çok-MB'lık master sunucudan geçmez), `upscale_factor`'ı `UpscaleTargetLongEdge`
(4096) hedefine göre hesaplar (×1–×4 clamp), çıktıyı **Q95** WebP'ye çevirir. `ModelId` = upscale modeli.
Create tarafında **upscale'in upscale'i reddedilir** (`Upscale.AlreadyUpscaled` 409).

**Submit retry(1) — yalnız kesin redde:** satıcı submit POST'una **hata status'üyle cevap verdiyse** istek
kuyruğa hiç girmemiştir → fatura yok → tek sessiz retry güvenli. POST **fırlattıysa** (cevap kaybı) veya
poll timeout olduysa durum belirsizdir — satıcı üretmiş ve faturalamış olabilir — **asla retry edilmez.**

### Red sınıflandırması — `RejectionKind`

Bir red "tekrar denenir mi?"den fazlasını söyler: **kimin düzelteceğini** de.

| kind | ne demek | dönen hata | retry | log |
| --- | --- | --- | --- | --- |
| `Request` | bu istek reddedildi (payload, model, moderation) | `Provider.Rejected` | yok | `Error`, varyasyon başına |
| `Account` | satıcı **hesabı** hiçbir isteği karşılayamıyor (bakiye/anahtar) | `Provider.AccountUnusable` | yok | **`Critical`, iş başına 1** |
| `Transient` | rate limit / satıcı arızası | `Provider.Rejected` | 1 kez | `Error` |

`Account` ayrı, çünkü **tek satıcı hesabı tüm tenant'lara hizmet eder**: bakiye bitince herkesin sıradaki
her işi düşer. İş başına tek satır — `QueuedImageProvider` scoped olduğu için bir `Interlocked` alanıyla.

> **kie tuzağı:** hatalar HTTP 200 + gövdedeki `code` ile gelir ve aynı sayı iki seviyede farklı şey
> demektir → iki sınıflandırıcı: `ClassifyTransport` (gerçek 5xx = `Transient`) ve `ClassifyEnvelope`
> (gövdedeki `500` = kie'nin payload-doğrulama kodu = `Request`). Tek metot 5xx'i yanlış sınıflar.

### Hata yönetimi ve kullanıcı mesajı

`FailJobAsync` taze scoped `DbContext` ile reload eder, sonra:

- **İade defterden** — `RefundConsumedAsync(ConsumeRef(id), RefundRef(id))`; job'un `CreditsCharged`
  alanına bağlı değil, idempotent.
- **İki alan yazar:** `FailureCode` (`Error.Code`, truncate **edilmez**) ve `FailureReason` (geliştirici
  metni, 1024'e truncate).
- **S3 prefix temizliği (best-effort)** — deterministik aday anahtarlarla (`source.webp` + `0..n-1.webp`)
  `DeleteManyAsync`. Fail-write'tan **sonra**, **asla fırlatmadan**.

`EnsureSuccess(result, step)` başarısızlıkta `AiStudioRenderException` fırlatır — `Error`'ın **kendisini**
taşır. Beklenmeyen bir istisna `AiStudioErrors.RenderUnexpected` ile kaydedilir: **kodu olmayan başarısız
iş kalmaz.**

| alan | kim okur | DTO'da |
| --- | --- | --- |
| `FailureCode` | çözümleme anahtarı + destek | ✅ `failureCode` |
| `failureMessage` | kuyumcu — **okuma anında** `ILocalizer` ile çevrilir | ✅ |
| `FailureReason` | yalnız log (ham satıcı gövdesi, S3 operasyon adı, model id) | ❌ |

Çeviri okuma anında, çünkü runner bir Hangfire işçisi: isteği ve `Accept-Language`'i yok. Bilinmeyen kod
genel bir cümleye düşer, asla geliştirici metnine. `ErrorTranslationTests` kod kapsamını + üç dosyanın
paritesini, `AiStudioErrorTranslationTests` mesajların satıcı adı/kod öneki içermemesini kilitler.

> **Planlayıcı fallback'i varsayılan KAPALI.** Planlama hatası deterministik yedeğe düşmek yerine işi
> düşürür (`Render.ScenePlanningFailed` + iade). Gerekçe kuzey-yıldızı: sessizce donuklaşan bir görsel
> "başarı" değildir — başarısız render iade edilip tekrar denenebilir, sessizce zayıflatılmış olan geri
> alınamaz. Kabul edilen bedel: geçici satıcı kesintisi render'ları düşürür. Karar **tek yerde** —
> planlayıcı client'ları her zaman null döner (fail-soft), ne yapılacağına yalnız `CreativeSetPlanner`
> karar verir.

### `AiStudioAsset`

`FullAuditableEntity<int>, ITenantEntity` (soft-deletable — ödenmiş görselin silinmesi geri
getirilebilmeli ve analitik silinen satırları saymaya devam etmeli). Temel: `JobId`, `AssetKey`,
`VariationNumber` (1-based).

**Per-varyasyon provenance** (job'da değil asset'te, çünkü her varyasyonun kendi prompt/seed'i var):
`ModelId`, `Seed` (iç/teknik, kuyumcuya gösterilmez), `ComposedPrompt` (≤2000), `RecipeJson`
(`RenderRecipe` — recipe-reuse'in kaynağı), `CreativeDirectionKey`, `Channel` + `Tier` + `JewelryType` +
`Angle` (asset kendi satırından okunur, job'a join gerekmez), `SourceRecipeAssetId?`, `IsFavorite`.
Planlayıcının `CreativeScenePlan`'i analitiğe **girmez** — yalnız `RecipeJson` içinde saklanır.

---

## 5. Yaratıcı Katman

**İlke:** yaratıcı yön gevşek bir "dünya" cümlesi verir; bir **vision LLM planlayıcı** job'un tüm
varyasyonlarını kaynak görseli görerek tek çağrıda planlar; `DirectionComposer` bu planı + kullanıcı
cümlesini + kod-sahipli açı bütçesini **deterministik** olarak kısa, ürün-sıkı/sahne-gevşek bir prompt'a
derler. Kimlik/koruma katmanı **ayrı bir kanaldadır** (fal'ın `system_prompt` alanı) ve tek yerde durur
(`JewelryIdentityRules`).

> Yaratıcı **standart** (ürün-tipi sunumu, yaratıcı yönler, plan-güdümlü çeşitlilik, kimlik kuralları)
> [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md) §5'tedir; bu bölüm implementasyonudur.

### 5.1 `CreativeDirection`

Global katalog (tenant'a bağlı **değil**), SuperAdmin/seed yönetimli, soft-deactivate. Bir yön **donmuş
sahne değil**, modelin her üretimde yeniden yorumladığı gevşek bir dünya — ama her zaman **somut bir
sunumu** adlandırır.

- `Key` (kararlı, URL-safe, değişmez), `DisplayName`, `Description`
- `SortOrder` (düz grid'in tek sıralaması), `IsActive`, opsiyonel `ThumbnailKey`
- **`DirectionSentence`** — prompt'a düşen tek cümlelik gevşek dünya cümlesi (katı reçete değil)
- **`Avoid`** — yöne-özel negatifler (evrensel kurallar composer'da)
- **`SurfaceMode`** (`Grounded` | `Seamless` | `ConceptLed`) — ürünün altında somut bir yüzey olup
  olmadığı; composer temas-gölgesi/yansıma cümlesini bundan seçer. Serbest metinden çıkarılamayacak tek
  fiziksel gerçek ve yanlışı pahalı: `white-packshot` bir dönem hem "yumuşak temas gölgesi" emrediyor hem
  `Avoid`'inde temas gölgesini yasaklıyordu. Katalogda `Seamless` yalnız `white-packshot`, `ConceptLed`
  yalnız `surprise-me`, kalan hepsi `Grounded` (`CreativeDirectionCatalogTests` kilitler).
  `DirectionSentence`/`Avoid`/`SurfaceMode` **DTO'ya sızmaz.**

**Gizli `auto` yönü:** kullanıcı seçmezse `CreativeDirectionKey` yine dolar → her job/asset/analitik olayın
bir künyesi olur. Seeder onu `IsActive=false` üretir (picker'da görünmez) ama aktiflik kontrolünden muaftır.

### 5.2 Kanal — `AiStudioChannel` / `AiStudioChannels`

Kanal = "görseli **nerede** kullanacaksın" → oran + tier + kredi. Görünümden (yaratıcı yön) **bağımsız
eksen**. `AiStudioChannels` static tablosu **tek doğruluk kaynağıdır**: ön-kontrol, tahsilat ve provider
isteği aynı tabloyu okur. (fal edit modellerinin piksel boyut alanı yoktur — W×H yalnız orana ve tier'a
çevrilir.)

| Kanal | Master | Oran | Tier | Kredi/var. |
| --- | --- | --- | --- | --- |
| InstagramFeed | 1080×1350 | 4:5 | Social | 1.0 |
| StoryReels | 1080×1920 | 9:16 | Social | 1.0 |
| Square | 1080×1080 | 1:1 | Social | 1.0 |
| Website | 1920×1080 | 16:9 | Social | 1.0 |
| Ecommerce | 2048×2048 | 1:1 | Premium | 1.5 |
| Magazine | 2048×2560 | 4:5 | Premium | 1.5 |

Ayrıca `UpscaleCreditCost = 1.0` (kanaldan bağımsız sabit). Tier → model:
`AiStudioOptions.FalAi.ModelForTier(tier)`. `AiStudioChannels.All` picker'a `GET channels` ile servis edilir
→ frontend gösterimi tahsilattan sapamaz.

### 5.3 `ICreativeSetPlanner` — plan-güdümlü çeşitlilik

Job başına **tek çağrıda**, kaynak görseli görerek, seçilen yönün ruhunda ama birbirinden gerçekten farklı
`CreativeScenePlan[]` üretir — **ve aynı çağrıda** ürünün `JewelryType`'ını ve `MetalColour`'ını tespit
eder; ikisi tek `CreativeSetResult` içinde döner:

```csharp
Task<CreativeSetResult> PlanSetAsync(CreativeSetRequest request, CancellationToken ct);
// record CreativeSetResult(JewelryType JewelryType, MetalColour MetalColour, IReadOnlyList<CreativeScenePlan> Plans);
```

**İki katman, zıt sorumluluk:**

| Katman | Sahibi | İçerik |
| --- | --- | --- |
| Yaratıcı (sahne, kompozisyon, ışık atmosferi, prop yaklaşımı) | **LLM planlayıcı** | Değişken, yön-ruhuna bağlı |
| Güvenlik / kimlik / açı / entegrasyon / assembly | **Deterministik kod** | Sabit, kelimesi kelimesine, LLM ezemez |

**`CreativeScenePlan`** — kısa, yapılandırılmış, saklanabilir kayıt; **nihai prompt değil**:

```jsonc
{
  "concept":       "intimate premium gifting",   // baskın sahne fikri
  "surface":       "open velvet jewelry case",   // yüzey/ortam
  "composition":   "close and product-dominant",
  "lighting":      "warm restrained glow",
  "colorRelation": "deep green with warm gold",
  "propApproach":  "minimal, one supporting prop"
}
```

**Açı planın parçası DEĞİL** — kod tarafından yönetilir (§5.4). System-instruction kuralları koddan sabit
verilir: (1) tüm planlar aynı yön ruhunda, (2) planlar en az **3 eksende** ayrışır, (3) aynı baskın
sahne/prop düzeni sette tekrar etmez, (4) ürün tipine uygun sunum, (5) kimlik/geometri/açıya **asla
dokunmaz**, (6) yalnız yapılandırılmış JSON, (7) `colorRelation` **yalnız sahne/prop paletini** tarif eder,
ürünün metal rengini asla adlandıramaz.

**Set-seviyesi tespit:** `jewelryType` (`ring|necklace|earring|bracelet|set|unknown`) ve `metalColour`
(`yellow gold|white gold|rose gold|two-tone|other`) `plans` dizisinin **üstünde** durur — ürün tüm
varyasyonlarda aynı olduğundan set başına bir kez. İkisi de katı enum. `jewelryType` yalnız kategori tip
vermediğinde kullanılır; `metalColour` `system_prompt`'taki pozitif metal-kilidini besler.

**Implementasyon:** `CreativeSetPlanner` provider-agnostic orkestratör, wire-format'ı `IPlannerClient`
arkasındaki client'a bırakır (test'te sahte istemci). İki somut client, ikisi de her zaman kayıtlı,
`AiStudio:Planner:Provider` ile seçilir (varsayılan `Anthropic`): **`AnthropicPlannerClient`** (Claude
Haiku 4.5, vision + zorlanmış tool-call) ve **`OpenAiPlannerClient`** (gpt-5-mini, vision + strict
`json_schema`; `reasoning_effort` yalnız gpt-5* modellerde). Planner ham JSON'u tam `VariationCount` kadar
**doğrulanmış** plana indirger; tanınmayan tip/renk sessizce `Unknown`'a düşer, ama sayı yetersizse veya
bir plan doğrulamadan geçmezse **iş başarısız olur** — kısmi/karışık set asla dönmez.

**`CreativeScenePlanValidator`** boş/120 karakterden uzun alanları ve enjeksiyon riski taşıyan ifadeleri
(açı komutları, insan/el referansları, "ignore"/"disregard" gibi talimat-ezme dili) reddeder. Talimat
hiyerarşisi: system-instruction otoritedir, kullanıcının serbest metni yalnız yaratıcı tercihtir — kimlik
kuralları zaten planlayıcı tarafından yazılmadığı için enjeksiyon kimlik katmanına ulaşamaz.

**`FallbackScenePlanner`** — **varsayılan KAPALI.** İki yerde çalışır: reproduce (planlayıcının çıktısı
zaten atılacağı için vision çağrısı hiç yapılmaz) ve `ThrowOnFailure=false` ile açıkça istendiğinde.
Yön-agnostik dört sabit yapısal kompozisyon (temiz/ürün-baskın · stilize/bol negatif alan ·
atmosferik/sinematik · grafik/merkezi); yön ruhu yine `DirectionSentence`'tan geldiğinden çelişmez.

> **Sağlayıcı notu:** planlayıcı Anthropic ve/veya OpenAI'ı **yeni alt-işleyici** olarak ekler — tenant
> ürün görselleri fal.ai'nin yanında config'te seçili sağlayıcıya da gider. Anahtarlar
> `AiStudio__Anthropic__ApiKey` / `AiStudio__OpenAi__ApiKey`; eksikse **startup'ı engellemez.**

### 5.4 Composer — `DirectionComposer` + `JewelryIdentityRules`

Seam `ISceneComposer`; implementasyonda **LLM çağrısı YOK** — planlayıcının `CreativeScenePlan[]`'ini
tüketen saf/deterministik bir "sanat yönetmeni". `Compose(CreativeBrief)` → N `RenderVariation`;
`ComposeEdit(EditBrief)` → 1. Aynı brief → aynı çıktı.

**İki kanal.** Kimlik/koruma dili yaratıcı prompt'a **karışmaz** — `RenderVariation.SystemPrompt` üzerinden
fal'ın ayrı `system_prompt` alanına gider (`IdentityLock(type) + MetalColourLock(colour) + EndGuard(type)`,
boş dönen kilit elenir). Planlayıcının dili kilit-dilini hiç görmez.

**Ana prompt formülü** (`BuildPrompt`): `Edit the provided image into a premium jewelry campaign photo set
in {DirectionSentence}.` → **plan cümlesi** (`Scene: {concept}, on {surface}. Composition: … Lighting: …
Colour: … Props: …`) → **kod-sahipli açı cümlesi** → `restrained styling` → **kadraj cümlesi** → **yüzey/
temas cümlesi** (`SurfaceMode`'a göre) → `professional jewelry lighting` (metalin gerçek rengini koruyan)
→ {oran} kompozisyon → [kullanıcı yönü] → `EndGuardMainPrompt(avoid)`.

> **Kritik:** yansıma/ışık/gölge kimlik kilidinde **değil** bu cümlelerdedir — ürünün sahneye oturması
> (yapıştırılmış-görüntü panzehiri) buna bağlı. Cümleler `+` ile birleştirilen serbest parçalar değil,
> **adlandırılmış sabitler** (`AngleAnchored`/`AngleSubtle`/`Reframe`/`GroundedSurface`/`SeamlessSurface`/
> `ConceptLedSurface`) — testler tam ifade üzerinden assert eder.

- **Kadraj (`Reframe`)** — edit modeli kaynağın kadrajını miras alıyordu; dar bir yakın çekim kareyi
  kenardan kenara dolduran bir ürün üretiyordu. Prompt artık açıkça yeniden kadrajlamayı, dengeli marj
  bırakmayı ve kenara taşmamayı emreder.
- **Yüzey/temas — `SurfaceMode`.** Üç cümle karşılıklı dışlayıcıdır, dolayısıyla bir prompt temas gölgesini
  aynı anda hem emredip hem yasaklayamaz. `Grounded` → tanımlı yüzey + yumuşak temas gölgesi + yalnız o
  yüzeyin üreteceği yansımalar · `Seamless` → temiz cutout, altında hiçbir şey yok · `ConceptLed` → konsept
  ne gerektiriyorsa.
- **Açı — "çapa, hapishane değil" (`AngleFreedom`).** Planlayıcı **asla** açıya karar vermez;
  `AngleBudget.For(index)` **çapa-önce katı almaşık** dağıtır (`SourceClose, Subtle, SourceClose, …`).
  Birincil kare ve **her tek-varyasyonlu job** her zaman sadık `SourceClose`'tur; yeniden açılandırma
  yalnız azınlık bir alternatif slotta belirir — ince bir açı değişimi bile edit modelini parçayı yeniden
  kurgulamaya zorlar ve sade parçalarda (düz alyans, ince gravür) sadakati düşürür. `SourceClose` = kaynak
  görüş açısını koru, görünmeyen yüzey uydurma; `Subtle` = kaynağı çıpa al, kompozisyonu iyileştirdiğinde
  ince/inandırıcı bir yönelim ayarı yap, aynı ana yüzeyleri koru. **Büyük açı dönüşümü yok** — o ayrı
  "Farklı açı" eylemine kalır (tek fotoğraftan büyük açı under-constrained). `AngleFreedom` + `AngleBudget`
  **Domain**'de durur; enum `AiStudioAsset.Angle` olarak int persist edilir, **sıralaması asla değişmez**.
- **Seed** — `StableSeed($"{jobId}:{i}")` (FNV-1a), model-seed'i değil (NB2'de determinizm yok); provenance.
- **Reproduce** — `CreativeBrief.Reproduce` set ise composer taze plan atamak yerine kaynak `RenderRecipe`'in
  yön + plan + açı + kullanıcı yönünü yeni ürüne pinler (kullanıcı yeni yön yazdıysa o kazanır); plan
  ürün-bağımsız olduğundan prompt **yeni ürünün** kimlik kurallarıyla yeniden derlenir, LLM çağrılmaz.

**Record'lar:**

| Record | İçerik |
| --- | --- |
| `DirectionBrief` | `{ Key, Sentence, Avoid, Surface }` — yönün hattın ihtiyaç duyduğu kadarı, **tek parametre**. EF aggregate'i geçirilmez; `DirectionBrief.From(direction)` runner'da bir kez map'ler. |
| `CreativeBrief` | `{ JobId, Direction, Channel, VariationCount, JewelryType, MetalColour, UserDirection?, Plans, Reproduce? }`. `MetalColour` **saklanmaz**, transient. |
| `RenderRecipe` | Saklanan "görünüm": `{ DirectionKey, Plan, Angle, UserDirection? }` → asset'in `RecipeJson`'ı. Kanal/metal rengi saklanmaz (reproduce'de yeni job'dan gelir). |
| `EditBrief` | `{ JobId, JewelryType, Instruction, RecipeJson, Angle }`. `Angle` kaynak asset'in **kendi kolonundan** okunur — `ComposeEdit` reçete JSON'unu yeniden parse etmez. |
| `RenderVariation` | `{ Prompt, SystemPrompt, Seed, RecipeJson, Angle }` — `Angle` `AiStudioAsset.Angle`'a akar, DTO/UI'a **hiç** çıkmaz. |

### 5.5 `JewelryIdentityRules`

`system_prompt` kanalını sarmalar — **kamera/poz dili YOK, niyet cümlesi YOK** (o katman planlayıcıda):

- **`IdentityLock(type)`** — ilk cümle: **SADECE tasarım/kimlik** (metal rengi, taş sayısı/dizilimi, oran,
  gravür, doku) + tip-özel kuyruk (yüzük→prong+band, kolye→bakla+kapama+pandantif, küpe→çift aynılığı,
  bilezik→kapama+bakla, set→her parçanın kimliği). **Yansıma, ışık ve temas gölgesi kilide GİRMEZ** —
  ortamsaldır; yeni sahneye uyarlanmazsa ürün "yapıştırılmış" görünür. Açı-koruma da burada değil, ana
  promptta ("Farklı açı" edit'iyle çelişmesin diye).
- **`MetalColourLock(colour)`** — genel "gerçek metal rengini koru" cümlesinin **üstüne** somut ve pozitif
  bir kilit (sarı altın → *"keep the metal a warm yellow-gold hue; do not shift it toward rose, copper, or
  white/silver"*). `Unknown`/`Other` için boş döner. **Kanıt:** canlı bir sarı-altın yüzük bakır çıktı;
  kök neden planlayıcının metal tonunu `colorRelation`'a yazması ve genel kilidin buna karşı zayıf
  kalmasıydı. Çözüm iki parçalı — `colorRelation` artık metal adı taşıyamaz (§5.3 kural 7) **ve** bu
  pozitif kilit gerçek tonu isim vererek savunur.
- **`EndGuard(type)`** — kapanış: yazı/harf/logo/filigran/insan/el yok + prop ikincil + **ürünün
  geometrisini yeniden çizme yok**. Yöne-özel `avoid` burada değil, ana promptta — `system_prompt` bilerek
  yön-agnostik/sette yeniden kullanılabilir kalır.
- **`StableSeed`** (FNV-1a) + **`NormalizeDirection`** (yalnız whitespace; kelime filtresi yok — savunma
  `IdentityLock` + `EndGuard` + `safety_tolerance`).

### 5.6 Yön kataloğu — `CreativeDirectionSeeder` (idempotent)

Her yön **somut bir sunumdur** — gerçek bir yüzey/kurulum adlandırır; ruh hali yönün doğal sıcaklığından +
açıklamasından + serbest metinden gelir, ayrı bir "romantik/festif" karo olarak değil.

| Anahtar | Ad | SortOrder | Aktif |
| --- | --- | --- | --- |
| `auto` | (gizli otomatik yön) | 0 | pasif — yalnız provenance |
| `white-packshot` | Beyaz Packshot | 10 | aktif |
| `soft-studio` | Yumuşak Stüdyo | 20 | aktif |
| `marble-stone` | Mermer & Taş | 30 | aktif |
| `fabric-silk` | Kadife & Kumaş | 40 | aktif |
| `gift-box` | Hediye Kutusu | 50 | aktif |
| `dark-luxury` | Karanlık & Dramatik | 60 | aktif |
| `bold-color` | Cesur Renk | 70 | aktif |
| `natural-organic` | Doğal & Botanik | 80 | aktif |
| `editorial` | Editoryal | 90 | aktif |
| `surprise-me` | Beni Şaşırt | 100 | aktif |

Her yön: `DisplayName` + `Description` + gevşek `DirectionSentence` + `Avoid` + `SurfaceMode`. Adlar
`AiStudio.Direction.{key}.DisplayName|Description` anahtarlarıyla 3 dilde lokalize (DB değeri İngilizce
fallback). "10" kesin sayı değil — ilham seti, gerçek kullanımdan rafine olur.

> **Yayın sonrası bir yön çıkarılacaksa `IsActive=false` ile pasifleştir, hard-delete etme.** String
> anahtar/FK-siz tasarım job **görüntülemeyi** kırmaz ama reproduce yön satırını yüklemeye çalışır.
>
> Yine de tamamen çıkarmak gerekirse bu **bir migration işidir, seeder işi değil** — seeder her açılışta
> koşar, dolayısıyla oraya yazılan bir silme kuralı kalıcı hale gelir ve ileride aynı anahtarla eklenen bir
> yönü sessizce siler. Örnek: `RetireRemovedCreativeDirections`.

**Sahiplik** — seeder her açılışta mevcut satırların **içeriğini** koddan senkronlar (`DisplayName`,
`Description`, `SortOrder`, `DirectionSentence`, `Avoid`, `SurfaceMode`, `SubjectScale`); `IsActive`'e
dokunmaz, çünkü aktiflik toggle'ı SuperAdmin'in alanı. İçeriği düzenleyen bir API yok, bu yüzden
`CreativeDirectionCatalogTests`'in koddaki literalleri doğrulaması gerçekten prod prompt'unu doğrular.

### 5.7 Endpoint'ler — `/api/ai-studio/directions`

GET `?activeOnly=` (authenticated — picker grid'i) · POST `{key}/set-active` · POST `{key}/thumbnail`
(multipart, `.DisableAntiforgery()`) · DELETE `{key}/thumbnail` — sonuncu üçü SuperAdmin. **Yön anahtar
bazlı** yönetilir (id değil). `DirectionDto` yalnız açıklayıcı metadata projeksiyon eder —
`DirectionSentence`/`Avoid` **istemciye hiç sızmaz.** Kanal kataloğu ayrı: `GET /api/ai-studio/channels`.

> [!IMPORTANT]
> **Create/Update endpoint'i yoktur ve olmayacak.** Katalog — anahtarlar, metinler, sıra ve prompt taşıyan
> `DirectionSentence`/`Avoid` — `CreativeDirectionSeeder` + AppTranslations'ta yazarlanır, yani kodla
> birlikte deploy olur ve `CreativeDirectionCatalogTests` tarafından doğrulanır. Katalogu yazabilen bir API,
> prod prompt'unun testlerin doğruladığı metinden sessizce ayrışmasına izin verirdi.

**Sahiplik ayrımı** — seeder her açılışta mevcut satırların **içeriğini** koddan yeniden senkronlar;
`IsActive`'e **dokunmaz**, çünkü aktiflik toggle'ı SuperAdmin'in alanı (aksi halde toggle bir sonraki
restart'ta sessizce geri alınırdı). Kapak da aynı şekilde admin'in: yalnız upload/remove endpoint'lerinin
malı (versiyonlu S3 anahtarı → CDN bayat kapak gösteremez). Tüm yön komutları
`CacheTags.AiStudioDirections` düşürür.

**SuperAdmin ekranı** (`/platform/ai-studio-directions`): grid, kapak yükle/kaldır, aktif/pasif toggle —
başka hiçbir alan düzenlenmez.

### 5.8 Öncesi/Sonrası Vitrini

Create sayfasında gösterilen tek bir gerçek/AI çifti. Entity + CQRS + admin ekranı kurulmuştu ama bu
görseller **yılda en fazla bir kez** değişiyor → YAGNI. Yerine:

- **Depolama** — ayrı public bucket `kuyumsmart-public` (eu-north-1). `BlockPublicAcls=true` kalır, bucket
  policy yalnız `s3:GetObject`'e izin verir (ListBucket yok). CloudFront-imzalı-URL modelinden **bilinçli
  sapma** — herkese gösterilen pazarlama görseli, imzalı URL'nin verdiği korumaya ihtiyacı yok.
- **Sabit anahtarlar** `showcase/before.webp` · `showcase/after.webp`; değişiklik = `aws s3 cp` ile üstüne
  yazma, kod/deploy yok. `Cache-Control: public, max-age=3600`.
- **Frontend** — iki sabit public URL taşıyan bir signal; PrimeNG `p-compare` içinde `<app-dialog>` ile.
  `position="before"` **solda** render edilir, sıra ters çevrilmez. Otomatik açılma yalnız kullanıcı "bir
  daha gösterme"yi işaretlemediyse (`ShowcaseDismissedFlag` + `injectLocalStorage()`); header'daki buton
  her zaman yeniden açar.

---

## 6. Kütüphane & Export

Endpoint'ler `/api/ai-studio` altında ([AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs)). Grup **iki
alt-gruba** bölünmüştür:

- **`CanManageStorePolicy`** (TenantAdmin + StockOfficer; StockOfficer yalnız `link`'te kendi mağazasına
  kısıtlı) — iki istisna dışında hepsi.
- **`CanManageStoreOrSuperAdminPolicy`** — yalnız **`GET library`** ve **`GET assets/{id}/download`**.

> **Grup politikası topluca genişletilemez — bu bir veri kaybı riskidir.** `DeleteAiStudioAssetCommand`,
> `SetAiStudioAssetFavoriteCommand`, `LinkAiStudioAssetToProductCommand` ve
> `RecordAiStudioAssetProductChangedCommand` handler'larında **sıfır** tenant mantığı vardır — izolasyonun
> tamamı global tenant filtresidir ve o filtre SuperAdmin için no-op'tur. Tek satırlık bir genişletme
> SuperAdmin'e her kiracının ücretli görselini silme yetkisi verir. Create/edit/upscale handler'ları ise
> `currentUser.TenantId!.Value` ile açıldığından 403 yerine **500** döner. Bölme bu yüzden rota bazındadır.

| Method | Route | İş |
| --- | --- | --- |
| POST | `jobs` | Render işi kuyruğa al (multipart `file` + query skalerleri) — `.DisableAntiforgery()` |
| POST | `jobs/from-product` | Ürün yolundan kuyruğa al: kaynak = `ProductImage`'ın `_source.webp` varyantı, sunucuda kopyalanır; tip kategoriden otomatik; StockOfficer kendi mağazasına kısıtlı |
| POST | `jobs/edit` | Iterate-edit (`{ sourceAssetId, instruction }`): bitmiş görsele TEK talimat → tek varyasyon. Kanal/tür/sahne kaynaktan miras; ücret = o kanalın 1 varyasyonu. Kaynak S3'te kopyalanmaz |
| POST | `jobs/upscale` | Print/4K (`{ sourceAssetId }`): AYNEN piksel büyütme. Sabit 1 kredi; upscale'in upscale'i 409 |
| GET | `render-catalog` | Yeni render'ın ihtiyacı olan her şey: kanal kataloğu (`AiStudioChannelDto`) **+ izinli varyasyon aralığı** (`minVariations`/`maxVariations`). Taban `AiStudio:Render:MinVariationsPerJob`'tan gelir — prod **2**, Development **1** — ve create validator'ı da aynı değeri okur, böylece picker sunucunun reddedeceği bir sayı sunamaz. Picker'ın **varsayılanı tabandır** (tavan değil): en ucuz güvenli başlangıç seçili gelir, dört kredi harcamak açık bir tercih olur. Kanal listesi filtrelenmeden `All` döner, her satır `isSelectable` taşır — katalog aynı zamanda geçmiş bir asset'in şeklini/maliyetini çözer |
| GET | `assets/{id}` | Tek asset özeti (imzalı URL + `Channel`) — edit modunun yenilemede kendini kurması için |
| GET | `jobs/{id}` | İş durumu + varyasyon URL'leri; `VariationCount` da döner → FE `assets.length < variationCount` ile kısmi başarıyı gösterir |
| GET | `jobs/active` | **Çağıranın devam eden işi**, yoksa **204**. Tenant değil **kullanıcı** kapsamlı (`CreatedBy`); terminal, `AwaitingSource` ve bütçesini aşmış işler dönmez |
| GET | `library` (paged) | Varyasyon kütüphanesi (`favoritesOnly`, `creativeDirectionKey`, `createdByUserIds`, **`tenantId`** filtreleri). **`CanManageStoreOrSuperAdminPolicy`** — aşağı bak |
| GET | `assets/{id}/download?format=` | Varyasyonu (opsiyonel resize) indir — **0 kredi**. **`CanManageStoreOrSuperAdminPolicy`.** `Downloaded` beğeni sinyali yalnız **çağıran görselin sahibiyse** yazılır (`currentUser.TenantId == asset.TenantId`) — küratör aday tararken kaynak kiracının beğeni oranına sahte oy basmasın diye |
| DELETE | `assets/{id}` | Kütüphaneden sil (soft) |
| PUT | `assets/{id}/favorite?isFavorite=` | Favori (hedef-durum, toggle değil → retry/sıra-bağımsız) |
| POST | `assets/{id}/product-changed` | "Ürün bozuk çıktı" — yalnız analitik sinyal; bedava re-render YOK |
| POST | `assets/{id}/link?productId=&replaceProductImageId=` | Varyasyonu ürün galerisine kopyala — **0 kredi**. Varsayılan ekleme (galeri doluysa 409); `replaceProductImageId` = "değiştir": yeni görsel seçilen slotu (aynı `DisplayOrder`) devralır, eski satır aynı SaveChanges'te silinir, eski S3 objeleri commit **sonrası** best-effort temizlenir. Sistem asla kendiliğinden silmez |

> **`library`'nin `tenantId` filtresi yalnız daraltır.** SuperAdmin için global filtre no-op olduğundan
> tenant seçilmemişken tüm kiracıların satırları döner. İki yüklem AND'lenir
> (`(@CurrentTenantId IS NULL OR …) AND (@FilterTenantId IS NULL OR …)`): tenant 7'nin admini `?TenantId=9`
> gönderirse **sıfır satır** alır. `IsSuperAdmin` dalı yoktur — kural **yapısal** olarak sağlanır.
> `TenantName` de handler'ın `paged.Map` sınırında SuperAdmin dışında `null`'lanır: kablo sözleşmesi alanı
> taşıyamaz bile.

**Export formatları** — `Original`, `Web2048`, `Web1024`, `Social1080`, `Preview512`, `Thumbnail256`
(6 boyut, resize 0 kredi).

**Recipe-reuse ("bu tarzda üret")** — library item → `recipeFrom` query + thumb state ile create sayfası →
`SourceRecipeAssetId`. Ekstra endpoint yok, mevcut create akışını kullanır.

**Ürün yolu ("üründen üret")** — ürün detayındaki ✨ butonu create'i `?productId=` ile açar. Dropzone
yerine ürünün galeri fotoğraflarından **kaynak seçici** (arka uç `_source.webp`'yi kopyalar, istemci bayt
yüklemez); biten her kartta **"Ürüne ekle"** (0 kredi). Galeri doluysa (5/5) **"değiştir" seçici** açılır;
FE sayacı eskimişse arka ucun 409'u yakalanıp aynı seçiciye düşülür.

**Iterate-edit ("Düzenle")** — bitmiş bir görsele **tek küçük değişiklik**, 1 varyasyon ücretine. Giriş iki
yerden (kütüphane kartı kalemi, create sonuç kartı şeridi), ikisi de `?editFrom={assetId}` ile açar ve
`?productId=` ile **birleşir**. Edit modunda sol panel tek talimat kutusuna iner. Arka uçta ayrı tablo yok
— `Kind=Edit` + `SourceAssetId` + `EditInstruction`. **Temiz-baştan deseni UX'e gömülü:** her düzenleme =
somut bir görsel + TEK talimat; zincirleme değişiklik yeni sonucun üzerinden yeni bir job'dur, talimatlar
birikmez.

**Print/4K ("4K Baskı")** — beğenilen görselin piksel piksel büyütülmesi; kural **asla 4K'da yeniden
üretme**. Giriş iki yerden; tek tık 1 kredi çektiğinden ikisi de `ConfirmDialogHelper.confirmAction`
onayından geçer. `Kind=Upscale` + `SourceAssetId` (edit'in kolonları paylaşılır, migration gerekmedi);
model `AiStudio:FalAi:UpscaleModelId` (default `fal-ai/seedvr/upscale/image`, ≈$0.001/MP), hedef
`UpscaleTargetLongEdge` (4096 px ≈ 300 DPI'da ~34 cm). DTO `IsUpscale` taşır (rozet + buton gizleme).

**Create sayfası — galeri-öncelikli düzen.** Üç bölge: **üst şerit** (kaynak · kanal · adet 1-4 — ürün tipi
seçici YOK), **merkez galeri** (büyük kapaklı yaratıcı yön galerisi) ve **yapışkan alt eylem çubuğu**
(serbest metin + maliyet + Üret). İş yaşarken merkez galeri sonuçlara döner: kanal-oranlı iskelet kartlar →
sonuç kartları. Sonuç kartında **"Yeniden üret" menüsü** — dört preset (Benzerini üret / Daha cesur / Daha
sade / Farklı açı), her biri kimlik-kilitli ve **ücretli**, `jobs/edit`'ten geçer — ayrı **"Ürün bozuk
çıktı"** yalnız analitik. Başlıktaki "?" rehber drawer'ını açar. Edit modu tek talimat kartına iner;
reproduce modunda galeri gizlenir.

**Kütüphane frontend'i** — paged galeri, per-item indirme menüsü, sil, ürüne bağla, favori yıldız overlay'i
(optimistic `favoriteOverrides` Map signal'i, `groupBy → debounceTime → switchMap` per-item debounce),
"bu tarzda üret" + "Düzenle" + "4K". İndirme `HttpClient` blob ile yapılır (auth cookie taşınsın diye;
üretilen istemci binary yanıtı metin olarak tipler — bkz. [API-CLIENT.md](API-CLIENT.md)).

**İndirme menüsü** paylaşılan bir bileşendir (`features/ai-studio/download-menu`): sayfa başına **tek
örnek**, tetikleyici `downloadMenu().open(event, assetId, filenameStem?)` çağırır — sonsuz kaydırmada kart
başına ayrı popup DOM'u şişirmesin diye. `AiStudioClient`'a doğrudan bağımlı olduğu için `shared/ui/`
değil `features/ai-studio/` altında.

### Kütüphanenin ikinci kitlesi — SuperAdmin küratör

Aynı sayfa, iki rol. `/ai-studio/library` `canManageStoreOrSuperAdminGuard` ile korunur; ebeveyn `/ai-studio`
genişledi, daraltma çocuklara indi — create ve ilham galerisi `canManageStoreGuard`'da kaldığından
**SuperAdmin create sayfasına asla ulaşamaz** (guard `UrlTree` döndürür → `/home`). Küratör modunda:

- **Filtreler:** `<app-tenant-autocomplete>` + `<app-user-filter>` (ürün listesindeki desenin aynısı).
  Tenant değişimi kullanıcı filtresini **tek model yazımında** temizler. Bu beş bileşen `features/products/`
  altından `shared/ui/`'ye taşındı — ikinci tüketici `shared/`'ı hak ettirdi.
- **Rozetler:** asset id (`#123`) + tenant adı, sol-üst `pointer-events-none` yığınında (zoom tıklamasını
  yutmasınlar diye).
- **Kart aksiyonları:** görüntüle + indir + **"İlhama ekle"**. Favori/düzenle/4K/bu-stilde-üret/
  ürüne-bağla/sil gizli — hepsi sahip kiracının verisine yazar veya kredisini harcar. Gizleme **güvenlik
  sınırı değil**, dürüst arayüzdür; sınır endpoint politikasıdır.

---

## 6.1 İlham Galerisi

SuperAdmin'in kütüphaneden seçip tüm kiracılara sunduğu görseller. Kuyumcu galeriyi gezer, "bunun gibi
üret" der, tarif **kendi ürün fotoğrafına** uygulanır — recipe-reuse yolunun platform-sahipli ikizi, normal
kredi ücretiyle.

**Kaynak asla açıklanmaz, ve bu bir kural değil tip sistemidir.** Tenant'ın eriştiği
`AiStudioInspirationDto`'da kaynak alanı **hiç yoktur** — ne tenant, ne asset id, ne kaynak fotoğraf URL'i.
Küratörlük ekranı ayrı bir `AiStudioInspirationAdminDto` okur. Tek DTO'da koşullu null'lanan bir alan, bir
gözden geçirme kayması uzaklıkta sızıntı olurdu.

| Entity | Taban | Alanlar |
| --- | --- | --- |
| `AiStudioInspiration` | `FullAuditableEntity<int>` — **`ITenantEntity` DEĞİL**, platforma ait | `AssetKey` (platformun kendi S3 kopyası) · köken: `SourceTenantId`, `SourceAssetId` (düz skaler, **FK yok**) · tarif: `CreativeDirectionKey`, `RecipeJson`, `ComposedPrompt`, `ModelId`, `Seed`, `Channel`, `Tier`, `JewelryType`, `Angle` · küratörlük: `Title` (opsiyonel), `Note`, `IsActive` · `UseCount`. **Manuel sıra kolonu bilerek yok** — yalnızca en-çok-kullanılan sıralamasında eşitlik bozabilirdi, ki bunu `Id` zaten kimseye elle mutlak sayı saydırmadan yapıyor; kullanım biriktiği anda da tamamen etkisizleşip küratörlük ekranında hiçbir şey yapmayan bir kontrol bırakırdı |
| `AiStudioInspirationFavorite` | Taban sınıf yok, `ITenantEntity` | Bileşik PK `(TenantId, InspirationId)` + `FavoritedAt`. Çift kimliğin kendisi → "tenant başına tek yıldız" handler kontrolü değil **DB garantisi**; yıldız kaldırma hard delete |

**Görsel kopyalanır, referans verilmez.** `IAiStudioAssetService.CopyToInspirationAsync` sunucu tarafı S3
`CopyObject` yapar (`{prefix}/inspirations/{guidv7}.webp`) — bayt uygulamadan geçmez, ikinci kayıplı nesil
yok. Tarif alanları da satıra yazılır. Böylece ilham, kaynak asset'in silinmesini **ve kaynak kiracının
kapanmasını** atlatır; `SourceTenantId`/`SourceAssetId` için bilerek FK üretilmemiştir (FK olsaydı tenant
silme ya galeriyi uçururdu ya silmeyi bloklardı).

> **Serbest metin sessiz bir ifşa yoludur.** `RenderRecipe.UserDirection` kaynak kuyumcunun kendi
> yazdığıdır ve reproduce onu bilerek taşır (bir *kalite* özelliği). Oraya marka veya mağaza adı yazılmış
> olabilir; aynen kopyalanırsa **her diğer kiracının prompt'una** uygulanır ve hiçbir DTO denetimi
> yakalayamaz, çünkü yanıtta hiç görünmez. Bu yüzden promote bir diyalogdur: metin küratöre
> **düzenlenebilir alan** olarak gösterilir, komut (temizlenmiş olabilecek) değeri ilhamın **kendi**
> `RecipeJson`'ına yazar, runner asla kaynak asset'in tarifine geri düşmez.

**Endpoint'ler** — `/api/ai-studio/inspirations`, iki politika alt-grubu:

| Politika | Method | Route | İş |
| --- | --- | --- | --- |
| `CanManageStore` | GET | `""` | Galeri (paged). Varsayılan sıra `UseCount desc, Id desc` — eşitlikte en yeni önce; `creativeDirectionKey` + `favoritesOnly`; yalnız `IsActive` |
| `CanManageStore` | PUT | `{id}/favorite` | Çağıran kiracı için yıldızla/kaldır (idempotent, hedef-durum) |
| `SuperAdmin` | POST | `""` | **Promote** → 201 + id; 409 `AlreadyPromoted` |
| `SuperAdmin` | GET | `curation` | Küratörlük listesi (de-liste edilenler dahil) — kaynağı adlandırmaya izinli **tek** yüzey |
| `SuperAdmin` | PUT | `{id}` | Başlık ve iç not — ikisi de opsiyonel, boş göndermek temizler. Görsel ve tarif promote'tan sonra **değişmez** — değiştirmek, o satırdan zaten üretmiş kuyumculara gösterileni sessizce başkalaştırırdı |
| `SuperAdmin` | POST | `{id}/set-active` | Yayınla/gizle. De-liste edilen satır galeriden düşer ama **çözülebilir kalır** — o an render eden iş ödediği görünümü alır |
| `SuperAdmin` | DELETE | `{id}` | Soft delete. S3 objesi **bilerek bırakılır**: geri alınabilen bir satır, altından silinmiş objeyle bozuk görsel olarak geri gelirdi |

**"Bunun gibi üret" paralel bir işaretçidir.** `?recipeFrom=` bir `AiStudioAsset` id'sini tenant kapsamlı
çözer, yani bir kiracı başkasının asset'ini çözemez. İlham yolu kendi işaretçisini alır:
`AiStudioJob.SourceInspirationId` (düz skaler, FK yok). Yön çözümlemenin ve
`LoadReproduceRecipeAsync`'in **ilk** dalı ilhamdan okur; kaynak asset hiç sorgulanmaz, hiçbir DTO'ya
girmez. Validator ikisini **karşılıklı dışlar** — istemci birleşim tipiyle engelliyor, telde bunu
engelleyen tek yer burasıdır.

**`UseCount`** `CreateAiStudioJobCommandHandler`'da **commit sonrası** blokta `ExecuteUpdateAsync` ile
atomik artırılır. Başka hiçbir noktada değil: galeri okumasında artırmak sonsuz kaydırmada her ziyarette
her sayacı şişirirdi (sayacın var olma sebebi olan oyunlama vektörü); runner'da iş bitince artırmak sayacı
bir render süresi geriden gösterirdi ("en çok kullanılan" = "en çok **seçilen**", seçim create anında
olur); işin transaction'ı içinde olsaydı bir sayaç hatası ücretli işi düşürebilirdi. **İş başına bir
artış**, varyasyon başına değil.

> **Galeri önbelleklenemez ve öyle kalmalı.** `UseCount` invalidation hattının dışında yazılır,
> `IsFavorite` ise kiracı başınadır. Biri "performans için" `ICacheableQuery` eklerse en-çok-kullanılan
> sıralaması **kalıcı olarak donar.** `CacheTags`'e bu özellik için sabit eklenmemiştir — bilinçli bir
> no-op.

**Frontend, üç yüzey:**

- **Tenant galerisi** (`/ai-studio/inspirations`) — kütüphaneyle aynı iskelet (`TableState` + sonsuz
  kaydırma + `ImagePreview`), iyimser favori, kart başına iki aksiyon (yıldız + "Bunun gibi üret"). Asset id,
  tenant adı, oluşturan, sil, 4K, ürüne-bağla **yok**.
  - **Tek kontrol satırı, filtre paneli yok:** görünüm anahtarı (`Tümü · Yeni eklenenler · Favorilerim`,
    `p-selectbutton`) + sahne seçici. Açılır-kapanır panel bilerek kaldırıldı — tek bir seçiciyi gizleyebilen
    bir panelin içine koymak tören, ve seni boş bir görünümde bırakabilen kontrol kaybolan şey olamaz.
    Görünüm **filtre kriterlerinde değil kendi signal'inde**: "Temizle" seni başka bir görünüme atmamalı ve
    görünüm seçmek aktif-filtre rozetini yakmamalı. `params` reaktif bir computed olduğundan signal'i orada
    okumak yeniden çekmeye yeter.
  - **Kullanım sayısı kartlarda gösterilmez** — genç bir galeride sayaç, özelliğin aleyhine reklamdır. Yerine
    **ilk üç karta sıra rozeti** (1·2·3), yalnız o kartın `useCount > 0` olduğunda: sıfırdayken sıra
    sadece en-yeni-önce olduğu için madalya kurgu olurdu. Rozet sayıyı gizleyip sıralamayı gösterir — sayacı
    saklama kararıyla "en çok kullanılan başta" mesajını aynı anda tutmanın tek yolu.
- **Küratörlük ekranı** (`/platform/ai-studio-inspirations`, sınıf `AiStudioInspirationAdmin` — tenant
  bileşeninden farklı ad, import'lar belirsizleşmesin): tablo düzeni, çünkü iş satırlar arası köken/kullanım
  taramaktır. Küçük resim, başlık, sahne, kullanım sayısı, kaynak kiracı + asset id, yayın anahtarı,
  düzenle/sil.
- **Promote diyaloğu** (`library/promote-dialog`) — tek tüketicisi olduğu için `shared/` değil kütüphanenin
  yanında. Başlık + iç not + **serbest metin gözden geçirme alanı**.

**Menü:** SuperAdmin'in AI Studio girişleri "Platform Yönetimi"nden çıkıp kendi üst düzey **"AI Studio"**
grubuna toplandı (`key: 'ai-studio'`): Kütüphane · İlham Galerisi · Yönlendirmeler · İstatistikler. Tenant
navigasyonu değişmedi.

---

## 7. Görsel Sağlayıcı

**İki gerçek sağlayıcı, tek hat.** fal.ai ve kie.ai aynı `IAiImageProvider` seam'inin arkasındadır ve
`AiStudio:Provider` ile **restart'sız** değiştirilir (fiyat, kota ve en çok **çıktı kalitesi**
karşılaştırılabilsin diye). Her şey koşulsuz kayıtlıdır; yalnız `AddScoped<IAiImageProvider>` factory'si
config'i okur. **Scoped** olması kritik: Hangfire iş başına DI scope açtığından sağlayıcı iş boyunca
sabitlenir — ortada yapılan bir config değişikliği tek işi iki satıcıya bölemez.

### Seam

| Üye | Ne yapar |
| --- | --- |
| `EditModelFor(tier)` · `UpscaleModelId` | Aktif sağlayıcının model id'si. Runner bunu **sağlayıcıya sorar**, bir satıcının options bölümüne uzanmaz — damgalanan model ile çalışan model ayrışamaz |
| `PrepareSourceAsync(imageUrl)` | Kaynağın **hangi biçimde seyahat edeceğine sağlayıcı karar verir**: varsayılan yolda presigned URL aynen geçer (tek bayt sunucudan geçmez), cutout açıksa bellekteki PNG. Dönen `ProviderImageInput` `IAsyncDisposable` |
| `GenerateVariationsAsync(inputs, specs)` | Spec başına bir çıktı, **spec sırasında**; kısmi başarı çağıranın |
| `UpscaleAsync(imageUrl)` | Print/4K piksel büyütme — içerik birebir korunur |

### Üç implementasyon

| Impl | Ne zaman | Davranış |
| --- | --- | --- |
| `StubAiImageProvider` | **Default** (`Provider=Stub`) | Deterministik placeholder; spec başına hue/brightness kayması + kanal oranına crop. Model id'si dürüstçe `stub/edit/{tier}` damgalanır |
| `QueuedImageProvider` + `FalAiDialect` | `Provider=FalAi` + key | fal.ai queue API |
| `QueuedImageProvider` + `KieAiDialect` | `Provider=KieAi` + key | kie.ai jobs API |

**Tek orkestratör, iki lehçe.** `QueuedImageProvider` submit→poll→indir hattının **tamamını** tek nüsha
tutar: eşzamanlı fan-out ve throw'da kardeş stream'lerin dispose'u, çift faturalama koruması,
`TimeProvider` deadline'ı, `ResultBoundary` catch disiplini, stream sahipliği, indirme + yeniden kodlama,
data URI, ranged header probe. Satıcıya özel olan **yalnız** `IAiImageDialect`: model id'leri, üç
operasyonun gövdeleri, submit ve poll.

| | fal.ai | kie.ai |
| --- | --- | --- |
| Auth | `Authorization: Key <k>` | `Authorization: Bearer <k>` |
| Submit | `POST {BaseUrl}/{modelId}` — model **URL yolunda** | `POST /api/v1/jobs/createTask`, model **body'de** |
| Handle | `{status_url, response_url}` | `{data:{taskId}}` |
| Poll | `GET status_url` → `COMPLETED` → **ikinci hop** `GET response_url` | `GET /api/v1/jobs/recordInfo?taskId=` — tek okuma |
| Durumlar | `IN_QUEUE`/`IN_PROGRESS`/`COMPLETED` | `waiting`/`queuing`/`generating`/`success`/**`fail`** |
| Sonuç | `{images:[{url}]}` veya `{image:{url}}` | `resultJson` — **çift kodlanmış JSON string** |
| Hata sinyali | HTTP status | **HTTP hep 200**; gerçek durum gövdedeki `code` |

> **kie'nin üç tuzağı**, üçü de canlı API'ye karşı doğrulandı ve `KieAiDialectTests` ile sabitlendi:
> **(1)** hatalar HTTP 200 ile gelir (geçersiz key `200` + `{"code":401}`), yani `IsSuccessStatusCode`
> anlamsızdır — her yanıt parse edilmek zorunda. **(2)** `resultJson` JSON içinde JSON **string**'idir,
> ikinci kez parse edilir. **(3)** `failCode`/`failMsg` başarıda `null`'dır, dokümandaki boş string değil.

**Terminal hata.** kie'nin gerçek `fail` state'i sayesinde bir moderasyon reddi ~2 saniyede döner. Aynı
sınıflandırma fal'da mevcut bir hatayı da düzeltti: status okumasındaki non-2xx yanıtın `else`'i yoktu,
sessizce yutulup 180 sn timeout'a kadar poll ediliyordu — bir 422 üç dakika sonra "timeout" olarak
raporlanıyor ve kredi o süre boyunca tutuluyordu. Artık kesin statüler (400/401/402/403/404/422) anında
`Failed`, geçici olanlar (429/5xx) `Pending`.

### Model-başına istek profilleri

`ImageModelCatalog` **(vendor, modelId)** çiftine göre çözer. **Nano Banana 2 her iki satıcıda da tek edit
modelidir ve iki tier'i de karşılar** — ayrım kendi `resolution` kovasında (2K/1K), iki farklı modelde
değil. Bu yüzden DI'a satıcı başına **tek** profil kayıtlı:

| Profil | DI | Girdi anahtarı | Boyut | Ekstra |
| --- | --- | --- | --- | --- |
| `FalNanoBananaEditProfile` (`nano-banana*`) | **kayıtlı** | `image_urls` | `resolution` 2K/1K | `seed`, `safety_tolerance`, ayrı `system_prompt` |
| `KieNanoBanana2Profile` (`nano-banana-2`) | **kayıtlı** | **`image_input`** | `resolution` 2K/1K | prompt ≤20000 |
| `FalMaiImageEditProfile` (`mai-image*`) | rafta | `image_urls` | model seçer | 4:5 yok → 3:4 |
| `KieNanoBananaEditProfile` (`google/nano-banana-edit`) | rafta | `image_urls` | **yok** | prompt ≤5000 |

> **"Rafta"** = sınıf ağaçta duruyor ve testleri koşuyor ama DI'a **kayıtlı değil**. Şeması canlı API'ye
> karşı doğrulanmış, geri dönmek tek satır kayıt + config demek. Kayıtlı olmadığı için `Resolve` o id'de
> `null` döner ve sağlayıcı yanlış gövde kurmak yerine **temiz hata** verir.

> **Çakışma tuzağı.** İki satıcının da id'si "nano-banana" içerir; yalnız aileye bakan bir eşleşme kie'nin
> modeline **fal şeklinde gövde** kurardı. Profiller bu yüzden `Vendor` etiketi taşır
> (`ImageModelProfileTests` sabitler).

> **kie'de `system_prompt` kanalı yok** — kimlik kilidi tek `prompt`'a katlanır. **Önce kimlik, sonra
> sahne:** karakter sınırı aşılırsa kırpılan taraf yaratıcı yarıdır.

### Konfig

| Bölüm | İçerik |
| --- | --- |
| `AiStudio:Provider` | `Stub` / `FalAi` / `KieAi` — **hot-reload**, sonraki işte geçerli |
| `AiStudio:Queue` | `PollIntervalSeconds`, `PollTimeoutSeconds`, `UpscaleTargetLongEdge`, `SkipBackgroundRemoval` |
| `AiStudio:FalAi` | `BaseUrl`, `ApiKey`, `SocialModelId`, `PremiumModelId`, `BackgroundRemovalModelId`, `UpscaleModelId`, `SafetyTolerance` |
| `AiStudio:KieAi` | aynı alanlar |

`Queue` bölümü **satıcı-nötrdür ve bilinçli olarak paylaşılır**: bunlar bizim hattımızı tarif eder, bir
satıcının wire protokolünü değil. Her satıcıya kopyalansaydı `Provider`'ı çevirmek özenle ayarlanmış bir
timeout'u sessizce değiştirebilirdi.

**API anahtarları client-default header DEĞİLDİR** — her lehçe kendi anahtarını istek-başına ekler (options
sıcak okunur; default header client kurulurken sabitlenir). İndirme/probe **ayrı, kimliksiz** bir
`aistudio-io` client'ı kullanır: presigned S3 URL'leri fazladan `Authorization` taşıyan isteği reddeder, ve
ayırma bunu yapısal garanti hâline getirir.

### kie'de bilinen sınırlar

- **Base64 data URI reddedilir.** Varsayılan yol URL geçtiği için etkilenmez; ama
  `SkipBackgroundRemoval=false` iken cutout yalnız bellekte doğduğundan kie'ye ulaştırılamaz — profil
  `AcceptsInlineImageData=false` der ve hat **temiz bir hatayla** düşer, uzak 500 beklemez.
- **Upscale faktörü ayrık** — `topaz/image-upscale` yalnız `"1"`/`"2"`/`"4"` kabul eder, dolayısıyla
  `UpscaleTargetLongEdge` kie'de **en yakın** karşılanır.
- **Hesap limiti** 10 saniyede 20 task; eşzamanlı tenant'larda 429 mümkün ve `Retryable`. kie `code:500`'ü
  payload doğrulama için de kullandığından 500 **retry edilmez**.

---

## 8. Depolama & CDN

`IAiStudioAssetService` → `AiStudioAssetService`, S3-backed.

- **Key şeması:** `{prefix}/{tenantId}/{jobId}/source.webp` ve `.../{index}.webp`; ilham kopyaları
  `{prefix}/inspirations/{guidv7}.webp`. Prefix `aws.S3.AiStudioKeyPrefix` (default `ai-studio`) —
  `inspirations/` öneki iş anahtarlarıyla çakışamaz (onlar sayısal tenantId ile başlar).
- `UploadSourceAsync` — paylaşılan `ImageDecoder` ile validate + normalize (EXIF-strip), Q90 + 2048px cap
  (product source ile birebir aynı standart). `UploadVariationAsync`, `DownloadResizedAsync` (Q85),
  `PutAsync`, `CopySourceAsync`, `CopyToInspirationAsync`. `DownloadAsync` **private**.
- **Paylaşılan görsel çekirdeği:** decode/validate/encode `Infrastructure/Services/Images/` altında —
  `ProductImageService` ile bire bir aynı kod yolu.
- **Hata teşhisi:** `PutAsync` hataları `AiStudioErrors.StorageFailed(operation, exception)` döner → S3
  nedeni job'un `FailureReason`'ına ve log'a yazılır, **API cevabına çıkmaz.**
- **URL'ler:** `GetAssetUrl` → CloudFront imzalı URL (browser teslimi, CDN caching);
  `GetExternalDownloadUrl` → 15 dk TTL'li S3 presigned GET (harici servisler için, CF'ten bağımsız).

---

## 9. Cross-Cutting

- **Güvenlik:** job/channels/favorite/link → `CanManageStorePolicy`; `library` + `download` →
  `CanManageStoreOrSuperAdminPolicy` (§6); paket/yön/ilham CRUD → `SuperAdminPolicy`; bakiye/defter →
  `TenantAdminOrSuperAdminPolicy`. Tenant izolasyonu global query filter ile otomatik. `[FromForm]` create
  endpoint'i `.DisableAntiforgery()`. `/hangfire` sadece SuperAdmin.
- **Cache:** `CacheTags`'te `CreditWallet`, `CreditPackages`, `AiStudioDirections` (dil-bazlı partition +
  imzalı thumbnail URL'i nedeniyle UTC gece-yarısına bağlı TTL). Kütüphane ve İlham Galerisi
  **önbelleklenmez** (§6.1).
- **Lokalizasyon:** hata kodları + statik UI etiketleri 6 dosyada (`AppTranslations.{tr,en,de}.json` +
  `i18n/{tr-TR,en-US,de-DE}.json`). Yön adları backend'de `AiStudio.Direction.{key}.*` ile lokalize.
- **Routing/menü:** `/ai-studio` lazy `aiStudioRoutes` (root = create, `/library`, `/inspirations`).
  Boş yol rotası `pathMatch: 'full'` **zorunlu** — yoksa prefix eşleşir ve `canMatch`'i kardeş rotalarda da
  koşup `UrlTree` ile navigasyonu iptal eder.

---

## 10. Veritabanı

DbSet'ler: `CreditPackages`, `CreditLots`, `CreditTransactions`, `AiStudioJobs`, `AiStudioAssets`,
`AiStudioAssetEvents`, `CreativeDirections`, `AiStudioInspirations`, `AiStudioInspirationFavorites`.
Konfigürasyonlar [Data/Configurations/](../src/backend/Infrastructure/Data/Configurations/); seeder'lar
`DatabaseSeeder`'da kayıtlı.

Şemayı bugünkü hâline getiren migration'lar [Data/Migrations/](../src/backend/Infrastructure/Data/Migrations/)
altında (`AiStudioDirectionEngine` · `AiStudioCreditRepricing` · `AiStudioCreditsDecimalBalance` ·
`AiStudioDropVariationIntent` · `AiStudioIterateEdit` · `AiStudioInspirationGallery`). Not edilmeye değer
tek şey **`AiStudioInspirationGallery`**: `SourceTenantId`/`SourceAssetId`/`SourceInspirationId` için
**FK üretilmez** (bilerek — tenant silme galeriyi uçurmasın, asset purge ilhamı kırmasın) ve iki indeks
kurar: galerinin tek sıcak sorgusu için `{IsActive, CreativeDirectionKey, UseCount DESC}` ve "iki kez
promote"yi DB garantisine çeviren filtreli unique `{SourceAssetId}`
(`WHERE SourceAssetId IS NOT NULL AND IsDeleted = 0`). Filtresiz varsayılan sıralama teknik olarak ikinci
bir indeks isterdi — el küratörlüğündeki bir galeri onlarca-birkaç yüz satır olduğundan **eklenmedi**;
~10k satırı geçerse eklenir.

> **`AiStudioChannels` bir tablo değildir** — kod-içi static reçete tablosu. Job/asset'te yalnız `Channel`
> enum'u (int) saklanır.

> **Hangfire tabloları EF migration'a dahil değildir** — `[HangFire]` şeması ilk açılışta otomatik kurulur
> (`PrepareSchemaIfNecessary`), DDL izni gerektirir.

---

## 11. Konfigürasyon

```jsonc
// appsettings.json (commit edilebilir, secret YOK)
"AiStudio": {
  "Provider": "Stub",                 // "FalAi" | "KieAi"
  "WelcomeCredit": { "Enabled": true, "Credits": 100, "ValidityDays": 30 },
  "FalAi": {
    "BaseUrl": "https://queue.fal.run",
    "SocialModelId": "fal-ai/nano-banana-2/edit",
    "PremiumModelId": "fal-ai/nano-banana-2/edit",
    "BackgroundRemovalModelId": "fal-ai/birefnet/v2",
    "SkipBackgroundRemoval": true,   // VARSAYILAN: cutout atlanır, kaynak DİREKT edit modele gider
    "PollIntervalSeconds": 2,
    "PollTimeoutSeconds": 300,
    "SafetyTolerance": "2"           // "1" en katı – "6" en serbest
    // UpscaleModelId ("fal-ai/seedvr/upscale/image") + UpscaleTargetLongEdge (4096) = kod default'ları
  },
  "Anthropic": { "BaseUrl": "https://api.anthropic.com", "Model": "claude-haiku-4-5-20251001", "MaxTokens": 2048 },
  "OpenAi":    { "BaseUrl": "https://api.openai.com", "Model": "gpt-5-mini", "MaxTokens": 2048,
                 "ReasoningEffort": "low" },   // yalnız gpt-5* modellerde gönderilir
  "Planner":   { "Provider": "Anthropic" }     // "Anthropic" | "OpenAi"
},
"aws": { "S3": { "AiStudioKeyPrefix": "ai-studio" } }
```

**Secret'lar** `src/backend/Api/.env` (git-ignored; prod'da gerçek env override eder), `__` = nested:

```ini
AiStudio__Provider=FalAi
AiStudio__FalAi__ApiKey=<fal-key>
AiStudio__Anthropic__ApiKey=<anthropic-key>
AiStudio__OpenAi__ApiKey=<openai-key>
AiStudio__Planner__Provider=Anthropic
```

`ApiKey` **asla** `appsettings.json`'a yazılmaz. `Provider=FalAi` iken fal anahtarı yoksa uygulama açılışta
hata verir; planlayıcı anahtarlarının eksikliği ise **startup'ı engellemez** — bilinçli asimetri.

**Hangfire** ayrı konfig gerektirmez: uygulama bağlantısını paylaşır, şemasını otomatik kurar, dashboard
`/hangfire`, worker sayısı varsayılan (`ProcessorCount * 5`).

---

## 12. Kapsam Dışı Kararlar

Bilerek yapılmayanlar — **bekleyen iş değildir.** Yeniden önermeden önce buraya bak.

- **Ürün-only; on-model/try-on ayrı hat.** Gerçek mm ölçü + takma noktası + anatomi/izin ister.
- **Cutout (BiRefNet) varsayılan KAPALI.** NB2 in-context editing ürünü yerinde korur; cutout ince
  zincir/tırnak kenarını yanlış kesip kendisi bozulma sebebi olabiliyor. Kod duruyor, `false` ile açılır.
- **Bedava re-render YOK.** "Ürün bozuk çıktı" yalnız analitik sinyaldir — bedava re-render suistimale açık.
- **Ağır kimlik QA (DINO/LPIPS/Delta-E) hard-gate YOK.** LPIPS hizalamaya duyarlı, DINO "aynı yüzük mü?"
  ölçmez, Delta-E kontrollü ışık ister. Savunma: güçlü kimlik-lock + açıyı zorla değiştirmemek + iyi kaynak.
- **Çoklu-model router YOK.** Seam açık, ama router/benchmark/karmaşık fallback yapılmadı.
- **Kredi decimal**, "iç birim/`CreditUnits`" fikri reddedildi — cüzdan uçtan uca `decimal(9,2)`.
- **Otomatik ödeme gateway'i yok ve olmayacak.** Satın alma manuel: tek transaction'da `Payment` +
  `CreditLot` + ledger satırı. Idempotency `Payments(TenantId, TransactionReference)` filtered unique index.
- **Çökme sonrası auto-resume yok.** Guard işi `Render.Interrupted` ile kapatır + iade eder; tenant yeniden
  oluşturur. Kredi güvenliği, parça-state'ten resume karmaşıklığına tercih edildi.
- **Kalıcı orphan-sweep job yok** (accept + observe). Artıklar `DeleteManyAsync` choke-point'inde
  `StorageDeletionsFailed` sayacıyla gözlenir.
- **Yazı bindirme (text overlay) ertelendi.** Yapılırsa export anında ImageSharp ile (non-destructive,
  0 kredi), kenar bandı + gradient scrim, 2-3 küratörlü font — serbest editör değil.
- **Görsel-referans, çoklu-ürün kompozisyonu, model A/B ertelendi.** Seam'ler hazır; A/B için
  `SocialModelId`/`PremiumModelId` zaten per-tier sürülebilir.
- **Fallback edit modeli (MAI) YOK.** Moderation'a takılan prompt fallback'te de takılır; geri eklemek ucuz.
- **Webhook yok — iki bacakta da polling.** Webhook dışa açık endpoint + imza ister ve kaybolabilir. Eşik:
  dakikada onlarca eşzamanlı render'a çıkılırsa webhook + SSE değerlendirilir.
- **Cutout cache yok** (YAGNI). BiRefNet kuruşluk ve saniyelik; içerik-hash'li cache obje ömrü yönetimi
  getirirdi.
- **Kimlik QA hakemi / style-lock — kanıt bekliyor.** Hakem de hata yapan bir modeldir (pavé taş sayımı
  zayıf) ve yanlış alarm sapmadan çok yıpratır. Geri gelme şartı: bozuk görseller düzenli çıkarsa.
- **"Kalanları tekrar dene" butonu kaldırıldı** — eksikleri değil listenin ilkini üretiyordu. Kısmi teslim +
  varyasyon-bazlı iade duruyor; sıklık `LogPartialSuccess` ile ölçülür.
- **Asset silme soft-delete.** Kredi ödenmiş görselin kalıcı silinmesi telafisizdi ve "beğenilmedi"
  kanıtını siliyordu. S3 baytları korunur; çöp kutusu ekranı ileriye bırakıldı.

**Beğeni analitiği** — her varyasyonun doğumu (`Produced`) ve her kuyumcu eylemi `AiStudioAssetEvents`'e,
doğum künyesinin (yön/kanal/tip) kopyasıyla yazılır; analitik asset ömründen bağımsız. Komutlar
`AiStudioAssetEventOccurred` yayınlar, tek dinleyici yazar, best-effort. Ekran `/platform/ai-studio-stats`
(mercek = Direction/Channel/JewelryType; planlayıcının `Concept`'i kasıtlı olarak eksen **değil** — yüksek
kardinaliteli).

> **Sayım semantiği:** `Produced`/`Deleted` yapısal olarak görsel-başına-bir → düz `COUNT`. `Liked` ve
> `ProductChanged` kuyumcu-tetiklemeli, yani tekrarlanabilir → **görsel bazında `DISTINCT`**. Düz
> sayılsalardı `ProductChangedRatePercent` %100'ü aşabilirdi.

**Çıktı-kalitesi değerlendirme döngüsü — future.** Kuzey-yıldızı yalnız gerçek render kalitesi ölçülürse
kanıtlanır; pipeline'ın yeşil olması yetmez. Sırayla: (a) favori/indir/ürüne-bağla sinyallerini kalite
skoruna bağla, (b) yön/kanal/model başına kazanan-varyasyon istatistiği, (c) model A/B'yi bu metrikle sür.

---

## 13. Dosya Haritası

**Backend** — Domain: [Credits/](../src/backend/Domain/AiStudio/Credits/) ·
[Studio/](../src/backend/Domain/AiStudio/Studio/) · Application:
[AiStudio/](../src/backend/Application/AiStudio/) + seam'ler
[Common/Interfaces/AiStudio/](../src/backend/Application/Common/Interfaces/AiStudio/) · Servisler:
[Services/AiStudio/](../src/backend/Infrastructure/Services/AiStudio/) · Orchestration:
[Services/Background/](../src/backend/Infrastructure/Services/Background/) · Endpoint'ler:
[Api/Endpoints/](../src/backend/Api/Endpoints/) (`AiStudio.cs`, `AiStudioCredits.cs`,
`AiStudioDirections.cs`, `AiStudioInspirations.cs`)

**Frontend** — [features/ai-studio/](../src/angular/src/app/features/ai-studio/) ·
[features/platform/](../src/angular/src/app/features/platform/) (ai-studio-directions,
ai-studio-inspirations, ai-studio-stats) ·
[credit-wallet/](../src/angular/src/app/features/admin/subscription/subscription-view/credit-wallet/)

---

## 14. Ticari Model

**KuyumSmart AI+** tüm AI destekli içerik/görsel/kampanya kabiliyetlerinin çatı adıdır; **AI Studio** ilk ve
şu an tek modülüdür. Planlanan sıra: AI Content Assistant (caption/hashtag/açıklama) → AI Campaign Engine →
AI Brand Kit → AI Reel Engine (compute maliyeti + tutarlılık zorluğu nedeniyle bilinçli en sona).

**Neden prepaid kredi — neden seat veya aylık abonelik değil** ("abonelik yapsak mı?" tartışması yeniden
açılırsa buradan başla):

- **AI maliyeti kullanıcı sayısıyla lineer artmaz** — 2 kişilik ekip yoğun, 10 kişilik ekip az üretebilir.
  Seat-bazlı satış compute'u yanlış eksende fiyatlar.
- **Kullanım düzenli dağılmaz** — sezon/kampanya döneminde yoğun, aylarca az. Otomatik aylık çekim esnafta
  "boşuna her ay para gidiyor" direnci üretir.
- **Prepaid operasyonu sadeleştirir** — başarısız recurring ödeme, kart güncelleme, iptal akışları ilk faza
  taşınmaz.
- **Satılan birim kredi, "görsel sayısı" değil** — kullanıcı yalnız seçtiği görseli sayar, sistem maliyeti
  üretilen TÜM varyasyonlarda oluşur. "1 kredi = 1 standart görsel" maliyeti doğru temsil eder.

**Başarı ölçütleri** (hedef tanımları, henüz ölçülmüyor): ilk varyasyona ulaşma < 20 sn · varyasyon seçme
oranı (favori/indir/bağla) %25+ · "ürün bozulmuş" oranı < %5 · ilk 90 gün paket satın alma oranında anlamlı
büyüme. Ölçüm altyapısı §12'deki değerlendirme döngüsüne bağlanır.
