# AI Studio Render Katmanı — Dilim 1: Metadata + Kanal + Çok-Görsel Model Temeli

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Render boru hattının altyapısını çok-görsel, kanal-bilinçli, denetlenebilir hale getir — per-asset üretim metadata'sı, kanal→tier→model→kredi zinciri, ve N-elemanlı `image_urls` + `image_size` taşıyan provider seam'i. (Çeşitlilik/composer Dilim 2'de.)

**Architecture:** Mevcut Clean Architecture korunur (Domain→Application→Infrastructure). Kanal tanım tablosu (`AiStudioChannels`) kredi ön-kontrol, cüzdan tahsilatı ve provider `image_size` için **tek doğruluk kaynağı**. Provider seam'i (`IAiImageProvider.GenerateVariationsAsync`) tek `Stream` yerine `IReadOnlyList<Stream>` alır (Dilim 1 tek elemanlı geçer; referans/çoklu-ürün Dilim 6/7'de doldurur). `RenderSpec` model id + çıktı boyutu taşıyacak şekilde genişler. Bu dilimde **davranış geriye uyumlu**: kanal varsayılanı `Square` (Social, 1 kredi/varyasyon) olduğundan kredi tahsilatı bugünküyle aynı kalır; create komutuna kanal girişi Dilim 3'te eklenir.

**Tech Stack:** .NET 10 / C# 14, EF Core (SQL Server), Hangfire, fal.ai (Nano Banana 2 edit), ImageSharp, Result pattern.

## Global Constraints

- Backend **sıfır hata / sıfır yeni uyarı** ile derlenmeli (`dotnet build`). Doğrulama bu projede otomatik testle değil **build + migration + runtime smoke** ile yapılır (backend test projesi yok — mevcut konvansiyon).
- **Asla otomatik commit yok** (CLAUDE.md). Commit yalnızca kullanıcı açıkça isterse; plan adımlarındaki "Commit" kapıları kullanıcı onayına bağlıdır.
- Yeni hata yok: bu dilim iş kuralı/hatası eklemez (kredi, job yaşam döngüsü, S3 korunur).
- Migration repo kökünden çalıştırılır; sırlar `src/backend/.env` içinde (DotNetEnv yükler).
- Enum'lar EF konvansiyonuyla `int` saklanır. Mevcut AI Studio satırları için enum kolonları 0'a backfill olur — bu alanlar yeni audit/config alanları ve AI Studio yeni yayında olduğundan kabul edilebilir (anlamlı prod verisi yoksa backfill gereksiz — YAGNI).
- `image_size`/model çözümü yalnızca runner'da yapılır; provider `spec`'ten okur (tek çözüm noktası).

---

## Mevcut Durum (başlamadan önce)

Çalışma ağacında **uncommitted** olarak şunlar zaten var (önceki oturumda uygulandı, henüz migration yok):
- Yeni dosyalar: `AiImageTier.cs`, `AiStudioChannel.cs` (+`AiStudioChannels` tablosu), `AiStudioShotType.cs`
- `AiStudioAsset.cs`: `ModelId, Seed, ComposedPrompt, PresetKeySnapshot, Channel, Tier, SourceRecipeAssetId?, IsFavorite` eklendi
- `AiStudioJob.cs`: `Channel(=Square), UserDirection?, ShotType(=Auto), SourceRecipeAssetId?` eklendi
- `AiStudioAssetConfiguration.cs`: `ModelId(128), ComposedPrompt(2000), PresetKeySnapshot(100)`, `{TenantId,Created}` index
- `AiStudioJobConfiguration.cs`: `UserDirection(500)`
- `AiStudioOptions.cs`: `SocialModelId, PremiumModelId, ModelForTier(tier)` (varsayılan ikisi de `fal-ai/nano-banana-2/edit`)

**Bu dilimde EKSİK olan ve eklenecek:** `RecipeJson` (asset), `SeasonalTheme` enum + `SeasonalTheme?` (job), migration, provider seam (N-image + image_size + per-tier model), runner kablolaması (kanal-tier kredi + model/size çözümü + asset metadata doldurma).

