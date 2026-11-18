# AI Studio Sistemi

Tek bir ürün fotoğrafından yaratıcı yöne (`CreativeDirection`) dayalı görsel varyasyonlar üreten, prepaid
kredi ile satılan AI+ modülü: kredi cüzdanı (decimal), Hangfire render hattı, DB-seed'li 10 yaratıcı yön
(+ gizli `auto`), kanal ekseni, vision-LLM plan katmanı, fal.ai/kie.ai sağlayıcıları, tenant kütüphanesi
ve küratörlü İlham Galerisi.

> **Görsel üretim standardı** (kanıt tabanı, model seçimi, girdi çekimi, yaratıcı kurallar):
> [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md). **Bu doküman o standardın
> implementasyonudur.** Değişiklik tarihçesi git log'unda — burada yalnız bugünkü hâl yazılıdır.

**Hedef:** .NET 10 / C# 14 / Angular 22

## İçindekiler

[1 Kapsam](#1-kapsam) · [2 Mimari](#2-mimari) · [3 Kredi Cüzdanı](#3-kredi-cüzdanı) ·
[4 Render Hattı](#4-render-hattı) · [5 Yaratıcı Katman](#5-yaratıcı-katman) ·
[6 Kütüphane & Export](#6-kütüphane--export) · [6.1 İlham Galerisi](#61-i̇lham-galerisi) ·
[7 Görsel Sağlayıcı](#7-görsel-sağlayıcı) · [8 Depolama & CDN](#8-depolama--cdn) ·
[9 Cross-Cutting](#9-cross-cutting) · [10 Veritabanı](#10-veritabanı) · [11 Konfigürasyon](#11-konfigürasyon) ·
[12 Kapsam Dışı Kararlar](#12-kapsam-dışı-kararlar) · [13 Ticari Model](#13-ticari-model)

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
| Çoklu varyasyon | `GenerateVariationsAsync` (taban–4, `ICreativeSetPlanner`'ın job-başına planı) |
| İndirme | Tek JPEG, **0 kredi** (`AiStudioExport`) — biçim seçimi yok |
| Kredi | Lot + ledger cüzdanı (**decimal**), FIFO tüketim/iade/expiry |

**Kapsam dışı (sonraki fazlar):** içerik/caption üretimi, batch üretim, marka kiti, kampanya motoru, reel/video.

---

## 2. Mimari

Kökler: [Domain/AiStudio/](../src/backend/Domain/AiStudio/) ·
[Application/AiStudio/](../src/backend/Application/AiStudio/) +
[Common/Interfaces/AiStudio/](../src/backend/Application/Common/Interfaces/AiStudio/) ·
[Infrastructure/Services/AiStudio/](../src/backend/Infrastructure/Services/AiStudio/) ·
[Api/Endpoints/](../src/backend/Api/Endpoints/) ·
[features/ai-studio/](../src/angular/src/app/features/ai-studio/)

```
Domain/AiStudio/
├── Credits/          → CreditPackage, CreditLot, CreditTransaction (decimal), CreditGrant, CreditErrors
└── Studio/
    ├── AiStudioJob, AiStudioJobStatus, AiStudioJobKind, AiStudioAsset, AiStudioErrors
    ├── AiStudioChannel (+AiStudioChannels tablosu), AiImageTier, JewelryType, MetalColour
    ├── Directions/     → CreativeDirection, SurfaceMode, SubjectScale, CreativeDirectionErrors
    ├── Inspirations/   → AiStudioInspiration, AiStudioInspirationFavorite, AiStudioInspirationErrors
    └── Events/         → AiStudioAssetEvent(+Type), AiStudioAssetEventOccurred

Application/
├── Common/Interfaces/AiStudio/  → IAiStudioCreditService, IAiImageProvider, IAiStudioAssetService,
│                                  IAiStudioJobQueue, ISceneComposer,
│                                  ICreativeSetPlanner, IPlannerClient
└── AiStudio/
    ├── Credits/     → Purchase, Grant, CreditPackages (Get), GetBalance, GetLedger
    ├── Stats/       → GetAiStudioLikeStatsQuery (SuperAdmin beğeni analitiği)
    └── Studio/      → Create, Edit, Upscale, GetJob, GetActiveJob, GetAsset, Library, Download,
                       Delete, Link, Favorite, Catalog,
                       Directions (Get/SetActive/Thumbnail), Inspirations (Promote/Get/GetCuration/Favorite/…),
                       Rendering (CreativeBrief/EditBrief/DirectionBrief/RenderRecipe/RenderVariation/
                       RenderSpec/CreativeScenePlan/CreativeSetResult)

Infrastructure/
├── Services/AiStudio/           → CreditWalletService, AiStudioAssetService,
│                                  DirectionComposer + JewelryIdentityRules,
│                                  CreativeSetPlanner + Anthropic/OpenAiPlannerClient,
│                                  FallbackScenePlanner + CreativeScenePlanValidator,
│                                  StubAiImageProvider, AiStudioOptions
├── Services/AiStudio/Providers/ → QueuedImageProvider (satıcı-nötr hat) + IAiImageDialect;
│                                  FalAi/, KieAi/, IImageModelProfile + ImageModelCatalog
├── Services/Images/             → ImageDecoder, ImageEncoding, WebpEncoding, JpegEncoding
│                                  (product ile paylaşılan çekirdek)
├── Services/Background/         → AiStudioRenderJob + AiStudioJobRunner, AiStudioJobQueue (Hangfire),
│                                  AiStudioJobSweeper, CreditExpirySweeper
└── Data/                        → Configurations/, Seeders/ (CreditPackageSeeder, CreativeDirectionSeeder)

Api/Endpoints/    → AiStudio.cs, AiStudioCredits.cs, AiStudioDirections.cs, AiStudioInspirations.cs

Angular/features/ai-studio/                      → create flow, channel/direction-picker, guide, store,
                                                   library, inspirations, download
Angular/features/platform/ai-studio-directions/  → SuperAdmin yön kataloğu
Angular/features/platform/ai-studio-inspirations/→ SuperAdmin küratörlük ekranı
Angular/features/admin/subscription/…/credit-wallet/ → bakiye kartı + defter + satın alma
```

### İki eksenli erişim

Erişim **iki bağımsız eksenin kesişimidir** — ikisi de gerekir:

1. **Modül** — AI Studio sayacın (`TenantModules.Core`) parçasıdır; ayrı bir `AiStudio` modülü artık
   yok (Ekim 2026'da `Core`'a katıldı). Planda `Core` yoksa AI Studio uç nokta grupları
   `ModuleGateEndpointFilter`'da `Subscription.Module.CoreNotEnabled` / 403 döner — istek handler'a
   hiç ulaşmaz.
2. **Kredi bakiyesi** — modül açık olsa bile üretim kredi ister (varyasyon başına 1.0, kanaldan
   bağımsız · 4K upscale 1.0). Cüzdan abonelikten **tamamen bağımsızdır**.

---

## 3. Kredi Cüzdanı

### Entity'ler ([Domain/AiStudio/Credits/](../src/backend/Domain/AiStudio/Credits/))

Üç satır, üç sorumluluk. **`CreditPackage`** katalog şablonudur, tenant'a bağlı değildir ve
**seeder-sahiplidir** — düzenleyen API yok. **`CreditLot`** bakiyenin tek kaynağıdır: bir
satın alma/promo/iade partisi, `ConsumeUpTo`/`Refund`/`Expire` davranışıyla, **`RowVersion`** ile
lost-update koruması. **`CreditTransaction`** değişmez hareket defteridir; `Reference` tüketim/iade
akışlarında korelasyon taşır ama grant akışlarında **bilerek null**'dır (ekran `LotId`'ye düşer), ve tek
mantıksal işlem birden çok lota dokunursa **lot başına bir kayıt** yazılır.

Para uçtan uca **`decimal(9,2)`** — bugün her kanal tam 1.0 çekiyor, kesirli tip kesirli bir ücretin
şema değişikliği istememesi için.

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

Hangfire recurring (`Cron.Daily`, kayıt `RecurringJobsKeeper` — sınıfın kendisiyle, 5 dakikada bir yeniden) + açılışta bir fire-and-forget tur
(down iken lapse olan lot'lar için). Platform kapsamında, `AcrossTenants()` ile tüm tenant'larda `Status==Active &&
ExpiresAt<now` lot'larını `Expire()` eder (kalan krediler için `Expiry` ledger kaydı).
`[DisableConcurrentExecution]` açılış turunun recurring run ile çakışmasını engeller. Eşzamanlı
consume/refund lot rowversion'ını değiştirirse bounded retry (3 deneme, `ChangeTracker.Clear()`); tükenirse
`CreditExpirySweepConcurrencyException` ile run failed işaretlenir. Sweep idempotent → Hangfire retry
çift-forfeit yapamaz.

### Endpoint'ler — [AiStudioCredits.cs](../src/backend/Api/Endpoints/AiStudioCredits.cs) (`/api/ai-studio/credits`)

`balance/{tenantId}` `CanManageStoreOrSuperAdmin` — render edebilen herkes create sayfasındaki bakiyeyi
okumalı; handler SuperAdmin dışındakileri kendi tenant'ına sabitler. `ledger` (paged) TenantAdmin **veya**
SuperAdmin — defter idari konu, create akışının ihtiyacı yok.

### Seed & hoş-geldin kredisi

`CreditPackageSeeder` (**insert-only** — mevcut satırları güncellemez, yalnız yeni kurulumları
belirler): **Studio Starter 100/365g/$20 · Studio Plus 300/$45 · Studio Pro 1000/$120** (kırılımlı
fiyat eğrisi — orta kademe düşüşü öne çıkarır; birim maliyet `AiStudioJob.VendorCredits`'ten ölçülür,
sağlayıcının kart fiyatından tahmin edilmez). Paket adları DB değeri → lokalize edilmez.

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

**Maliyet tarafı ayrı kolonda:** `AiStudioJob.VendorCredits` satıcının bu iş için faturaladığını **satıcının
kendi biriminde** tutar (`IAiImageProvider.VendorCreditsUsed`, iş bitince okunur; raporlamayan satıcıda —
bugün fal — **null**, 0 değil). `CreditsCharged` gelir, bu gider, ve ikisi bağımsız hareket eder: upscale
kuyumcuya sabit 1 kredi yazar ama kie'nin fiyatı faktörle katlanır, yani aynı 1.0 kredi kaynağın kanalına
göre bize 10 ya da 20'ye mal olur. Kolon olmasaydı bu fark yalnız satıcı panelinden elle okunabilirdi.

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

`ICommand<int>, ITenantScoped`. **İki kapalı tip taşır, beş opsiyonel alan değil:**
`AiStudioJobSource` (`Upload` | `ProductImage`) ve `AiStudioJobRecipe` (`Scene` | `ReuseAsset` |
`Inspiration`). "Kaynak yok", "iki kaynak" ve "sahnesiz düz yol" böylece **kurulamaz** — validator'da
kombinasyon kuralı yok, handler'da `!` yok. Ayrıca `VariationCount`, `Channel`, `UserDirection?` (≤500).

JSON'da union olmadığı için tel düz kalır; `AiStudioJobRecipe.From(sceneKey, reuseAssetId,
inspirationId)` **tek çeviri noktasıdır** ve bozuk bileşimi orada reddeder: iki reçete kaynağı birden
(`ConflictingRecipeSources`), sahnesiz düz yol (`SceneRequired`), pozitif olmayan id
(`InvalidRecipeSource`) — üçü de 400.

**`JewelryType` komutta YOK** — ürün yolunda
kategoriden (`JewelryTypeResolver.FromCategoryCode`), upload yolunda `Unknown` başlar ve planlayıcının
vision tespitiyle geri-doldurulur.

Sıra:

1. **Modül gate** — handler'dan önce, uç nokta grubunda (`AiStudio` grubu `Core` ister).
2. **Yaratıcı yön çözümleme** (`ResolveDirectionAsync`) — reçete kapalı bir seçim olduğundan **tek
   dal koşar, öncelik sırası yoktur**:
   - **`Inspiration`** — anahtar ilham satırından okunur; tenant yüklemi gerekmez
     (`AiStudioInspiration` `ITenantEntity` değil). Satırın kendisi `IsActive` süzülür (yoksa 404), ama
     taşıdığı yön anahtarı katalogla **doğrulanmaz** — yoksa bir yönü pasifleştirmek onun altında
     küratörlenmiş her ilhamı geriye dönük kırardı.
   - **`ReuseAsset`** — anahtar kaynak asset'in `CreativeDirectionKey` kolonundan; yön sonradan
     pasifleşse bile çalışır. Asset yoksa `AssetNotFound` (404).
   - **`Scene`** — katalogda var mı (yoksa 404), pasif mi (409). Yalnız bu dal katalogla doğrulanır,
     çünkü yalnız o bir *seçim*; diğer ikisi bir seçimin *kaydı*. `auto` aktiflik kontrolünden
     **muaftır** — kullanıcı adıyla isterse alır, ama artık hiçbir şey onu ihmalle seçmez.
3. **Bakiye ön-kontrolü** — maliyet = `VariationCount × AiStudioChannels.CreditCost(Channel)`; yetmezse
   `InsufficientBalance` (402). Tek doğruluk kaynağı `AiStudioChannels` — premium job'un Social maliyetiyle
   kontrol edilmesini de engeller.
4. Job'u **`AwaitingSource`** ekle → SaveChanges (id kaynak key'ine gömülür).
5. Kaynağı yaz — `Upload`'da `UploadSourceAsync` (istemci baytını kodlar), `ProductImage`'da
   `CopySourceAsync` (var olan `_source.webp`'yi sunucu içi kopyalar). Başarısızsa job'u sil (orphan yok).
6. `SourceImageKey` + `MarkQueued()` → tek SaveChanges.
7. `IAiStudioJobQueue.Enqueue(job.Id)` — commit'ten **sonra**.
8. **Commit sonrası:** `SourceInspirationId` varsa `UseCount` atomik +1 (§6.1).

### Orchestration — Hangfire (SQL-backed)

`IAiStudioJobQueue` (Application seam) → `AiStudioJobQueue` (Infrastructure) →
`BackgroundJob.Enqueue<AiStudioRenderJob>` — arayüzle değil, sınıfın kendisiyle: Hangfire filtre
attribute'larını (`[AutomaticRetry]`) kuyruğa verilen tipten okur. Application Hangfire'ı görmez. Kuyruk yalnız job
id'sini taşır: `AiStudioRenderJob` job'un tenant'ını platform kapsamında satırından okur, sonra `AiStudioJobRunner`'ı
o tenant'ın kapsamında (`InTenantAsync`) çalıştırır — render'ın her okuması ve yazması tenant filtresinden geçer.
SQL storage restart'a dayanıklı, tek-worker dequeue çift-kapmayı engeller. `[HangFire]` şeması ilk
açılışta otomatik kurulur — **EF migration gerekmez**. Dashboard `/hangfire`, sadece SuperAdmin.

#### `AiStudioJobRunner` — re-entrancy guard

`AiStudioRenderJob` `[AutomaticRetry(Attempts = 0)]` taşır: render kredi tüketir ve forward-only'dir, kör retry çift-tüketim riski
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
1 dk tick + açılışta bir tur, platform kapsamında `AcrossTenants()`) bütçesini aşmış **kuyruk-öncesi** (`Queued` /
`AwaitingSource`) işleri bulup **yalnızca yeniden kuyruğa atar** — fail/iade/silme yapmaz.

> **Neden yalnız bu iki durum.** Yaş, ancak hiçbir worker'ın işi tutamayacağı durumlarda "kayıp"
> demektir — sağlıklı bir render'ı yaşına bakıp geri atmak, hâlâ render eden worker'ın altından
> fail+iade etmektir. Şemada "bu iş kuyruğa ulaştı mı" bilgisi yok; sweeper'ın tek dürüst ifadesi
> "bitmemiş ve bütçesini aşmış", sonucu runner'ın guard'ları verir — iade ve S3 temizliği tek nüsha
> (`FailJobAsync`) kalır. Her iş **bir kez** yeniden teslim edilir (in-memory set); çift enqueue'yu
> `AiStudioJob.RowVersion` claim'i kapatır.

Tarama tam tablo değil: `IX_AiStudioJobs_Created` filtreli (`HasFilter("[Status] <> 4 AND [Status] <> 5")`),
"bitmemiş" geçici bir durum olduğundan indeks neredeyse hep boş kalır — tick'in bu kadar sık olabilmesinin
sebebi bu. **Uyarı:** filtreli indeks yüzünden `AiStudioJobs`'a **ham SQL ile yazarken**
`QUOTED_IDENTIFIER ON` gerekir (sqlcmd `-I`); EF her zaman ON gönderir, harici script'ler göndermez.

#### Devam eden işin kurtarılması

`AiStudioStore` component-scoped, yani job id yalnız tarayıcı belleğinde yaşar: yenileme, kredi çekilmiş
bir işi ekranda izsiz bırakırdı. `GET jobs/active` bunu kırar — **kurtarılmış bir sayfa taze submit
edilmiş bir sayfadan ayırt edilemez.** `AiStudioJobDto` bunun için dört alan taşır: `Id` (polling),
`Channel` (iskeletleri işin gerçek oranında çizmek), `Kind` (upscale/render ayrımı) ve `SourceAssetId`
— kütüphane bir **ızgara** olduğundan `Kind` tek başına "bir şey büyütülüyor" der ama işareti hangi
karta koyacağını bilemez. `jobs/{id}` ile aynı şekli döndürür, projeksiyon tek yerde:
`AiStudioJobProjection`.

İki tüketici: create'te `AiStudioStore.resumeActiveJob()`, kütüphanede `injectUpscaleTracker` (yalnız
`Kind == Upscale`; render create sayfasının kanvasına aittir). İkisi de best-effort — hata toast'lanmaz,
okuma uçarken submit başladıysa kurtarma atlanır (taze eylem kazanır).

#### Bayatlık bütçeleri

İki eşik (`UnclaimedAfter` / `StalledAfter`), çünkü bir işin **neyi** beklediği durumuna göre değişir:
kuyruktan alınmayı bekleyen bir iş saniyenin altında alınır, render eden bir iş dakikalarca meşru çalışır.
Tek eşik ya sağlıklı render'ı keserdi ya kayıp işi gereksiz yere bekletirdi. `StalledAfter`
`AiStudio:Queue:PollTimeoutSeconds` tavanından türer — **ikisi birbirine bağlıdır** ve birini oynatan
`AiStudioStalenessBudgetTests`'te çatışmayı görür.

Kural **tek yerde**, `AiStudioJob` üzerinde: runner `IsPastBudget(now)`, sweeper ve `jobs/active` ise
`PastBudget(now)` / `WithinBudget(now)` expression'ları. Sweeper'ın "öldü" dediği bir işi ekranın
"çalışıyor" göstermesi bu yüzden mümkün değil.

### Üç render dalı

**Normal (`RenderAsync`):**

0. **Plan kur** — yön çözülür (`job.CreativeDirectionKey`, blank/silinmiş → `auto`; hard-fail yok).
   `AiStudioChannels.Definition(job.Channel)` kanal reçetesini bir kez verir (oran, tier, kredi, per-tier
   model). Keyless guard (`Render.SourceMissing`) ve kaynağın 15 dk'lık presigned URL'i **burada**, plandan
   önce koşar — planlayıcı vision'dır, gerçek bir URL ister.
   **Planlayıcı HER render'da çağrılır, reproduce dahil.** `ICreativeSetPlanner.PlanSetAsync` tek çağrıda
   `VariationCount` kadar `CreativeScenePlan` + set-seviyesi `jewelryType`/`metalColour` tespitini üretir;
   hata → **iş `Render.ScenePlanningFailed` ile düşer ve kredi iade edilir** (fallback yalnız
   `ThrowOnFailure=false` ile). Reproduce'de (`SourceRecipeAssetId` / `SourceInspirationId`) **planlar
   atılır** — onları kaynağın `RecipeJson`'ı pinler (`RenderRecipe.FromJson`, tolerant; bozuk → taze
   render) — ama **tespit atılmaz ve atılamaz**: tip ile metal rengi **yeni ürünü** tarif eder, reçete
   başka bir parçanındır; atlandığında `MetalColourLock` boş kalır. Tip kategori-önceliklidir:
   `job.JewelryType` hâlâ `Unknown` ise planlayıcının tespiti job'a geri yazılır (asset'ler persist
   edilmeden önce, stats bozulmaz); metal rengi ise **her zaman** taze tespittir. Sonra `CreativeBrief`
   → `composer.Compose` → N `RenderVariation` → `RenderSpec`.
   > **Reproduce ikinci bir görsel taşır.** Kaynak render'ın kendisi (asset ya da ilham satırının
   > `AssetKey`'i) ürün fotoğrafının yanında **ikinci image input** olarak presign edilip gönderilir:
   > reçetenin altı serbest-metin ekseni sahnenin kelimelerini sabitler ama **okunuşunu** sabitlemez, yani
   > aynı prompt aynı sahneyi her seferinde başka türlü kurar.
   > `CreativeBrief.HasSceneReference` composer'a hangi durumda olduğunu söyler — prompt asla istekte
   > olmayan bir görseli işaret etmez. Anahtarı olmayan eski reçeteler yalnız prozdan render eder; **objesi
   > silinmiş bir anahtar ise render'ı düşürür** (degrade etmek her reproduce'a bir S3 HEAD'i olurdu).
1. `StartValidating` (kaynak zaten presign edilmiştir; sunucu tek bayt indirmez).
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
`ModelId`, `Seed` (iç/teknik, kuyumcuya gösterilmez), `ComposedPrompt` (≤2000) + `SystemPrompt` (kimlik
kanalı ayrı kolonda — iki kanal ayrı derlendiği için tek metinde birleştirmek provenance'ı kaybederdi),
`RecipeJson` (`RenderRecipe` — recipe-reuse'in kaynağı), `CreativeDirectionKey`, `Channel` + `Tier` +
`JewelryType` + `Angle` (asset kendi satırından okunur, job'a join gerekmez), `SourceRecipeAssetId?`,
`IsFavorite`.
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
  olmadığı; composer temas-gölgesi/yansıma cümlesini bundan seçer. Serbest metinden çıkarılamayacak
  fiziksel bir gerçek — yanlış değeri, `Avoid`'i ile çelişen bir prompt üretir. Katalogda `Seamless` yalnız
  `white-packshot`, `ConceptLed` yalnız `surprise-me`, kalan hepsi `Grounded`
  (`CreativeDirectionCatalogTests` kilitler).
- **`SubjectScale`** — ürünün kareyi ne kadar dolduracağı; `SurfaceMode` gibi serbest metinden
  çıkarılamayacak fiziksel bir karar ve kanaldan bağımsızdır (pazaryeri ana görseli ~%85 doluluk ister).
  `DirectionSentence`/`Avoid`/`SurfaceMode`/`SubjectScale` **DTO'ya sızmaz.**

**Gizli `auto` yönü:** kullanıcı seçmezse `CreativeDirectionKey` yine dolar → her job/asset/analitik olayın
bir künyesi olur. Seeder onu `IsActive=false` üretir (picker'da görünmez) ama aktiflik kontrolünden muaftır.

### 5.2 Kanal — `AiStudioChannel` / `AiStudioChannels`

Kanal = "görseli **nerede** kullanacaksın" → oran + tier + kredi. Görünümden (yaratıcı yön) **bağımsız
eksen**. `AiStudioChannels` static tablosu **tek doğruluk kaynağıdır**: ön-kontrol, tahsilat ve provider
isteği aynı tabloyu okur. (fal edit modellerinin piksel boyut alanı yoktur — W×H yalnız orana ve tier'a
çevrilir.)

**Tier bir eksen değil — her kanal 2K master / `Premium` / 1.0 kredi.** `AiImageTier` tipte duruyor, ayrımı
**modelin kendi `resolution` kovası** taşıyor; 1K kovası kanalların ilan ettiği boyutları üretemez ve ucuz
render'ı pahalı upscale ile geri öder. Bir kanal ancak yeni bir **oran** getiriyorsa eklenir: Ecommerce ile
Magazine, Square ve InstagramFeed'in birebir kopyaları oldukları için kaldırıldı
(`RetireDuplicateAiStudioChannels` eski satırları eşliyor).

> **`AiStudio:Queue:TierOverride` yalnız Development'ındır** — her render'ı tek tier'e sabitler, prompt
> iterasyonu ucuzlasın diye. Kanalın ilan ettiği boyutlar **düzeltilmez**: sağlayıcıya oran olarak
> gittikleri için kadraj doğru kalır ama çıktı picker'ın gösterdiği sayıdan küçüktür — ve bu görsel
> **upscale edilecek yanlış görseldir**. Base değer `null` (= kanal karar verir) ve dağıtılan her ortam
> onu miras alır.

Ayrıca `UpscaleCreditCost = 1.0` (kanaldan bağımsız sabit) ve `MaxVariationsPerJob = 4` (tavan; taban
config'ten — §6). Tier → model: aktif sağlayıcının `EditModelFor(tier)`'i, bir satıcının options bölümü
değil. `AiStudioChannels.All` picker'a `GET render-catalog` ile servis edilir → frontend gösterimi
tahsilattan sapamaz.

### 5.3 `ICreativeSetPlanner` — plan-güdümlü çeşitlilik

Job başına **tek çağrıda**, kaynak görseli görerek, seçilen yönün ruhunda ama birbirinden gerçekten farklı
`CreativeScenePlan[]` üretir — **ve aynı çağrıda** ürünün `JewelryType`'ını ve `MetalColour`'ını tespit
eder; ikisi tek `CreativeSetResult` içinde döner:

```csharp
Task<CreativeSetResult> PlanSetAsync(CreativeSetRequest request, CancellationToken ct);
// record CreativeSetResult(JewelryType JewelryType, MetalColour MetalColour, IReadOnlyList<CreativeScenePlan> Plans);
```

> **`CreativeScenePlan`'in altı alanı, katmanların paylaşımı ve planlayıcının sabit kuralları**
> [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md) §5.3'ün malıdır. Burada yalnız hattın
> kuralları var.

**Brief tek yerdedir** (`CreativePlannerContract.SystemPrompt`) ve iki client de kelimesi kelimesine aynısını
gönderir — yoksa sağlayıcı karşılaştırması iki farklı brief'i kıyaslardı. Brief'i düzenlerken üç kural, üçü
de ölçülmüş hatalara karşılık gelir:

- **`surface`, sahnenin tamamının üzerinde durduğu düzlemdir** — masa, levha, zemin, sweep. Sahnede kutu,
  tepsi, kılıf ya da kaide varsa `surface` **onun** üzerinde durduğu şeydir, içi değil: iç astarı yazmak
  kabı hiçbir şeyin üstünde bırakır ve yerleştirilemez render eder. Kap `concept`/`propApproach`'ta.
- **Fotoğrafın kendi kurulumu brief'in parçası değildir.** Ürünün üzerinde/yanında ne varsa — teşhir büstü,
  stand, tepsi, kart, el, bez, tezgâh — o çekim anının kurulumudur; planlayıcı fotoğrafın nerede çekildiğini
  hiç görmemiş gibi planlar, yoksa kaynak karenin propu setin her eksenine sızar. Büst yasak değil — yönün
  ve ürün tipinin seçimi olarak kalır, kaynak karenin yankısı olarak değil.
- **Örnek alan değeri yazılmaz.** Bir alanın kendi kelime dağarcığındaki örnek, o alanın **cevabı** olur.
  Kuralı söyle, ekseni adlandır, içeriği planlayıcı seçsin.

**Set-seviyesi tespit:** `jewelryType` (`ring|necklace|earring|bracelet|set|unknown`) ve `metalColour`
(`yellow gold|white gold|rose gold|two-tone|other`) `plans` dizisinin **üstünde** durur — ürün tüm
varyasyonlarda aynı olduğundan set başına bir kez. İkisi de katı enum. `jewelryType` yalnız kategori tip
vermediğinde kullanılır; `metalColour` `system_prompt`'taki pozitif metal-kilidini besler.

**Implementasyon:** `CreativeSetPlanner` provider-agnostic orkestratör, wire-format'ı `IPlannerClient`
arkasındaki client'a bırakır (test'te sahte istemci). İki somut client, ikisi de her zaman kayıtlı,
`AiStudio:Planner:Provider` ile seçilir — **kod default'u YOK**, alan `[Required]`: değeri olmayan bir
dağıtım `ValidateOnStart`'ta patlar, sessizce bir satıcıya düşmez (bugün commit'li değer `OpenAi`).
**`AnthropicPlannerClient`** (zorlanmış tool-call) ve **`OpenAiPlannerClient`** (strict `json_schema`;
`reasoning_effort` yalnız gpt-5* modellerde). Planner ham JSON'u tam `VariationCount` kadar **doğrulanmış**
plana indirger; tanınmayan tip/renk sessizce `Unknown`'a düşer, ama sayı yetersizse veya bir plan
doğrulamadan geçmezse **iş başarısız olur** — kısmi/karışık set asla dönmez.

**`CreativeScenePlanValidator`** boş/**160** karakterden uzun alanları ve enjeksiyon riski taşıyan ifadeleri
(açı komutları, insan/el referansları, "ignore"/"disregard" gibi talimat-ezme dili) reddeder. Brief 100 der;
aradaki fark kaçak değil **saçmalık** eşiğidir — bir cümlelik alan reddedilir, bir kelime taşan reddedilmez.

**`FallbackScenePlanner`** — **varsayılan KAPALI**, ve **tek** yerde çalışır: `ThrowOnFailure=false` ile
açıkça istendiğinde. Yön-agnostik dört sabit kompozisyon, ve bu sayı `MaxVariationsPerJob`'ı sınırlar —
tavanı büyütmek buraya da güvenli plan eklemek demektir.

> **Sağlayıcı notu:** planlayıcı Anthropic ve/veya OpenAI'ı **yeni alt-işleyici** olarak ekler — tenant
> ürün görselleri fal.ai'nin yanında config'te seçili sağlayıcıya da gider. Anahtarlar
> `AiStudio__Anthropic__ApiKey` / `AiStudio__OpenAi__ApiKey`; eksikse startup'ı engellemez ama
> `ThrowOnFailure=true` altında her render'ı düşürür (§11).

### 5.4 Composer — `DirectionComposer` + `JewelryIdentityRules`

Seam `ISceneComposer`; implementasyonda **LLM çağrısı YOK** — planlayıcının `CreativeScenePlan[]`'ini
tüketen saf/deterministik bir "sanat yönetmeni". `Compose(CreativeBrief)` → N `RenderVariation`;
`ComposeEdit(EditBrief)` → 1. Aynı brief → aynı çıktı.

**İki kanal.** Kimlik/koruma dili yaratıcı prompt'a **karışmaz** — `RenderVariation.SystemPrompt` üzerinden
fal'ın ayrı `system_prompt` alanına gider (`SceneReferenceGuard` \[yalnız ikinci görsel varken, en önde\] +
`IdentityLock(type)` + `MetalColourLock(colour)` + `EndGuard`, boş dönen kilit elenir). Planlayıcının dili
kilit-dilini hiç görmez. Sistem kanalı **sette paylaşılır** (yön-agnostik); varyasyondan varyasyona yalnız
ana prompt değişir.

> **Nihai prompt'un cümle sırası ve tam metinleri [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md)
> §5.4'ün malıdır** — orada hangi cümlenin neden orada olduğu kanıtıyla durur ve düşen ifadeler kayıtlıdır.
> Burada yalnız implementasyon kuralı var: composer o şablonu **derler**, yazmaz.

Derleme kuralları:

- **Cümleler adlandırılmış sabitlerdir**, `+` ile birleştirilen serbest parçalar değil. Testler **tam
  ifade** üzerinden assert eder, ve `DirectionComposerTests.MeasuredHarmful` ölçülerek düşürülmüş
  ifadelerin geri sızmasını ayrıca kilitler.
- **Bir eksende iki otorite olamaz.** Planın altı ekseninden birini kod da emrederse konum kazanır ve plan
  hiç okunmaz — sabit bir ışık cümlesi eklemek her render'ı aynı ışığa düşürür. Kodun ışıkta tuttuğu tek
  şey **beyaz ayarı**, o da yaratıcı bir tercih değil kimlik meselesi. Aynı sebeple **en/boy oranı
  prompt'ta yoktur**: her iki satıcının profili de onu modelin kendi `aspect_ratio` alanında yollar.
- **Yansıma/ışık/gölge kimlik kilidinde DEĞİL** ana promptta — ürünün sahneye oturması
  (yapıştırılmış-görüntü panzehiri) buna bağlı.
- **Yöne-özel `Avoid` hiçbir görsel-model kanalına girmez.** Modelin negatif vektörü yok — yasaklanan propu
  adıyla anmak onu sahneye sokar. Liste bir katman önce, planlayıcının talimatında bağlar (§5.3) — sahne o
  proplarsız **planlanır**.
- **Her değişkenin tek sahibi.** Aksesuar/yüzey malzemesi/palet/ışığın şekli → plan; zemine temas →
  `SurfaceMode`; kareyi doldurma → `SubjectScale` (planın `composition`'ı yalnız "nerede"yi söyler — kural 5);
  bakış açısı, lens, beyaz ayarı → kod. Bir kusur sahibinin
  cümlesi yeniden yazılarak düzeltilir, aynı değişkene ikinci cümle eklenerek asla — eski şablon bu yolla
  "styled with no props" ile "the planned props belong in frame"i, "keep the original perspective" ile
  "compose the frame fresh"i aynı prompt'ta emrediyordu (playbook §5.4).
- **Açılış — ne alınır, ne bırakılır, hangi açıdan.** *"Using the provided photograph of
  [PieceDescription], remove whatever the piece was displayed on or held by and the background behind it,
  then photograph the piece alone from that photograph's own viewpoint — the same side facing the lens, at
  the same tilt — as a photorealistic [çekim tipi] …"*. Kuyumcunun fotoğrafındaki stand/büst/kart/el hem
  planlayıcıya hem görsel modele sızıyordu (standın zemini packshot'un altına, stand kadife yastık olarak
  mermer sahneye); kaldırma emri Google'ın edit kalıbıdır ve isim saymaz, tip-bağımsızdır. Fiil
  "photograph"dır, "restage" değil (öznenin yeniden render'ı emri). Kadraj bakış açısı değildir: parçanın
  karede nereye oturduğu çekim tipinin ve planın `composition` ekseninindir; fotoğrafın kırpımından hiç
  söz edilmez.
- **Doluluk — `SubjectScale` → çekim türü, kesir değil.** `Balanced`/`Fill`/`Airy` birer **fotoğrafçı
  terimi**ne çevrilir (medium-wide · tight close-up · wide editorial). Sayısal oran bir görsel modelin
  görsel dağarcığında yok — kesir emri "biraz büyük yap"a bozulur.
- **Yüzey/temas — `SurfaceMode`.** Üç cümle karşılıklı dışlayıcıdır, dolayısıyla bir prompt temas gölgesini
  aynı anda hem emredip hem yasaklayamaz. `Grounded` → tanımlı yüzey + yumuşak temas gölgesi + yalnız o
  yüzeyin üreteceği yansımalar · `Seamless` → kenardan kenara beyaz fon + parçanın hemen altında hafif bir
  gölge (gölgesiz ve yansımasız beyaz 3D render gibi okunuyordu) · `ConceptLed` → konsept ne gerektiriyorsa.
  Üçü de parçanın **gerçek boyutunu** emreder — ölçek en sık kuyum-render hatasıdır.
- **Bakış açısı — her varyasyonda fotoğrafınki.** Planlayıcı açıya karar vermez; açılış cümlesi emreder.
  Varyasyonlar yalnız planlarıyla ayrışır (aynı plan → aynı prompt, test kilitli). Eski
  `AngleFreedom`/`AngleBudget` (her ikinci varyasyona hafif yeniden-açılama izni) 2026-09'da kaldırıldı:
  kuyumcu rehberinin "çıktının açısı çektiğin açıdır" sözünü bozuyordu. `AiStudioAssets.Angle` ve
  `AiStudioInspirations.Angle` kolonları `RetireAiStudioAngleBudget` migration'ıyla düştü; eski değerler
  her asset'in `RecipeJson`'ında `"angle"` olarak durur ve okurken yok sayılır.
- **Seed** — `StableSeed($"{jobId}:{i}")` (FNV-1a), model-seed'i değil (NB2'de determinizm yok); provenance.
- **Reproduce** — `CreativeBrief.Reproduce` set ise composer taze plan atamak yerine kaynak `RenderRecipe`'in
  yön + plan + kullanıcı yönünü yeni ürüne pinler (kullanıcı yeni yön yazdıysa o kazanır); plan
  ürün-bağımsız olduğundan prompt **yeni ürünün** kimlik kurallarıyla yeniden derlenir. Planlayıcı yine de
  çağrılır — tespit için (§4). `HasSceneReference` ise açılış Google'ın çoklu-görsel kalıbına geçer ("Take
  [piece] from the first image … in the setting shown in the second image"), kaldırma ve bakış açısı emirleri
  aynen kalır, ve koruma cümlesi **prompt'ta** da durur — kie'de sistem kanalı diye bir şey olmadığı için
  yalnız system'de olması yetmez.

**Record'lar:**

| Record | İçerik |
| --- | --- |
| `DirectionBrief` | `{ Key, Sentence, Avoid, Surface, Scale }` — yönün hattın ihtiyaç duyduğu kadarı, **tek parametre**. EF aggregate'i geçirilmez; `DirectionBrief.From(direction)` runner'da bir kez map'ler. |
| `CreativeBrief` | `{ JobId, Direction, Channel, VariationCount, JewelryType, MetalColour, UserDirection?, Plans, Reproduce?, HasSceneReference }`. `MetalColour` **saklanmaz**, transient. `HasSceneReference` istekte gerçekten ikinci bir görsel olup olmadığıdır — "bu bir reproduce mu" değil: presign edilemeyen bir referans varken prompt olmayan bir fotoğrafı işaret etmemeli. |
| `RenderRecipe` | Saklanan "görünüm": `{ DirectionKey, Plan, UserDirection? }` → asset'in `RecipeJson`'ı. Kanal/metal rengi saklanmaz (reproduce'de yeni job'dan gelir). 2026-09 öncesi reçetelerdeki `angle` alanı okurken yok sayılır. |
| `EditBrief` | `{ JobId, JewelryType, Instruction, RecipeJson }` — `ComposeEdit` reçete JSON'unu yeniden parse etmez, aynen geçirir. |
| `RenderVariation` | `{ Prompt, SystemPrompt, Seed, RecipeJson }`. |

### 5.5 `JewelryIdentityRules`

`system_prompt` kanalını sarmalar — **kamera/poz dili YOK, niyet cümlesi YOK** (o katman planlayıcıda):

- **`IdentityLock(type)`** — ilk cümle: **SADECE tasarım/kimlik** (metal rengi, taş sayısı/dizilimi, oran,
  gravür, doku) + tip-özel kuyruk (yüzük→prong+band, kolye→bakla+kapama+pandantif, küpe→çift aynılığı,
  bilezik→kapama+bakla, set→her parçanın kimliği). **Yansıma, ışık ve temas gölgesi kilide GİRMEZ** —
  ortamsaldır; yeni sahneye uyarlanmazsa ürün "yapıştırılmış" görünür. Bakış açısı da burada değil, render
  açılış cümlesinde — edit bu kanalı paylaşır ve bir sahneyi açı emri taşımadan değiştirebilmelidir.
- **`MetalColourLock(colour)`** — genel "gerçek metal rengini koru" cümlesinin **üstüne** tonu **ismiyle**
  sabitleyen ve kayacağı yönleri sayan pozitif bir kilit; `Unknown`/`Other` için boş döner. Savunma iki
  parçalı ve ikisi de gerekli: planın `colorRelation`'ı metal adı taşıyamaz (playbook §5.3) **ve** bu kilit
  gerçek tonu adlandırır — genel cümle tek başına metali kaydırmayı engellemiyor.
- **`EndGuard`** — kapanış: yazı/harf/logo/filigran/insan/el yok + prop ikincil + **ürünün geometrisini
  yeniden çizme yok**. **Tip-bağımsız bir sabit**, metot değil: bu dört hata yüzükte de kolyede de aynı
  okunur; kilidin tipe bakan yarısı `IdentityLock`'ın kuyruğudur ve ürün tipi yalnız oraya girer. Bunlar
  masrafını hak eden birkaç negatiftir — hiçbir olumlu ifadeyle söylenemeyen hataları adlandırırlar.
- **`SceneReferenceGuard`** — yalnız ikinci görsel varken ve **her şeyden önce**: kanaldaki diğer her kural
  "the jewelry" der, iki görselle o ifadenin iki karşılığı olur. Cümle hangisini kastettiğini kimse
  davranmadan önce sabitler; yoksa referans karenin kendi takısı sahnelenir ve kuyumcunun ürünü onun
  kimliğine kayar.
- **`StableSeed`** (FNV-1a) + **`NormalizeDirection`** (yalnız whitespace; kelime filtresi yok — savunma
  `IdentityLock` + `EndGuard` + `safety_tolerance`).

### 5.6 Yön kataloğu — `CreativeDirectionSeeder` (idempotent)

> Kataloğun **ne olduğu** (her yön somut bir sunumdur, "10" kesin sayı değil, hangi fikirler bilerek elendi)
> [AI-JEWELRY-IMAGE-PLAYBOOK.md](AI-JEWELRY-IMAGE-PLAYBOOK.md) §5.5'in malıdır.

Katalogun kendisi `CreativeDirectionSeeder.Catalog()`'tadır (public, DbContext'siz test edilebilir) ve
`CreativeDirectionCatalogTests` doğrular — buraya kopyalanmaz. Satırların taşıdığı kurallar:

- Her yön: `DisplayName` + `Description` + gevşek `DirectionSentence` + `Avoid` + `SurfaceMode` +
  `SubjectScale`. Adlar `AiStudio.Direction.{key}.DisplayName|Description` anahtarlarıyla 3 dilde lokalize
  (DB değeri İngilizce fallback).
- `auto` **`SortOrder = 0` ve pasif** — picker'da görünmez, yalnız provenance taşır. Aktif yönler 10'ar
  atlar; boşluk araya yön sokabilmek içindir. `SortOrder` düz grid'in **tek** sıralamasıdır.
- `DirectionSentence` prompt'a **kelimesi kelimesine** girer, dolayısıyla **olumlu yazılır**: negatif
  isimler modelin negatif vektörü olmadığı için sahneye girer. Yokluk bir kez, `SurfaceMode`'un seçtiği
  cümleyle söylenir.

> **Yayın sonrası bir yön çıkarılacaksa `IsActive=false` ile pasifleştir, hard-delete etme.** String
> anahtar/FK-siz tasarım job **görüntülemeyi** kırmaz ama reproduce yön satırını yüklemeye çalışır.
>
> Yine de tamamen çıkarmak gerekirse bu **bir migration işidir, seeder işi değil** — seeder her açılışta
> koşar, dolayısıyla oraya yazılan bir silme kuralı kalıcı hale gelir ve ileride aynı anahtarla eklenen bir
> yönü sessizce siler. Örnek: `RetireRemovedCreativeDirections`.

### 5.7 Endpoint'ler — `/api/ai-studio/directions`

GET `?activeOnly=` (authenticated — picker grid'i) · POST `{key}/set-active` · POST `{key}/thumbnail`
(multipart, `.DisableAntiforgery()`) · DELETE `{key}/thumbnail` — sonuncu üçü SuperAdmin. **Yön anahtar
bazlı** yönetilir (id değil). `DirectionDto` yalnız açıklayıcı metadata projeksiyon eder —
`DirectionSentence`/`Avoid` **istemciye hiç sızmaz.** Kanal kataloğu ayrı: `GET /api/ai-studio/render-catalog`.

> [!IMPORTANT]
> **Create/Update endpoint'i yoktur ve olmayacak.** Katalog — anahtarlar, metinler, sıra ve prompt taşıyan
> `DirectionSentence`/`Avoid` — `CreativeDirectionSeeder` + AppTranslations'ta yazarlanır, yani kodla
> birlikte deploy olur ve `CreativeDirectionCatalogTests` tarafından doğrulanır. Katalogu yazabilen bir API,
> prod prompt'unun testlerin doğruladığı metinden sessizce ayrışmasına izin verirdi.

**Sahiplik ayrımı** — seeder her açılışta mevcut satırların **içeriğini** koddan yeniden senkronlar
(`DisplayName`, `Description`, `SortOrder`, `DirectionSentence`, `Avoid`, `SurfaceMode`, `SubjectScale`);
`IsActive`'e **dokunmaz**, çünkü aktiflik toggle'ı SuperAdmin'in alanı (aksi halde toggle bir sonraki
restart'ta sessizce geri alınırdı). Kapak da aynı şekilde admin'in: yalnız upload/remove endpoint'lerinin
malı (versiyonlu S3 anahtarı → CDN bayat kapak gösteremez). İçeriği düzenleyen API olmadığı için
`CreativeDirectionCatalogTests`'in koddaki literalleri doğrulaması gerçekten prod prompt'unu doğrular.
Tüm yön komutları `CacheTags.AiStudioDirections` düşürür.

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
  daha gösterme"yi işaretlemediyse (`ShowcaseDismissedFlag` + `injectLocalStorage()`). Yeniden açan bir
  kontrol **yok** — kutuyu işaretlemek tek yönlü kapıdır.

---

## 6. Kütüphane & Export

Endpoint'ler `/api/ai-studio` altında ([AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs)). Grup **iki
alt-gruba** bölünmüştür:

- **`CanManageStorePolicy`** (TenantAdmin + StockOfficer; StockOfficer yalnız `link`'te kendi mağazasına
  kısıtlı) — iki istisna dışında hepsi.
- **`CanManageStoreOrSuperAdminPolicy`** — yalnız **`GET library`** ve **`GET assets/{id}/download`**.

> **Grup politikası topluca genişletilemez.** Bu rotaların komutları (`DeleteAiStudioAssetCommand`,
> `SetAiStudioAssetFavoriteCommand`, `LinkAiStudioAssetToProductCommand`, create/edit/upscale) `ITenantScoped`'dır:
> tenant'ı olmayan SuperAdmin'i `TenantValidationBehaviour` handler'dan önce **403** ile geri çevirir, geçse bile
> platform kapsamı hiçbir tenant'ın satırını okumaz (404). Genişletme bir kiracının görselini açmaz, ama SuperAdmin'e
> açık görünen ve her çağrıda reddedilen rotalar yayınlar: sözleşme yalan söyler. Bölme bu yüzden rota bazındadır;
> SuperAdmin'in gerçekten erişmesi gereken bir rota, platform dalı yazılmış bir `IOpenToSuperAdmin` isteğiyle gelir.

Rotaların tam listesi [AiStudio.cs](../src/backend/Api/Endpoints/AiStudio.cs)'te. Yol adından
çıkmayan kurallar:

- **`GET render-catalog`** — yeni render'ın ihtiyacı olan her şey tek okumada: kanal kataloğu
  (`AiStudioChannelDto`) **+ izinli varyasyon aralığı**. Taban `AiStudio:Render:MinVariationsPerJob`'tan
  gelir (prod **2**, Development **1**) ve create validator'ı **aynı değeri** okur — picker sunucunun
  reddedeceği bir sayı sunamaz. Picker'ın **varsayılanı tabandır, tavan değil**: en ucuz güvenli
  başlangıç seçili gelir, dört kredi harcamak açık bir tercih olur. Kanal listesi filtrelenmeden `All`
  döner (her satır `isSelectable` taşır) — katalog aynı zamanda geçmiş bir asset'in şeklini/maliyetini
  çözer.
- **`GET jobs/active`** — tenant değil **kullanıcı** kapsamlıdır (`CreatedBy`); iş yoksa **204**.
  Terminal, `AwaitingSource` ve bütçesini aşmış işler dönmez.
- **`GET jobs/{id}`** — `VariationCount`'u da döndürür; FE kısmi başarıyı `assets.length <
  variationCount` ile gösterir.
- **`GET assets/{id}/download`** — `Downloaded` beğeni sinyali yalnız **çağıran görselin sahibiyse**
  yazılır (`currentUser.TenantId == asset.TenantId`): küratör aday tararken kaynak kiracının beğeni
  oranına sahte oy basamaz.
- **`PUT assets/{id}/favorite`** — hedef-durum, toggle **değil** → retry ve sıra bağımsız.
- **`POST assets/{id}/link`** — varsayılan ekleme (galeri doluysa 409); `replaceProductImageId` ile
  "değiştir": yeni görsel seçilen slotu (aynı `DisplayOrder`) devralır, eski satır aynı SaveChanges'te
  silinir, eski S3 objeleri commit **sonrası** best-effort temizlenir. **Sistem asla kendiliğinden
  silmez.**
- **`POST jobs`** multipart olduğu için `.DisableAntiforgery()` taşır (§9).

> **`library`'nin `tenantId` filtresi yalnız daraltır.** Sorgu `WithinScope()`'tan başlar: SuperAdmin'in
> platform kapsamında tüm tenant'lar okunur, tenant seçilmemişken hepsinin satırları döner; bir tenant'ın
> isteğinde tenant filtresi yerinde kalır ve bu yüklemle AND'lenir: tenant 7'nin admini `?TenantId=9`
> gönderirse **sıfır satır** alır. `IsSuperAdmin` dalı yoktur — kural **yapısal** olarak sağlanır.
> `TenantName` de handler'ın `paged.Map` sınırında SuperAdmin dışında `null`'lanır: kablo sözleşmesi alanı
> taşıyamaz bile.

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

**Create sayfası — iki bölme (`ai-studio.html`), ve dördü de bilinçli:** **sayfanın kendisi asla kaymaz**,
iki bölme kendi içinde ayrı ayrı kayar · maliyet + "Üret" ayar rayının **dibine sabitlenmiştir**, çünkü
ayar gövdesi kaysa da ödeme yapan eylem kaybolmamalı · mobilde tek sütuna inerken **yaratıcı sahne öne
alınır** (`order-1`), çünkü yaratıcı seçim ekranın kendisidir ve form alanları sonra gelir · **ürün tipi
seçici yoktur** — tipi kategori ya da planlayıcı belirler (§4). Kısmi teslimde uyarı bandı doğru manuel
yolu adlandırır; tek tıklık bir "kalanları tekrar dene" bilerek yok (§12).

**Kütüphane frontend'i** — paged galeri. Yıldız hem burada hem İlham Galerisi'nde
`injectOptimisticFavorites` üzerinden gider: yazımlar **satır başına** gruplanır, yoksa bir karonun
tıklaması komşusunun debounce sayacını sıfırlar. İndirme `HttpClient` blob ile yapılır (auth cookie
taşınsın diye; üretilen istemci binary yanıtı metin olarak tipler — bkz. [API-CLIENT.md](../platform/API-CLIENT.md)).

### Kütüphanenin ikinci kitlesi — SuperAdmin küratör

Aynı sayfa, iki rol. `/ai-studio/library` `canManageStoreOrSuperAdminGuard` ile korunur; ebeveyn `/ai-studio`
genişledi, daraltma çocuklara indi — create ve ilham galerisi `canManageStoreGuard`'da kaldığından
**SuperAdmin create sayfasına asla ulaşamaz** (guard `UrlTree` döndürür → `/home`). Küratör modunda:

- **Filtreler:** `<app-tenant-autocomplete>` + `<app-user-filter>`, ürün listesiyle paylaşılan `shared/ui/`
  bileşenleri. Tenant değişimi kullanıcı filtresini **tek model yazımında** temizler.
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

**Kaynağın KİMLİĞİ asla açıklanmaz, ve bu bir kural değil tip sistemidir.** Tenant'ın eriştiği
`AiStudioInspirationDto`'da kimlik alanı **hiç yoktur** — ne kaynak tenant, ne tenant adı, ne asset id.
Küratörlük ekranı ayrı bir `AiStudioInspirationAdminDto` okur. Tek DTO'da koşullu null'lanan bir alan, bir
gözden geçirme kayması uzaklıkta sızıntı olurdu. **Oraya kimlik alanı eklenmez.**

> [!IMPORTANT]
> **Kaynak FOTOĞRAF ise açıklanır — ve bedeli yukarıda ödenir.** `SourceUrl` tenant galerisine ulaşır:
> kuyumcu "bu görünümü alabilir miyim" sorusunu ancak neyden başladığını görerek yanıtlar. Ham ürün karesi
> tezgâh, komşu stok, el ya da etiket taşıyabildiği için bu yalnız **her promote edilebilir asset bizimken**
> savunulabilir — ve o, `AiStudioInspirationOptions.ShowcaseTenantId` ile promote'un **önkoşuludur**
> (`AiStudioInspirationErrors.NotShowcaseTenant`, 409), küratörün doğru satıra tıklama alışkanlığı değil.
> **`null` kapalı düşer:** yapılandırılmamış bir dağıtım hiçbir şeyi promote edemez — "unset = herkes"
> olsaydı unutulmuş bir config satırı tam da bu özelliğin engellemek için var olduğu şeyi yapardı. Liste
> değil **tek** tenant: ikincisi tek kural altında iki set kaynak fotoğraf yayınlamak olurdu ve galeride
> hiçbir şey ikisini ayırmaz.
>
> **İkisi tek mekanizmadır.** Seçeneği genişletmek, yabancıların ham fotoğraflarını sessizce ve
> platform çapında yeniden yayınlar. Biri diğeri olmadan değiştirilemez.

| Entity | Taban | Alanlar |
| --- | --- | --- |
| `AiStudioInspiration` | `FullAuditableEntity<int>` — **`ITenantEntity` DEĞİL**, platforma ait | `AssetKey` (platformun kendi S3 kopyası) + `SourceAssetKey?` (kaynak ürün fotoğrafının **ikinci** platform kopyası; orijinali kiracının kendi prefix'inde ve silinebilir olduğu için işaret edilmez. Bu kolondan önce promote edilmiş satırlarda ve kaynak job'ın key'i yoksa null — kart onsuz da tamdır, backfill yok) · köken: `SourceTenantId`, `SourceAssetId` (düz skaler, **FK yok**) · tarif: `CreativeDirectionKey`, `RecipeJson`, `ComposedPrompt`, `ModelId`, `Seed`, `Channel`, `Tier`, `JewelryType`, `Angle` · küratörlük: `Title` (opsiyonel), `Note`, `IsActive`, `SortOrder` · `UseCount`. **`SortOrder` yoğun 1..N'dir ve öyle kalmalıdır** — promote 1'e yazıp gerisini +1 kaydırır, taşıma geçtiği bloğu yeniden numaralar, silme boşluğu kapatır; üçü de tek set-based cümledir. Kolondaki sayı küratörün gördüğü ve yazdığı sayıdır, ayrı bir görüntü pozisyonu yoktur |
| `AiStudioInspirationFavorite` | Taban sınıf yok, `ITenantEntity` | Bileşik PK `(TenantId, InspirationId)` + `FavoritedAt`. Çift kimliğin kendisi → "tenant başına tek yıldız" handler kontrolü değil **DB garantisi**; yıldız kaldırma hard delete |

**Görsel kopyalanır, referans verilmez.** `IAiStudioAssetService.CopyToInspirationAsync` sunucu tarafı S3
`CopyObject` yapar (`{prefix}/inspirations/{guidv7}.webp`) — bayt uygulamadan geçmez, ikinci kayıplı nesil
yok. Tarif alanları da satıra yazılır. Böylece ilham, kaynak asset'in silinmesini **ve kaynak kiracının
kapanmasını** atlatır; `SourceTenantId`/`SourceAssetId` için bilerek FK üretilmemiştir (FK olsaydı tenant
silme ya galeriyi uçururdu ya silmeyi bloklardı).

> **Serbest metin ifşa yolu olabilir, ve onu kapatan şey `ShowcaseTenantId`'dir.**
> `RenderRecipe.UserDirection` kaynak kuyumcunun kendi yazdığıdır ve reproduce onu bilerek taşır (bir
> *kalite* özelliği — görünüm, o metin olmadan o görünüm değildir). Oraya marka veya mağaza adı yazılmış
> olabilir; platform çapında bir ilhamda **her diğer kiracının prompt'una** uygulanır ve hiçbir DTO
> denetimi yakalayamaz, çünkü yanıtta hiç görünmez. Promote metni yine de **aynen taşır**: promote
> edilebilen tek tenant platformun kendisidir, yani metin başkasının değildir — kaynak FOTOĞRAFI yayına
> açan kapının aynısı bunu da kapatır. Metin küratörlük ekranında **düzenlenebilir alandır** (§6.1
> güncelleme kuralı); tarifin editlenebilen tek parçası odur. Seçeneği genişletirsen bu alan yeniden ifşa
> yüzeyi olur — `SourceAssetKey` ile birlikte hareket eder.

**Endpoint'ler** — `/api/ai-studio/inspirations`
([AiStudioInspirations.cs](../src/backend/Api/Endpoints/AiStudioInspirations.cs)), iki politika alt-grubu:
okuma ve yıldız `CanManageStore`, küratörlüğün tamamı `SuperAdmin`. Yol adından çıkmayan kurallar:

- **Galeri sorgusu** — yalnız `IsActive`, ve `AiStudioInspirationView` ile **üç görünüm, üç sıra**:
  `All` (`UseCount desc, SortOrder, Id desc`), `Newest` (`SortOrder, Id desc`), `Favorites`
  (`FavoritedAt desc, Id desc`). Tek enum, iki `bool?` değil: görünümler birbirini dışlar ve bayrak çifti
  hiçbir sekmenin karşılamadığı bileşimleri yasal kılardı. `creativeDirectionKey` görünümle **birleşir**.
  Her sıra `Id` ile biter — sonsuz kaydırmada sayfa sınırının kaymaması için toplam sıra şarttır.
- **`curation`** kaynağı adlandırmaya izinli **tek** yüzeydir; de-liste edilenleri de listeler.
- **Güncelleme başlık, iç not, galeri sırası ve serbest yönlendirmedir** (boş metin temizler; sıra galerinin
  boyuna clamp'lenir, yani sondan büyük bir sayı hata değil "en sona" demektir). **Görsel değişmez** —
  değiştirmek, o satırdan zaten üretmiş kuyumculara gösterileni sessizce başkalaştırırdı. Tarifin geri kalanı
  da promote'ta donar; `UserDirection` tek istisnadır ve kartın **görüntüsünü değil** bundan sonraki
  üretimleri değiştirir, yani ağır bir edit kartla tarifi birbirinden ayırabilir — bu yüzden alan, kartın
  yanında durduğu ekranda. Okunamayan bir `RecipeJson` olduğu gibi bırakılır: tek bir alanı kurtarmak için
  tarifin kalanı ezilmez.
- **De-liste edilen satır galeriden düşer ama çözülebilir kalır** — o an render eden iş ödediği görünümü alır.
- **Silme soft'tur ve S3 objesi bilerek bırakılır**: geri alınabilen bir satır, altından silinmiş objeyle
  bozuk görsel olarak geri gelirdi.

**"Bunun gibi üret" paralel bir işaretçidir.** `?recipeFrom=` bir `AiStudioAsset` id'sini tenant kapsamlı
çözer, yani bir kiracı başkasının asset'ini çözemez. İlham yolu kendi işaretçisini alır:
`AiStudioJob.SourceInspirationId` (düz skaler, FK yok). Yön çözümlemenin ve
`LoadReproduceSourceAsync`'in **ilk** dalı ilhamdan okur; kaynak asset hiç sorgulanmaz, hiçbir DTO'ya
girmez. İkisini `AiStudioJobRecipe.From` **karşılıklı dışlar** (`ConflictingRecipeSources`, §4) — telde
bunu engelleyen tek yer orası, validator'da böyle bir kural yok.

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
  kaydırma + `ImagePreview`), iyimser favori, kart başına iki aksiyon (yıldız + "Bunun gibi üret") ve
  altında kaynak fotoğrafın küçük resmi (kütüphane kartındakiyle **aynı** bileşen ve aynı etiket). Asset id,
  tenant adı, oluşturan, sil, 4K, ürüne-bağla **yok**.
  - **"Yeni eklenenler" bir tarih penceresi değil, küratörün sırasıdır** — galerinin tamamını gösterir.
    Var olma sebebi: en-çok-kullanılan sıralaması kemikleşir (üstteki üstte olduğu için kullanılır), yani
    yeni küratörlenen bir görünüm sıfır kullanımla en sona düşer ve hiç görülmez. Bunu çözen şey artık
    promote'un yeni satırı 1. sıraya yazmasıdır: yaşlanıp düşülecek bir pencere yok, küratörün elle bir
    şey yapması da gerekmiyor. Yeniliğin popülerliği geçtiği **tek** yüzey burasıdır.
  - **Tek kontrol satırı, filtre paneli yok:** görünüm anahtarı (`Tümü · Yeni eklenenler · Favorilerim`,
    `p-selectbutton`) + sahne seçici. Seni boş bir görünümde bırakabilen bir kontrol açılır-kapanır panelin
    içine saklanamaz. Görünüm **filtre kriterlerinde değil kendi signal'inde**: "Temizle" seni başka bir
    görünüme atmamalı ve görünüm seçmek aktif-filtre rozetini yakmamalı. `params` reaktif bir computed
    olduğundan signal'i orada okumak yeniden çekmeye yeter.
  - **Kullanım sayısı kartlarda gösterilmez** — genç bir galeride sayaç, özelliğin aleyhine reklamdır.
    Yerine **ilk üç karta sıra rozeti** (1·2·3), yalnız `useCount > 0` **ve yalnız `Tümü` görünümünde**:
    rozet sırayı listeden okur, oysa kullanıma göre sıralanan tek görünüm odur — diğer ikisinde "en çok
    kullanılan" etiketini `UseCount`'a hiç bakmamış bir sıralamaya dayandırırdı.
- **Küratörlük ekranı** (`/platform/ai-studio-inspirations`, sınıf `AiStudioInspirationAdmin` — tenant
  bileşeninden farklı ad, import'lar belirsizleşmesin): tablo düzeni, çünkü iş satırlar arası köken/kullanım
  taramaktır. Sıra, küçük resim, başlık, sahne, kullanım sayısı, kaynak kiracı + asset id, yayın anahtarı,
  düzenle/sil. Liste **küratörün sırasıyla** açılır: sırayı atadığın ekran onu gösteren ekran olmalı, yoksa
  "bunu 2 yap" numaranın tarif etmediği bir listeye yazılır. Sürükle-bırak yok — tablo lazy ve sayfalı,
  sayfalar arası sürükleme çalışmaz.
- **Promote diyaloğu yoktur** — buton tek tıkta ekler. Diyalogun tek sebebi serbest metin alanıydı; o metin
  artık aynen taşınıyor ve başlık, not, sıra ile birlikte küratörlük ekranından düzenleniyor — kartı görerek.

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
| `GenerateVariationsAsync(inputs, specs)` | Spec başına bir çıktı, **spec sırasında**; kısmi başarı çağıranın. `inputs` modelin image-input **dizisi**: bugün ürün fotoğrafı + (reproduce'de) sahne referansı; aynı seam ileride çoklu ürünü de taşır |
| `UpscaleAsync(imageUrl)` | Print/4K piksel büyütme — içerik birebir korunur |
| `VendorCreditsUsed` | Bu **instance**'ın satıcıya yaptırdığı harcama, satıcının kendi biriminde; raporlamayan satıcıda null. Instance toplamı olabilmesinin sebebi scoped olması — Hangfire iş başına bir scope açar, yani instance işten uzun yaşamaz. İş bitince okunur (`AiStudioJob.VendorCredits`) |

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

İki lehçenin tel biçimleri (`FalAiDialect` / `KieAiDialect`) neredeyse hiçbir eksende örtüşmez — auth
şeması, modelin nerede taşındığı, handle, poll'ün kaç hop olduğu, durum sözlüğü, sonucun şekli. Ortak
varsayım aramak yerine her birini kendi dosyasında oku.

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

Gövdenin model-özel yarısı (girdi alanının adı, boyut kovası, prompt tavanı, seed/güvenlik alanları)
`IImageModelProfile` implementasyonlarındadır; `ImageModelCatalog` **(vendor, modelId)** çiftine göre çözer.
**Nano Banana 2 her iki satıcıda da tek edit modelidir ve iki tier'i de karşılar** — ayrım kendi
`resolution` kovasında (2K/1K), iki farklı modelde değil, dolayısıyla DI'a satıcı başına **tek** profil
kayıtlıdır.

> **Ağaçtaki her profil kayıtlı değildir.** Emekliye ayrılmış modellerin profilleri (MAI, eski
> `google/nano-banana-edit`) sınıf olarak duruyor ve testleri koşuyor ama DI'a **kayıtlı değil** — şemaları
> canlı API'ye karşı doğrulanmış, geri dönmek tek satır kayıt + config. Kayıtlı olmadığı için `Resolve` o
> id'de `null` döner ve sağlayıcı yanlış gövde kurmak yerine **temiz hata** verir. Ekleyen, kaydı
> `AiStudioServiceExtensions`'a yazmayı unutursa sessiz bir bozulma değil bu hatayı görür.

> **Çakışma tuzağı.** İki satıcının da id'si "nano-banana" içerir; yalnız aileye bakan bir eşleşme kie'nin
> modeline **fal şeklinde gövde** kurardı. Profiller bu yüzden `Vendor` etiketi taşır
> (`ImageModelProfileTests` sabitler).

> **kie'de `system_prompt` kanalı yok** — kimlik kilidi tek `prompt`'a katlanır. **Önce kimlik, sonra
> sahne:** karakter sınırı aşılırsa kırpılan taraf yaratıcı yarıdır.

### Konfig

`AiStudio:Provider` **hot-reload**'dur — değişiklik sonraki işte geçerli olur, koşan işi bölmez (sağlayıcı
scoped). Her satıcının kendi bölümü yalnız kendi bağlantısını, model id'lerini ve satıcıya özel knob'larını
taşır; `Queue` bölümü ise **satıcı-nötrdür ve bilinçli olarak paylaşılır**: bunlar bizim hattımızı tarif
eder, bir satıcının wire protokolünü değil. Her satıcıya kopyalansaydı `Provider`'ı çevirmek özenle
ayarlanmış bir timeout'u sessizce değiştirebilirdi.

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

- **Key şeması:** işler `{prefix}/{tenantId}/{jobId}/source.webp` ve `.../{index}.webp`; platformun kendi
  kopyaları `{prefix}/inspirations/…` ve `{prefix}/scenes/{directionKey}/…`. Prefix
  `aws.S3.AiStudioKeyPrefix` — platform önekleri iş anahtarlarıyla **çakışamaz**, çünkü iş anahtarları
  sayısal tenantId ile başlar.
- **Prefix ortama özeldir ve zorunludur** (varsayılanı yoktur): prod `ai-studio`, test/staging
  `ai-studio-test`. Sebep iş anahtarlarının tamamen deterministik olması — GUID yok — ve tenant/job
  id'lerinin her ortamın kendi identity sayacından gelmesi: ortak bir prefix'te iki ortam kaza eseri değil,
  **yapısı gereği** aynı nesneye yazar. `DeleteJobAssetsAsync` bunu ağırlaştırır, çünkü sileceği anahtarları
  kayıtlı değerden değil config'den yeniden kurar. Varsayılan bırakılsaydı, satırı unutan yeni bir ortam
  sessizce prod'un deposuna yazardı; `required` olması bunu açılışta hataya çevirir.
- **Yazma/silme ortam sınırıyla kısıtlıdır** — `EnvironmentScopedObjectStorage` (bkz.
  [IMAGE-MANAGEMENT.md](../platform/IMAGE-MANAGEMENT.md#ortam-i̇zolasyonu)). Test veritabanı prod'dan restore
  edildiği için test ortamı prod'un anahtarlarını taşır; okuma serbesttir (restore edilmiş katalog görünür),
  ama silme/üzerine yazma reddedilir. Silme çağrılarının hepsi best-effort olduğundan reddedilen bir silme
  kullanıcıya hata olarak yansımaz, yalnızca loglanır.
- `UploadSourceAsync` — paylaşılan `ImageDecoder` ile validate + normalize (EXIF-strip), Q90 + 2048px cap
  (product source ile birebir aynı standart). `UploadVariationAsync`, `ExportForDownloadAsync` (indirmenin
  tek JPEG'i), `CopySourceAsync`, `CopyToInspirationAsync`, `UploadDirectionCoverAsync`, `DeleteAsync`.
  **İki okuma yolu ayrıdır:** `FetchAsync` baytları depodaki hâliyle verir (WebP, decode yok, ikinci
  kayıplı nesil yok) ve yalnız kendi servislerimize uzanan iç hatlar içindir — ürün galerisine kopyalama
  gibi; insana giden her şey `ExportForDownloadAsync`'ten geçer.
- **Paylaşılan görsel çekirdeği:** decode/validate/encode `Infrastructure/Services/Images/` altında —
  `ProductImageService` ile bire bir aynı kod yolu.
- **Hata teşhisi:** `PutAsync` hataları `AiStudioErrors.StorageFailed(operation)` döner — kod yalnız hangi
  adımın düştüğünü taşır; ham SDK istisnası (bucket adı, ARN, request id) depolama adaptörünün yapısal
  log'unda kalır, **API cevabına çıkmaz.**
- **URL'ler:** `GetAssetUrl` → CloudFront imzalı URL (browser teslimi, CDN caching);
  `GetExternalDownloadUrl` → 15 dk TTL'li S3 presigned GET (harici servisler için, CF'ten bağımsız).

---

## 9. Cross-Cutting

- **Güvenlik:** tenant izolasyonu tenant filtresi ve veri kapsamıyla otomatiktir — bir tenant'ın isteği
  yalnız kendi satırlarını okur. Tek tenant mantığı SuperAdmin'e açık okumaların platform dalıdır
  (`WithinScope()` / `AcrossTenants()`; örn. kütüphane, indirme, kredi defteri); geri kalanı
  tenant'a özgü rotalarda kalır (rota bazlı politika bölmesinin sebebi de bu: §6;
  [TENANT-ISOLATION.md](../platform/TENANT-ISOLATION.md)). `[FromForm]` taşıyan her endpoint
  `.DisableAntiforgery()` ister. `/hangfire` sadece SuperAdmin.
- **Hız limiti:** iş yaratan **dört** rota da (`jobs`, `jobs/from-product`, `jobs/edit`, `jobs/upscale`)
  `RateLimitPolicies.AiGeneration` taşır → dakikada 15 (`RateLimiting:AiGeneration`), aşınca **429**. Partition **tenant'tır** (faturalama
  birimi; bu rotalar `CanManageStore` olduğu için claim'de her zaman tenant var), IP değil. Bakiye tek
  başına yeterli fren değil: bir script mevcut bakiyeyi kredi-maliyetli, GPU'lu kuyruğa dakikalar içinde
  boşaltabilir.
- **Cache:** `CacheTags`'te yalnız `CreditPackages` ve `AiStudioDirections` (dil-bazlı partition + imzalı
  thumbnail URL'i nedeniyle UTC gece-yarısına bağlı TTL). Cüzdan, kütüphane ve İlham Galerisi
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

Migration'lar [Data/Migrations/](../src/backend/Infrastructure/Data/Migrations/) altında. Şemada
koddan okunamayan tek karar ilham galerisininki: `SourceTenantId`/`SourceAssetId`/`SourceInspirationId` için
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

Ağaç `AiStudio:` altındadır — `Provider` · `Queue` (satıcı-nötr hat politikası, §7) · `Render` ·
`Inspirations` · `WelcomeCredit` · `FalAi`/`KieAi` · `Planner` + `Anthropic`/`OpenAi`. `Render`,
`Inspirations` ve `WelcomeCredit` kendi ayrı sınıflarıdır (`AiStudioOptions.cs`'in içine gömülü değil);
geri kalanın şekli ve kod default'u `AiStudioOptions.cs`'te. Dağıtılan değerler `appsettings*.json`'da.

**Üç bölüm Application katmanındadır** — `Render` (`AiStudioRenderOptions`), `Inspirations`
(`AiStudioInspirationOptions`) ve `WelcomeCredit` (`WelcomeCreditOptions`) — çünkü onları sırasıyla create
validator'ı, promote handler'ı ve `TenantProvisioningService` okur, Application ise Infrastructure'a
referans veremez. `AiStudio` ağacının geri kalanı Infrastructure'da.

**Yazılmayan alan kod default'unu alır**: `appsettings.json`'da bir satır görmemek "bu kapalı" demek
değildir. Tek istisna `Planner:Provider` — `[Required]` ve kod default'u yok (§5.3).

**Secret'lar** `src/backend/Api/.env` (git-ignored; prod'da gerçek env override eder), `__` = nested:

```ini
AiStudio__Provider=<Stub|FalAi|KieAi>
AiStudio__FalAi__ApiKey=<fal-key>
AiStudio__KieAi__ApiKey=<kie-key>
AiStudio__Anthropic__ApiKey=<anthropic-key>
AiStudio__OpenAi__ApiKey=<openai-key>
AiStudio__Planner__Provider=<Anthropic|OpenAi>
```

`ApiKey` **asla** `appsettings.json`'a yazılmaz. Seçili sağlayıcının anahtarı yoksa uygulama açılışta hata
verir (`AiStudioOptions.Validate`). Planlayıcı
**anahtarının** eksikliği ise startup'ı engellemez — ama `ThrowOnFailure` varsayılan `true` olduğundan
**her render'ı düşürür**, sessizce zayıflatmaz. Asimetri bilinçli: eksik anahtar boot'u değil işi durdurur,
ve gürültülü durdurur.

**Hangfire** ayrı konfig gerektirmez: uygulama bağlantısını paylaşır, şemasını otomatik kurar, dashboard
`/hangfire`, worker sayısı varsayılan (`ProcessorCount * 5`).

---

## 12. Kapsam Dışı Kararlar

Bilerek yapılmayanlar — **bekleyen iş değildir.** Yeniden önermeden önce buraya bak.

- **Ürün-only; on-model/try-on ayrı hat.** Gerçek mm ölçü + takma noktası + anatomi/izin ister.
- **Cutout (BiRefNet) varsayılan KAPALI.** Gereksiz göründüğü için kapatıldı (A/B-1: temiz çiftlerde kalite
  başa baş). 2026-09-13'te stand sızıntısına çare mi diye yeniden sınandı: standın yarığına giren bandı da
  kesti ve model 4 yüzük görselinin 3'ünde bandı açık halka olarak çizdi; sızıntı açılış cümlesiyle çözüldü
  (playbook §2). Kod duruyor, gerçekten gerekirse `false` ile açılır.
- **Bedava re-render YOK.** Suistimale açık. Bunu ölçmek için konan "Ürün bozuk çıktı" sinyali de
  kaldırıldı — kuyumcular doldurmadı, ve sinyal motor hatasını kötü kaynak fotoğraftan ayıramıyordu.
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
- **"Kalanları tekrar dene" butonu ve dört preset'li "Yeniden üret" menüsü kaldırıldı** — taze bir job setin
  varyasyon sırasını ilk slottan başlattığı için eksikleri değil listenin **ilkini** üretiyordu. Kısmi teslim
  + varyasyon-bazlı iade duruyor; sıklık `LogPartialSuccess` ile ölçülür. Ücretli yeniden üretimin tek yolu
  serbest-metinli "Düzenle" (tek talimat, `jobs/edit`).
- **Asset silme soft-delete.** Kredi ödenmiş görselin kalıcı silinmesi telafisizdi ve "beğenilmedi"
  kanıtını siliyordu. S3 baytları korunur; çöp kutusu ekranı ileriye bırakıldı.

**Beğeni analitiği** — her varyasyonun doğumu (`Produced`) ve her kuyumcu eylemi `AiStudioAssetEvents`'e,
doğum künyesinin (yön/kanal/tip) kopyasıyla yazılır; analitik asset ömründen bağımsız. Komutlar
`AiStudioAssetEventOccurred` yayınlar, tek dinleyici yazar, best-effort. Ekran `/platform/ai-studio-stats`
(mercek = Direction/Channel/JewelryType; planlayıcının `Concept`'i kasıtlı olarak eksen **değil** — yüksek
kardinaliteli).

> **Sayım semantiği:** `Produced`/`Deleted` yapısal olarak görsel-başına-bir → düz `COUNT`. `Liked`
> kuyumcu-tetiklemeli, yani tekrarlanabilir → **görsel bazında `DISTINCT`**; düz sayılsaydı oran
> %100'ü aşabilirdi. **Enum int olarak persist edilir: emekliye ayrılan numara yeniden kullanılmaz**
> (bugün 9, eski `ProductChanged`) — yoksa yeni üye eski satırları sessizce devralır.

---

## 13. Ticari Model

**KuyumSmart AI+** tüm AI destekli içerik/görsel/kampanya kabiliyetlerinin çatı adıdır; **AI Studio** ilk
ve şu an tek modülüdür.

> Ürün konumlandırması ve müşteriye dönük özellik seti: [KUYUMSMART-CONTEXT.md](../KUYUMSMART-CONTEXT.md).

**Neden prepaid kredi — neden seat veya aylık abonelik değil** ("abonelik yapsak mı?" tartışması yeniden
açılırsa buradan başla):

- **AI maliyeti kullanıcı sayısıyla lineer artmaz** — 2 kişilik ekip yoğun, 10 kişilik ekip az üretebilir.
  Seat-bazlı satış compute'u yanlış eksende fiyatlar.
- **Kullanım düzenli dağılmaz** — sezon/kampanya döneminde yoğun, aylarca az. Otomatik aylık çekim esnafta
  "boşuna her ay para gidiyor" direnci üretir.
- **Prepaid operasyonu sadeleştirir** — başarısız recurring ödeme, kart güncelleme, iptal akışları ilk faza
  taşınmaz.
- **Satılan birim kredi, "görsel sayısı" değil** — kullanıcı yalnız seçtiği görseli sayar, sistem maliyeti
  üretilen TÜM varyasyonlarda oluşur. "1 kredi = 1 varyasyon" maliyeti doğru temsil eder.

