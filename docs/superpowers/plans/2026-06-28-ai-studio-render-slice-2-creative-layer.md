# AI Studio Render — Dilim 2: Yaratıcı Katman (Preset Modeli + Composer)

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans. Inline. Bu dilim coupled bir refactor:
> şema (preset) + onu okuyan beyin (composer) birlikte değişir. Build kapıları mantıksal grupların sonunda
> (her micro-task değil) — ara red normal. Gate = `dotnet build` (0/0) + migration + runtime seed/smoke.

**Goal:** Yaratıcı katmanı sıfırdan kur. Eski flat preset profili (`PresetRenderProfile`) ve dumb `PromptComposer`
gider; yerine **yalın preset modeli** (`PresetStyle`) + **akıllı composer** (`ISceneComposer`/`TemplateSceneComposer`)
+ **paylaşılan `JewelryRenderRules`** gelir. 12 preset sıfırdan seed'lenir; eski 32 + dev render verisi silinir.

**Architecture:** Tasarım dokümanı (`~/.claude/plans/...crispy-chipmunk.md`) §5/§6 kanonik. Preset = ana estetik yön
(DB). Composer = tek beyin: per-variation prompt/seed/rol/recipeJson üretir; kuyum zekası + çeşitlilik + guardrails +
UserDirection filtresi `JewelryRenderRules`'ta (Template + ileride LLM ortak). Provider per-variation spec listesi alır.

**Tech Stack:** .NET 10 / EF Core (primitive collection → JSON), System.Text.Json, ImageSharp, Result.

## Global Constraints

- Backend **0 hata / 0 yeni uyarı** (slice sonunda). Backend test projesi yok → build + migration + runtime smoke.
- **Asla otomatik commit yok.**
- **2a+2b birleşik** (PromptComposer şim israfını önlemek için).
- Composer **saf/deterministik** (aynı brief → aynı plan). Guardrails her prompt'un **en sonunda** (UserDirection ezemez).
- **İnsan yok / kimlik koru** universal; **nötr** kullanıcı mesajı (dini gerekçe asla).
- ProductContext (katalog zekası) bu dilimde **scaffold**: composer kabul eder, runner `null` geçer (Dilim 4 bağlar).

---

## Task 1: Preset domain modeli (sıfırdan)