**Not (DRY):** ChatGPT'nin "AvoidRules"u zaten `PresetRenderProfile.NegativePack` olarak var — **yeni preset kolonu eklenmez**; presete-özel negatif içerik Dilim 2 seeder'ında yazılır.

---

## Task 1: Domain alanlarını tamamla + EF config + migration

**Files:**
- Create: `src/backend/Domain/AiStudio/Studio/SeasonalTheme.cs`
- Modify: `src/backend/Domain/AiStudio/Studio/AiStudioAsset.cs` (`RecipeJson` ekle)
- Modify: `src/backend/Domain/AiStudio/Studio/AiStudioJob.cs` (`SeasonalTheme?` ekle)
- Modify: `src/backend/Infrastructure/Data/Configurations/AiStudioAssetConfiguration.cs`
- Create (üretilir): `src/backend/Infrastructure/Data/Migrations/<ts>_AddAiStudioRenderMetadata.cs` (+ `.Designer.cs`)

**Interfaces:**
- Produces: `AiStudioAsset.RecipeJson` (string, default `string.Empty`) — Dilim 2 composer doldurur, "bu tarzda üret" referansının yapısal kaynağı. `AiStudioJob.SeasonalTheme` (`SeasonalTheme?`) — Dilim 2/3 kullanır. `SeasonalTheme` enum (Kampanya/Özel Gün alt-teması).

- [ ] **Step 1: `SeasonalTheme` enum dosyasını oluştur**

`src/backend/Domain/AiStudio/Studio/SeasonalTheme.cs`:

```csharp
namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// Sub-theme of the "Kampanya / Özel Gün" preset. Kullanıcı bu preseti seçtiğinde küçük bir listeden seçer;
/// hiçbir zaman tarihe göre OTOMATİK seçilmez (tarih yalnızca UI sıralamasını etkiler). Seçilmezse
/// <see cref="GeneralGift"/> kullanılır (nötr: din/tarih iddiası yok). Hicri-takvim bağımlılığı yoktur —
/// <see cref="Religious"/> görselini isteyen kuyumcu bunu zaten bilip seçer.
/// </summary>
public enum SeasonalTheme
{
    /// <summary>Genel Hediye / Premium Kampanya — nötr varsayılan.</summary>
    GeneralGift = 0,

    /// <summary>Bayram / dini-resmi özel gün hediyesi.</summary>
    Religious = 1,

    /// <summary>Bridal / düğün.</summary>
    Bridal = 2,

    /// <summary>Yılbaşı / kış.</summary>
    Winter = 3,

    /// <summary>Sevgililer Günü.</summary>
    Valentines = 4,

    /// <summary>Anneler Günü.</summary>
    MothersDay = 5,

    /// <summary>Sonbahar.</summary>
    Autumn = 6,
}
```

- [ ] **Step 2: `AiStudioAsset`'e `RecipeJson` ekle**

`AiStudioAsset.cs` içinde, `ComposedPrompt` özelliğinden hemen sonra ekle:

```csharp
    /// <summary>The structured "recipe" the variety engine produced for THIS variation (preset, surface,
    /// lighting, camera, composition, negativeSpace, colorPalette, backgroundColor, effect, variationRole) as
    /// a small JSON blob. Empty until the composer (Dilim 2) fills it. Re-applied — not the flat prompt — when
    /// this asset is chosen as a style reference ("generate in this style"), so the style transfers reliably to
    /// a different product.</summary>
    public string RecipeJson { get; set; } = string.Empty;
```

- [ ] **Step 3: `AiStudioJob`'a `SeasonalTheme?` ekle**

`AiStudioJob.cs` içinde, `ShotType` özelliğinden hemen sonra ekle:

```csharp
    /// <summary>Sub-theme when <see cref="Channel"/> uses the "Kampanya / Özel Gün" preset; null otherwise.
    /// Never auto-selected by date — the user picks it (date only affects UI ordering). Null falls back to
    /// <see cref="SeasonalTheme.GeneralGift"/> at compose time.</summary>
    public SeasonalTheme? SeasonalTheme { get; set; }
```

- [ ] **Step 4: EF config — `RecipeJson`'ı açıkça nvarchar(max) bırak (yorum) ; başka alan gerekmez**

`AiStudioAssetConfiguration.cs` içinde, mevcut `PresetKeySnapshot` satırından sonra ekle:

```csharp
        // RecipeJson is a small JSON blob (no fixed cap) → leave it nvarchar(max) by convention; the composer
        // (Dilim 2) bounds the content. Channel/Tier/SourceRecipeAssetId/Seed/IsFavorite map by EF convention
        // (enum→int, int?→nullable int, bool→bit) — no explicit configuration needed.
```

> `AiStudioJobConfiguration.cs`'e ek gerekmez: `SeasonalTheme?` konvansiyonla nullable int olur.

- [ ] **Step 5: Derlemeyi doğrula (migration'dan önce)**

Run: `dotnet build src/backend/Infrastructure/Infrastructure.csproj -nologo -clp:ErrorsOnly`
Expected: Hata yok. (Entity + config derlenir; migration henüz yok.)

- [ ] **Step 6: Migration oluştur**

Run (repo kökünden):
```bash
dotnet ef migrations add AddAiStudioRenderMetadata --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
```
Expected: `<timestamp>_AddAiStudioRenderMetadata.cs` üretilir. İçinde `AiStudioAssets` tablosuna `ModelId, Seed, ComposedPrompt, RecipeJson, PresetKeySnapshot, Channel, Tier, SourceRecipeAssetId, IsFavorite` ve `AiStudioJobs` tablosuna `Channel, UserDirection, ShotType, SeasonalTheme, SourceRecipeAssetId` kolonları eklenir.

- [ ] **Step 7: Üretilen migration'ı gözden geçir**

`Data/Migrations/<ts>_AddAiStudioRenderMetadata.cs`'i aç. Doğrula:
- Sütun tipleri doğru (`ModelId` nvarchar(128), `ComposedPrompt` nvarchar(2000), `RecipeJson` nvarchar(max), `PresetKeySnapshot` nvarchar(100), `UserDirection` nvarchar(500), enum'lar `int`).
- Beklenmeyen tablo silme/yeniden adlandırma **yok** (yalnızca ADD COLUMN).
- `{TenantId, Created}` index'i daha önce eklenmediyse burada görünür.

- [ ] **Step 8: Veritabanını güncelle**

Run (repo kökünden):
```bash
dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api
```
Expected: Migration uygulanır, hata yok.

- [ ] **Step 9: Tam backend derlemesi**

Run: `dotnet build src/backend/Api/Api.csproj -nologo`
Expected: `Build succeeded. 0 Warning(s) 0 Error(s)`.

- [ ] **Step 10 (kullanıcı onaylı commit):** Kullanıcı isterse:
```bash
git add src/backend/Domain/AiStudio src/backend/Infrastructure/Data
git commit -m "feat(ai-studio): add render metadata fields + SeasonalTheme + migration"
```

---

## Task 2: Provider seam — `image_size` + per-tier model + N-elemanlı `image_urls`

**Files:**
- Modify: `src/backend/Application/Common/Interfaces/AiStudio/RenderSpec.cs`
- Modify: `src/backend/Application/Common/Interfaces/AiStudio/IAiImageProvider.cs`
- Modify: `src/backend/Infrastructure/Services/AiStudio/FalAiImageProvider.cs`
- Modify: `src/backend/Infrastructure/Services/AiStudio/StubAiImageProvider.cs`

**Interfaces:**
- Consumes: `RenderSpec(Prompt, Seed)` (mevcut, PromptComposer üretir).
- Produces: `RenderSpec` artık `ModelId`/`Width`/`Height` init-property taşır (varsayılan boş/0; runner doldurur). `IAiImageProvider.GenerateVariationsAsync(IReadOnlyList<Stream> imageInputs, int count, RenderSpec spec, CancellationToken)` — Task 3 runner bunu çağırır.

- [ ] **Step 1: `RenderSpec`'i model + çıktı boyutuyla genişlet**

`RenderSpec.cs`'i değiştir (pozisyonel imza KORUNUR — PromptComposer değişmez; yeni alanlar init-property):

```csharp
namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// The fully-resolved render instructions handed to an <see cref="IAiImageProvider"/>: the composed positive
/// prompt, a stable seed, and the resolved model + master output size. <see cref="ModelId"/>/<see cref="Width"/>/
/// <see cref="Height"/> are populated by the runner from the job's channel→tier (see
/// <c>AiStudioChannels</c> + <c>AiStudioOptions.ModelForTier</c>); the prompt + seed come from
/// <see cref="KuyumSmart.Infrastructure.Services.AiStudio.PromptComposer"/>.
/// </summary>
/// <param name="Prompt">Fully composed prompt (base + scene + lighting + avoid-list folded in).</param>
/// <param name="Seed">Stable per-preset seed so renders are reproducible and preset-distinct.</param>
public sealed record RenderSpec(string Prompt, int Seed)
{
    /// <summary>fal model id resolved from the channel's tier (e.g. <c>fal-ai/nano-banana-2/edit</c>).</summary>
    public string ModelId { get; init; } = string.Empty;

    /// <summary>Master output width in px (channel-defined). 0 means "let the model decide" (legacy/stub).</summary>
    public int Width { get; init; }

    /// <summary>Master output height in px (channel-defined). 0 means "let the model decide".</summary>
    public int Height { get; init; }
}
```

- [ ] **Step 2: Derlemeyi doğrula (kullanım yerleri kırılmamalı)**

Run: `dotnet build src/backend/Infrastructure/Infrastructure.csproj -nologo -clp:ErrorsOnly`
Expected: Hata yok (pozisyonel imza korunduğu için `PromptComposer.Compose` ve provider'lar hâlâ derlenir).

- [ ] **Step 3: `IAiImageProvider.GenerateVariationsAsync` imzasını N-image yap**

`IAiImageProvider.cs` içindeki `GenerateVariationsAsync` imzasını değiştir:

```csharp
    /// <summary>
    /// Generates <paramref name="count"/> variations from one or more cleaned image inputs following
    /// <paramref name="spec"/>. <paramref name="imageInputs"/> is sent as the model's <c>image_urls</c> array:
    /// a single cleaned product today; the same seam carries a style reference (Dilim 6) or several products to
    /// compose (Dilim 7). Each input stream is positioned at 0 and owned by the caller.
    /// </summary>
    Task<Result<IReadOnlyList<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<Stream> imageInputs,
        int count,
        RenderSpec spec,
        CancellationToken cancellationToken
    );
```

- [ ] **Step 4: `FalAiImageProvider.GenerateVariationsAsync`'i güncelle**

`FalAiImageProvider.cs` içindeki `GenerateVariationsAsync` metodunu tümüyle şununla değiştir:

```csharp
    public async Task<Result<IReadOnlyList<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<Stream> imageInputs,
        int count,
        RenderSpec spec,
        CancellationToken cancellationToken
    )
    {
        const string step = "render";

        // Encode every input once → one shared image_urls array reused across variations (each with its own seed).
        var dataUris = new List<string>(imageInputs.Count);
        foreach (var input in imageInputs)
            dataUris.Add(await ToDataUriAsync(input, cancellationToken));

        var outputs = new List<Stream>(count);
        try
        {
            for (var i = 0; i < count; i++)
            {
                var payload = new
                {
                    prompt = spec.Prompt,
                    image_urls = dataUris,
                    image_size = new { width = spec.Width, height = spec.Height },
                    seed = spec.Seed + i, // preset-distinct, per-variation reproducible
                    output_format = "png", // lossless transport; we re-encode to WebP below
                    safety_tolerance = opts.SafetyTolerance,
                };

                var result = await SubmitAndAwaitAsync(spec.ModelId, payload, step, cancellationToken);
                if (result.IsFailure)
                    return await FailAndDisposeAsync(outputs, result.Error);

                using var doc = result.Value;
                // Edit models return { images: [ { url } ], seed }.
                if (
                    !doc.RootElement.TryGetProperty("images", out var images)
                    || images.ValueKind != JsonValueKind.Array
                    || images.GetArrayLength() == 0
                    || !images[0].TryGetProperty("url", out var urlProp)
                    || urlProp.GetString() is not { Length: > 0 } url
                )
                    return await FailAndDisposeAsync(outputs, AiStudioErrors.ProviderReturnedNoImage(step));

                var webp = await DownloadAndReencodeAsync(url, spec.ModelId, quality: 90, step, cancellationToken);
                if (webp.IsFailure)
                    return await FailAndDisposeAsync(outputs, webp.Error);

                outputs.Add(webp.Value);
            }
        }
        catch
        {
            await DisposeAllAsync(outputs);
            throw;
        }

        return Result.Success<IReadOnlyList<Stream>>(outputs);
    }
```

> Not: `opts.EditModelId` artık burada kullanılmaz (model `spec.ModelId`'den gelir); `EditModelId` geriye-uyum için `AiStudioOptions`'ta kalır. `RemoveBackgroundAsync` değişmez.

- [ ] **Step 5: `StubAiImageProvider.GenerateVariationsAsync`'i yeni imzaya uyarlatır**

`StubAiImageProvider.cs` içindeki `GenerateVariationsAsync`'i değiştir:

```csharp
    public async Task<Result<IReadOnlyList<Stream>>> GenerateVariationsAsync(
        IReadOnlyList<Stream> imageInputs,
        int count,
        RenderSpec spec,
        CancellationToken cancellationToken
    )
    {
        // Stub tints the first (primary) input; extra inputs (reference / multi-product) are ignored offline.
        var primary = imageInputs[0];
        primary.Position = 0;
        using var source = await Image.LoadAsync(primary, cancellationToken);

        var outputs = new List<Stream>(count);
        for (var i = 1; i <= count; i++)
        {
            using var variant = source.Clone(ctx => ctx.Hue(60f * i).Brightness(1f + 0.1f * i));
            var ms = new MemoryStream();
            await variant.SaveAsWebpAsync(ms, new WebpEncoder { Quality = 90 }, cancellationToken);
            ms.Position = 0;
            outputs.Add(ms);
        }

        return Result.Success<IReadOnlyList<Stream>>(outputs);
    }
```

- [ ] **Step 6: Derlemeyi doğrula**

Run: `dotnet build src/backend/Api/Api.csproj -nologo`
Expected: Tek kalan hata, `AiStudioJobRunner`'ın hâlâ eski imzayı (`cleanedSource` tek stream) çağırması olabilir — bu Task 3'te düzeltilir. Eğer bu noktada runner'ı derlemek istiyorsan Task 3 ile birlikte yürüt. (İzole istersen: runner çağrısını geçici olarak `new[] { cleanedSource }` yap; ama Task 3 zaten bunu kalıcı yapıyor.)

> Pratik öneri: Task 2 ve Task 3 arka arkaya tek derleme kapısıyla yürütülebilir, çünkü imza değişikliği runner'ı zorunlu olarak etkiler.

---

## Task 3: Runner kablolaması — kanal-tier kredi + model/size çözümü + asset metadata

**Files:**
- Modify: `src/backend/Infrastructure/Services/Background/AiStudioJobRunner.cs`

**Interfaces:**
- Consumes: `RenderSpec` (+ModelId/Width/Height), `AiStudioChannels.Definition/CreditCost`, `AiStudioOptions.ModelForTier`, yeni `IAiImageProvider.GenerateVariationsAsync(IReadOnlyList<Stream>, …)`.
- Produces: Tam doldurulmuş `AiStudioAsset` satırları (ModelId/Seed/ComposedPrompt/PresetKeySnapshot/Channel/Tier) ve kanal-tier kredi tahsilatı.

- [ ] **Step 1: Runner'a `IOptions<AiStudioOptions>` enjekte et**

`AiStudioJobRunner` primary constructor'ına parametre ekle (mevcut parametreler korunur):

```csharp
public sealed partial class AiStudioJobRunner(
    ApplicationDbContext dbContext,
    IAiImageProvider provider,
    IAiStudioAssetService assets,
    IAiStudioCreditService credits,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<AiStudioOptions> options,
    ILogger<AiStudioJobRunner> logger
) : IAiStudioJobRunner
{
    private readonly FalAiOptions falOptions = options.Value.FalAi;
```

> Dosyanın başına gerekli `using` zaten var mı kontrol et: `Microsoft.Extensions.Options` (IOptions). Yoksa ekle. `KuyumSmart.Infrastructure.Services.AiStudio` zaten using'lerde (`AiStudioOptions`/`FalAiOptions` oradan gelir).

- [ ] **Step 2: `RenderAsync` içinde kanal tanımı + model + boyutu çöz**

`RenderAsync` içinde, `var spec = PromptComposer.Compose(preset);` satırından **hemen sonra** ekle:

```csharp
        // Resolve the channel recipe ONCE: output size (image_size), quality tier, credit cost, and the
        // per-tier fal model. Single source of truth so the charge, the provider size, and the recorded
        // asset metadata all agree. Channel defaults to Square (Social) until the create flow sets it (Dilim 3).
        var channelDef = AiStudioChannels.Definition(job.Channel);
        var modelId = falOptions.ModelForTier(channelDef.Tier);
        spec = spec with { ModelId = modelId, Width = channelDef.Width, Height = channelDef.Height };
```

- [ ] **Step 3: Krediyi kanal-tier maliyetiyle tahsil et**

`RenderAsync` içindeki kredi tüketim bloğunu (mevcut `var consume = await credits.ConsumeAsync(job.TenantId, job.VariationCount, …)`) şununla değiştir:

```csharp
        // 3. Charge credits = variationCount × per-channel cost (Social=1, Premium=2). With the default Square
        //    channel this equals VariationCount, so behavior is unchanged until channel selection lands (Dilim 3).
        var totalCredits = job.VariationCount * channelDef.CreditCost;
        var consume = await credits.ConsumeAsync(job.TenantId, totalCredits, ConsumeRef(job.Id), cancellationToken);
        EnsureSuccess(consume, "credit-charge");
```

Ve aynı blokta `trackedJob.StartRendering(trackedJob.VariationCount)` çağrısını şununla değiştir:

```csharp
        EnsureSuccess(trackedJob.StartRendering(totalCredits));
```

> `trackedJob.ComposedPrompt = spec.Prompt.Truncate(2000);` satırı **kalır** (job-seviyesi audit kopyası, geçişsel — Dilim 2'de composer değişince kaldırılacak).

- [ ] **Step 4: Provider çağrısını N-image imzasına geçir**

`RenderAsync` içindeki `provider.GenerateVariationsAsync(cleanedSource, trackedJob.VariationCount, spec, cancellationToken)` çağrısını şununla değiştir:

```csharp
        // Single cleaned product today; the list seam carries a style reference (Dilim 6) / multiple products
        // (Dilim 7) later with no further provider changes.
        var variations = await provider.GenerateVariationsAsync(
            new[] { cleanedSource },
            trackedJob.VariationCount,
            spec,
            cancellationToken
        );
```

- [ ] **Step 5: Asset oluştururken üretim metadata'sını doldur**

`RenderAsync` içindeki `dbContext.AiStudioAssets.Add(new AiStudioAsset { … })` bloğunu şununla değiştir:

```csharp
                    dbContext.AiStudioAssets.Add(
                        new AiStudioAsset
                        {
                            TenantId = trackedJob.TenantId,
                            JobId = trackedJob.Id,
                            AssetKey = upload.Value,
                            VariationNumber = variationNumber,
                            // "Which model made this image" provenance + reference/audit metadata.
                            ModelId = spec.ModelId,
                            Seed = spec.Seed + i, // matches the provider's per-variation seed (spec.Seed + i)
                            ComposedPrompt = spec.Prompt.Truncate(2000),
                            PresetKeySnapshot = preset.Key,
                            Channel = trackedJob.Channel,
                            Tier = channelDef.Tier,
                            // RecipeJson (Dilim 2), SourceRecipeAssetId (Dilim 6), IsFavorite (Dilim 4): defaults.
                        }
                    );
```

> `preset` değişkeni `RenderAsync` kapsamında zaten mevcut (Step 0'da yüklenir); `i` döngü indeksidir (0-based) ve `variationNumber = i + 1`.

- [ ] **Step 6: Tam backend derlemesi (sıfır uyarı)**

Run: `dotnet build src/backend/Api/Api.csproj -nologo`
Expected: `Build succeeded. 0 Warning(s) 0 Error(s)`.

- [ ] **Step 7: Runtime smoke (Stub provider — varsayılan)**

`AiStudio:Provider` ayarı `Stub` (varsayılan) ile backend'i çalıştır:
```bash
cd src/backend/Api && dotnet run
```
Bir render job'u tetikle (mevcut frontend AI Studio akışı veya doğrudan create endpoint'i; 2 varyasyon). Doğrula:
- Job `Completed` oluyor, 2 asset üretiliyor.
- DB'de `AiStudioAssets` satırlarında `ModelId` (stub'da boş kalabilir — `ModelForTier` config değeri yazılır; stub config'i FalAi değilse `SocialModelId` yine yazılır), `Seed`, `ComposedPrompt`, `PresetKeySnapshot`, `Channel=2 (Square)`, `Tier=0 (Social)` **dolu**.
- Kredi tüketimi = `VariationCount × 1` (Square) — bugünkü davranışla aynı.

Run (DB doğrulama, opsiyonel):
```sql
SELECT TOP 5 Id, JobId, VariationNumber, ModelId, Seed, Channel, Tier, LEN(ComposedPrompt) AS PromptLen, PresetKeySnapshot
FROM AiStudioAssets ORDER BY Id DESC;
```
Expected: Son job'un satırlarında alanlar dolu.

- [ ] **Step 8 (kullanıcı onaylı commit):** Kullanıcı isterse:
```bash
git add src/backend/Application/Common/Interfaces/AiStudio src/backend/Infrastructure/Services
git commit -m "feat(ai-studio): channel-aware credits + per-tier model + N-image provider + asset provenance"
```

---

## Self-Review (yazımdan sonra, spec'e karşı)

**Spec coverage (tasarım dosyası §Dilim 1):**
- "AiStudioChannel" → zaten var (Mevcut Durum); kanal-tier kredi + image_size Task 3'te tüketilir ✓
- "asset/job alan genişlemesi (RecipeJson dahil)" → Task 1 (RecipeJson, SeasonalTheme) + mevcut alanlar ✓
- "migration" → Task 1 Step 6-8 ✓
- "per-tier + çok-görsel model config" → `AiStudioOptions` (mevcut); model çözümü Task 3 Step 2 ✓
- "image_size + per-variation prompt/seed + N-elemanlı image_urls provider'a" → Task 2 (image_size, N-image), seed per-variation (`spec.Seed + i`) ✓. **Per-variation farklı PROMPT** bilinçli olarak Dilim 2'ye bırakıldı (composer); Dilim 1'de tek prompt tüm varyasyonlara uygulanır (mevcut davranış) — slice sınırı.
- "AvoidRules" → mevcut `NegativePack`; yeni kolon yok (DRY), içerik Dilim 2 ✓

**Placeholder taraması:** Kod adımlarının hepsinde gerçek kod var; "TBD/TODO" yok. ✓

**Type tutarlılığı:** `GenerateVariationsAsync(IReadOnlyList<Stream>, int, RenderSpec, CancellationToken)` — interface, FalAi, Stub, runner çağrısı (`new[] { cleanedSource }`) hepsi aynı. `RenderSpec` init-property'leri (`ModelId/Width/Height`) Task 2'de tanımlı, Task 3'te `with` ile doldurulur, FalAi'de okunur. `channelDef.CreditCost/Tier/Width/Height` `AiStudioChannelDefinition` ile aynı. `AiStudioAsset.Seed` long, `spec.Seed + i` int → implicit dönüşüm güvenli. ✓

**Kapsam dışı (sonraki dilimler):** create komutuna kanal/seasonal girişi (Dilim 3), composer + RecipeJson doldurma + 12 preset seeder + NegativePack içerikleri (Dilim 2), job.ComposedPrompt kaldırma (Dilim 2).

---

## Execution Handoff

Plan kaydedildi: `docs/superpowers/plans/2026-06-28-ai-studio-render-slice-1.md`.

Kullanıcı tercihi (bu oturumda alındı): **sıralı çekirdek + cerrahi subagent.** Yürütme:
- **Inline (executing-plans)** ile bu oturumda görev-görev ilerle, her task sonunda derleme/migration/smoke kapısı + kullanıcı onaylı commit.
- Subagent yalnızca bağımsız yan iş çıkarsa (bu dilimde yok) kullanılır.