**Files:**
- Create: `Domain/AiStudio/Studio/Presets/MetalAffinity.cs`
- Create: `Domain/AiStudio/Studio/Presets/PresetStyle.cs` (eski `PresetRenderProfile`'ın yerine)
- Delete: `Domain/AiStudio/Studio/Presets/PresetRenderProfile.cs`, `Domain/AiStudio/Studio/Presets/CropSafety.cs`
- Modify: `Domain/AiStudio/Studio/Presets/AiStudioPreset.cs`

- [ ] **Step 1: `MetalAffinity` enum**
```csharp
namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>Which metal family a preset flatters — biases the composer's metal-aware light/surface and the
/// one-click auto-mix selection (e.g. wood = warm/yellow-gold; marble = cool/diamond).</summary>
public enum MetalAffinity { Any = 0, Warm = 1, Cool = 2 }
```

- [ ] **Step 2: `PresetStyle` value object** (yeni; `PresetRenderProfile`'ı değiştirir)
```csharp
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>
/// The lean "aesthetic direction" of a preset — what the composer anchors on, NOT a full prompt. The composer
/// (TemplateSceneComposer) expands this into per-variation prompts by sampling variety dimensions and layering
/// jewelry intelligence + guardrails. Mapped as flat columns on the preset (RecommendedChannels as a JSON list).
/// </summary>
/// <param name="Surface">Signature surface/background, e.g. "polished black acrylic with a controlled reflection".</param>
/// <param name="Lighting">Signature lighting, e.g. "single soft spotlight, rim light, deep falloff".</param>
/// <param name="Mood">Short style/palette descriptor, e.g. "dramatic premium editorial".</param>
/// <param name="Avoid">Preset-specific negatives (universal no-human/identity rules live in the composer guardrails).</param>
/// <param name="MetalAffinity">Metal family this preset flatters (composer bias).</param>
/// <param name="RecommendedChannels">Channels this preset suits — gallery highlight + one-click auto-mix.</param>
public sealed record PresetStyle(
    string Surface,
    string Lighting,
    string Mood,
    string Avoid,
    MetalAffinity MetalAffinity,
    IReadOnlyList<AiStudioChannel> RecommendedChannels
);
```

- [ ] **Step 3: `AiStudioPreset` yeni şema**

`AiStudioPreset.cs` içindeki "Structured model-side profile" bölümünü ve `Create`/`Update`/`Apply` imzalarını yeni
modele çevir. Yeni alanlar:
```csharp
    // ─── Style (lean aesthetic direction; composer expands it) ─────────────────
    public string Surface { get; private set; } = string.Empty;
    public string Lighting { get; private set; } = string.Empty;
    public string Mood { get; private set; } = string.Empty;
    public string Avoid { get; private set; } = string.Empty;
    public MetalAffinity MetalAffinity { get; private set; }
    public IReadOnlyList<AiStudioChannel> RecommendedChannels { get; private set; } = [];
```
`Create`/`Update` `PresetStyle style` alır; `Apply` içinde:
```csharp
        ArgumentException.ThrowIfNullOrWhiteSpace(style.Surface);
        ArgumentException.ThrowIfNullOrWhiteSpace(style.Lighting);
        ArgumentException.ThrowIfNullOrWhiteSpace(style.Mood);
        ArgumentException.ThrowIfNullOrWhiteSpace(style.Avoid);
        ...
        Surface = style.Surface.Trim();
        Lighting = style.Lighting.Trim();
        Mood = style.Mood.Trim();
        Avoid = style.Avoid.Trim();
        MetalAffinity = style.MetalAffinity;
        RecommendedChannels = style.RecommendedChannels;
```
Eski `SceneIntent/CropSafety/NegativePack/BasePrompt` alanları + ilgili using kaldırılır.

- [ ] **Step 4: `CropSafety.cs` ve `PresetRenderProfile.cs` sil.**

> Build burada henüz RED olabilir (config/CRUD/seeder/PromptComposer eski tipi kullanıyor) — Task 2-6'da düzelir.

---

## Task 2: EF config + CRUD/validators yeni modele

**Files:**
- Modify: `Infrastructure/Data/Configurations/AiStudioPresetConfiguration.cs`
- Modify: `Application/.../Create/CreateAiStudioPresetCommand.cs` + `.../Create/CreateAiStudioPresetCommandValidator.cs`
- Modify: `Application/.../Update/UpdateAiStudioPresetCommand.cs` + `.../Update/UpdateAiStudioPresetCommandValidator.cs`
- Rename/Modify: `Application/.../Common/PresetRenderProfileValidator.cs` → `PresetStyleValidator.cs`
- Modify (yorum): `Application/.../Get/GetAiStudioPresetsQuery.cs` (kod değişmez; sadece eski sütun adlarını anan yorum güncellenir)

- [ ] **Step 1: `AiStudioPresetConfiguration`** — eski profil sütun konfigürasyonunu yeni alanlarla değiştir:
```csharp
        builder.Property(p => p.Surface).HasMaxLength(1000).IsRequired();
        builder.Property(p => p.Lighting).HasMaxLength(1000).IsRequired();
        builder.Property(p => p.Mood).HasMaxLength(500).IsRequired();
        builder.Property(p => p.Avoid).HasMaxLength(1000).IsRequired();
        // MetalAffinity: enum→int by convention. RecommendedChannels: primitive collection (List<enum>) → EF maps
        // it to a JSON column automatically (.NET 8+). No explicit config needed.
```
(Mevcut Key/DisplayName/Description/index konfigürasyonu korunur.)

- [ ] **Step 2: `PresetStyleValidator`** (eski `PresetRenderProfileValidator`'ı değiştir):
```csharp
public sealed class PresetStyleValidator : AbstractValidator<PresetStyle>
{
    public PresetStyleValidator()
    {
        RuleFor(x => x.Surface).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Lighting).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Mood).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Avoid).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.MetalAffinity).IsInEnum();
        RuleForEach(x => x.RecommendedChannels).IsInEnum();
    }
}
```

- [ ] **Step 3: Create/Update komutları** — `PresetRenderProfile Profile` → `PresetStyle Style`; handler `preset.Create/Update(..., request.Style, ...)`. Validator'larda `RuleFor(x => x.Profile).SetValidator(new PresetRenderProfileValidator())` → `RuleFor(x => x.Style).SetValidator(new PresetStyleValidator())`.

- [ ] **Step 4: `GetAiStudioPresetsQuery`** — yalnızca yorumdaki "BasePrompt, NegativePack, SceneIntent" örneğini "Surface, Lighting, Mood, Avoid" yap. Projeksiyon kodu zaten profil alanlarını seçmiyor → değişmez.

---

## Task 3: Migration — preset şeması + reset + job.ComposedPrompt drop

**Files:** Create (üretilir): migration `RebuildAiStudioCreativeLayer`
(Bu, Task 5'teki `AiStudioJob.ComposedPrompt` kaldırma + entity değişiklikleriyle birlikte tek migration'da toplanır;
bu yüzden Task 3 **Task 5'ten sonra** çalıştırılır — sıra notu: önce tüm entity değişiklikleri, sonra tek migration.)

> NOT: Bu task'ı Task 5'ten SONRA yürüt (tüm domain değişiklikleri bitince tek migration). Burada planlandı çünkü
> mantıksal olarak şemaya ait.

- [ ] **Step 1:** Tüm domain değişiklikleri (Task 1 + Task 5'teki job.ComposedPrompt kaldırma) bitince:
```bash
dotnet ef migrations add RebuildAiStudioCreativeLayer --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
```
- [ ] **Step 2:** Üretilen migration `Up`'ının **başına** reset SQL ekle (FK-güvenli sıra):
```csharp
            // Pre-production reset: legacy 32-preset catalog + dev render rows are disposable (AI Studio never ran
            // in production). Clear assets → jobs → presets so the new schema + seeder start clean. Credit tables untouched.
            migrationBuilder.Sql("DELETE FROM [AiStudioAssets];");
            migrationBuilder.Sql("DELETE FROM [AiStudioJobs];");
            migrationBuilder.Sql("DELETE FROM [AiStudioPresets];");
```
Geri kalan (drop SceneIntent/CropSafety/NegativePack/BasePrompt + ComposedPrompt; add Surface/Mood/MetalAffinity/
RecommendedChannels) EF tarafından üretilir. Gözden geçir: beklenmeyen tablo silme yok.
- [ ] **Step 3:** `dotnet ef database update ...`

---

## Task 4: Composer sözleşmeleri (Application)

**Files:** Create `ISceneComposer.cs`, `SceneBrief.cs`, `RenderPlan.cs` (Application/Common/Interfaces/AiStudio).

İçerik (tasarım §6): `VariationRole` enum (CleanHero/MacroDetail/StyledScene/LuxuryEditorial); `RenderVariation(Prompt,
Seed, Role, RecipeJson)`; `RenderPlan(IReadOnlyList<RenderVariation>)`; `PresetBrief(Key, Group, Surface, Lighting,
Mood, Avoid, MetalAffinity)`; `ProductRenderContext(string? MetalTone, string? ProductType, bool HasGemstones)`;
`SceneBrief(PresetBrief Preset, AiStudioChannel Channel, int VariationCount, AiStudioShotType ShotType, string?
UserDirection, SeasonalTheme? SeasonalTheme, ProductRenderContext? Product)`; `ISceneComposer.Compose(SceneBrief) →
RenderPlan`. (Tam kod yürütmede; tipler purely additive → build green.)

---

## Task 5: `JewelryRenderRules` + `TemplateSceneComposer` + provider + runner + DI + PromptComposer sil + job.ComposedPrompt kaldır

**Files:**
- Create: `Infrastructure/Services/AiStudio/JewelryRenderRules.cs` (paylaşılan static bilgi tabanı)
- Create: `Infrastructure/Services/AiStudio/TemplateSceneComposer.cs`
- Delete: `Infrastructure/Services/AiStudio/PromptComposer.cs`
- Modify: `Application/.../IAiImageProvider.cs` (per-variation specs), `FalAiImageProvider.cs`, `StubAiImageProvider.cs`, `RenderSpec.cs` (doc)
- Modify: `Infrastructure/Services/Background/AiStudioJobRunner.cs` (ISceneComposer enjekte, brief, per-variation, RecipeJson; remove job.ComposedPrompt write)
- Modify: `Infrastructure/Services/AiStudio/AiStudioServiceExtensions.cs` (`AddSingleton<ISceneComposer, TemplateSceneComposer>()`)
- Modify: `Domain/AiStudio/Studio/AiStudioJob.cs` (remove `ComposedPrompt`), `Infrastructure/Data/Configurations/AiStudioJobConfiguration.cs` (remove its config line)

- [ ] **Step 1: `JewelryRenderRules`** (static; Template + LLM ortak):
  - `Guardrails` const (insan yok / kimlik koru / yazı-logo yok / ürün dominant / kontrollü specular).
  - `Sanitize(string? userDirection) → string?` (yasak: insan/el/manken/model; metal/taş rengi-sayısı değişimi;
    yazı/logo ekleme — TR+EN keyword/regex; kalan yönü döndür).
  - `MetalGuidance(string? metalTone, MetalAffinity affinity) → string` (sıcak/soğuk ışık+yüzey rehberi).
  - `SeasonalFlavor(SeasonalTheme? theme) → string` (GeneralGift nötr default).
  - `CompositionFor(AiStudioChannel channel, VariationRole role) → string` (negatif-alan/kadraj; Story dikey).
  - Çeşitlilik boyut havuzları (yüzey tonu/ışık yönü/DoF/palet/efekt/prop) + `StableSeed(key)` (FNV-1a) + `Mix`.

- [ ] **Step 2: `TemplateSceneComposer : ISceneComposer`** — `Compose(brief)`: `count=Clamp(1..4)`; `sanitized=
  JewelryRenderRules.Sanitize(brief.UserDirection)`; `baseSeed=StableSeed(brief.Preset.Key)`; her i için:
  rol=AssignRole(i,count,shotType) → dims=Sample(seed,brief,role) → prompt = build( Surface(+tone) · Lighting(+dir/DoF)
  · Mood · role framing · MetalGuidance · palette/effect · CompositionFor(channel,role) · seasonal(grup Seasonal ise) ·
  sanitized direction · **Guardrails (en son)** · "Avoid: "+preset.Avoid ) → recipeJson(System.Text.Json) →
  `RenderVariation(prompt, baseSeed+i, role, recipeJson)`.

- [ ] **Step 3: Provider per-variation** — `GenerateVariationsAsync(IReadOnlyList<Stream> imageInputs,
  IReadOnlyList<RenderSpec> specs, CancellationToken)`. FalAi: `foreach spec` → payload(prompt=spec.Prompt,
  image_urls=dataUris, image_size={spec.Width,spec.Height}, seed=spec.Seed, model=spec.ModelId). Stub: spec başına tint.

- [ ] **Step 4: Runner rewiring** — `ISceneComposer composer` enjekte; `PromptComposer.Compose` → `composer.Compose(brief)`;
  `channelDef`+`modelId` çöz; `specs = plan.Variations.Select(v => new RenderSpec(v.Prompt, v.Seed){ModelId, Width,
  Height})`; provider'a `[cleanedSource]` + `specs`; asset'e `v.Prompt/v.Seed/v.RecipeJson/v.Role`→ ComposedPrompt/Seed/
  RecipeJson/(+PresetKeySnapshot/Channel/Tier/ModelId). `trackedJob.ComposedPrompt=...` satırını **kaldır**. totalCredits
  mantığı aynı.

- [ ] **Step 5: DI** — `services.AddSingleton<ISceneComposer, TemplateSceneComposer>();`

- [ ] **Step 6: PromptComposer.cs sil; `AiStudioJob.ComposedPrompt` + config satırı kaldır.**

> Bu task bitince **Task 3'ü** (migration) çalıştır (tüm entity değişiklikleri tamam).

---

## Task 6: Seeder — 12 preset sıfırdan (yeni modelle)

**Files:** Modify `Infrastructure/Data/Seeders/AiStudioPresetSeeder.cs`

`Recipe(...)` helper'ını yeni `PresetStyle`'a çevir; `BuildCatalog()`'u 12 presetle yaz (tasarım §10; her preset:
Key/DisplayName/Description/Group/SortOrder + `PresetStyle(Surface, Lighting, Mood, Avoid, MetalAffinity,
RecommendedChannels)`). Dosya başı doc'u 12-preset gerçekliğine güncelle. Tam katalog metni yürütmede yazılır
(en iyi kalite, sıfırdan; tasarım §10 tablosu + §7 kuyum zekası rehberliğinde).

12 (key → Group, MetalAffinity): `studio-white`/Ecommerce/Any · `studio-grey`/Ecommerce/Any ·
`studio-black-contrast`/Ecommerce/Cool · `luxe-black-mirror`/LuxuryEditorial/Any · `luxe-velvet`/LuxuryEditorial/Any ·
`luxe-silk`/LuxuryEditorial/Any · `luxe-golden-warm`/LuxuryEditorial/Warm · `natural-marble`/NatureOrganic/Cool ·
`natural-wood`/NatureOrganic/Warm · `natural-floral`/NatureOrganic/Any · `campaign-occasion`/Seasonal/Any ·
`social-pastel`/SocialMedia/Any.

---

## Task 7: Build + migration + seed + smoke

- [ ] **Step 1:** `dotnet build src/backend/Api/Api.csproj -nologo` → 0/0 (tüm coupled değişiklikler tamam).
- [ ] **Step 2:** (Task 3 migration zaten uygulandı.) Uygulamayı başlat → seeder 12 preseti ekler.
- [ ] **Step 3 (DB doğrulama):** `SELECT [Key],[Group],MetalAffinity,RecommendedChannels FROM AiStudioPresets ORDER BY [Group],SortOrder;` → tam 12, RecommendedChannels JSON dolu, eski key'ler yok.
- [ ] **Step 4 (çeşitlilik smoke, Stub):** bir job → N varyasyon **farklı prompt+seed+rol+recipeJson**; her prompt sonunda Guardrails; insan/yazı yok.
- [ ] **Step 5 (i18n):** 12 preset için `AiStudio.Preset.{key}.DisplayName/Description` anahtarlarını backend `AppTranslations.{tr,en,de}.json`'a ekle (picker lokalizasyonu — fallback DB değeri zaten var).
- [ ] **Step 6 (kullanıcı onaylı commit).**

---

## Self-Review

**Coverage:** preset yalın model (PresetStyle: Surface/Lighting/Mood/Avoid/MetalAffinity/RecommendedChannels) ✓ ·
eski profil/CropSafety/BasePrompt silindi ✓ · composer ISceneComposer + TemplateSceneComposer + paylaşılan
JewelryRenderRules ✓ · per-variation prompt/seed/rol/recipeJson ✓ · Guardrails+UserDirection filtresi (paylaşılan) ✓ ·
12 preset sıfırdan ✓ · eski 32 + dev veri reset ✓ · PromptComposer silindi, job.ComposedPrompt kaldırıldı ✓ ·
ProductContext scaffold (runner null, Dilim 4 bağlar) ✓ · frontend ripple yok (DTO değişmedi) ✓.

**Coupled refactor notu:** ara build red olabilir; tek migration tüm entity değişiklikleri bitince; final build 0/0.

**Kapsam dışı:** create kanal/seasonal/productId girişi + UX (Dilim 4), overlay/favori/referans/çoklu-ürün, LlmSceneComposer.
