// A/B-1 harness (playbook §2 / AI-STUDIO-SYSTEM §12 Faz 2): direct-edit vs BiRefNet-cutout,
// side by side on real product photos. Throwaway measurement tool — NOT product code.
//
// Why a harness instead of driving real jobs: the two paths must differ in EXACTLY one thing
// (the cutout). Real jobs would also differ in jobId → different scene draws. Here one composed
// prompt/seed is shared by both paths of a pair, so the comparison is clean.
//
// Usage (from repo root; SPENDS REAL fal CREDITS — ~$0.09 per photo pair + BiRefNet pennies):
//   dotnet run --project tools/Ab1Harness -- "C:\Users\zorka\Desktop\ab1-test"
//
// File names pick the jewelry type: bilezik*, kupe*, set*, yuzuk*, kolye*. Outputs land in
// <inputDir>\results: the BiRefNet cutout, render A (cutout-first), render B (direct edit) and
// an index.html for side-by-side viewing.

using System.Text;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Services.AiStudio;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: dotnet run --project tools/Ab1Harness -- <inputDir>");
    return 1;
}

var inputDir = args[0];
if (!Directory.Exists(inputDir))
{
    Console.Error.WriteLine($"Input directory not found: {inputDir}");
    return 1;
}

// Locate src/backend/.env independently of the working directory: walk up from the compiled
// binary (tools/Ab1Harness/bin/...) until the repo root is found.
var envPath = FindEnvPath();
if (envPath is null)
{
    Console.Error.WriteLine("src/backend/.env not found anywhere above the harness binary.");
    return 1;
}

var apiKey = ReadApiKey(envPath); // never printed
if (apiKey.Contains("PASTE", StringComparison.OrdinalIgnoreCase) || apiKey.Length < 20)
{
    Console.Error.WriteLine(
        "src/backend/.env still has the placeholder — paste your real fal key first."
    );
    return 1;
}
var outDir = Path.Combine(inputDir, "results");
Directory.CreateDirectory(outDir);

string[] extensions = [".jpg", ".jpeg", ".png", ".webp"];
var inputs = Directory
    .EnumerateFiles(inputDir)
    .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
    .OrderBy(f => f)
    .ToList();
if (inputs.Count == 0)
{
    Console.Error.WriteLine($"No images (*.jpg|*.jpeg|*.png|*.webp) found in {inputDir}.");
    return 1;
}

// No default Authorization header: the provider attaches the key per queue request (from FalAiOptions.ApiKey),
// exactly like production wiring — and presigned/CDN downloads must stay headerless.
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };

var options = new AiStudioOptions
{
    Provider = AiImageProviderKind.FalAi,
    FalAi = new FalAiOptions { ApiKey = apiKey },
};
var monitor = new StaticMonitor<AiStudioOptions>(options);
var resolver = new FalEditModelResolver([
    new NanoBananaEditModel(monitor),
    new MaiImageEditModel(),
]);
var provider = new FalAiImageProvider(
    http,
    monitor,
    resolver,
    TimeProvider.System,
    new ConsoleLogger<FalAiImageProvider>()
);
var composer = new TemplateSceneComposer();

// One neutral, evidence-aligned studio scene shared by every pair — the scene is a controlled
// variable here; only the cutout differs between A and B. Mirrors the seeded "studio-white" tile.
var scene = new SceneFamilyBrief(
    "studio-white",
    "a seamless matte white studio sweep with a soft contact shadow beneath the piece",
    ["styled perfectly minimal and prop-free"],
    ["in a clean neutral pure-white palette"],
    "clutter, busy props, saturated colour casts"
);
var channel = AiStudioChannels.Definition(AiStudioChannel.Square);
const string ModelId = "fal-ai/nano-banana-2/edit";

var rows = new List<(string Name, string Note)>();
var ct = CancellationToken.None;

for (var i = 0; i < inputs.Count; i++)
{
    var file = inputs[i];
    var name = Path.GetFileNameWithoutExtension(file);
    var type = TypeFromName(name);
    Console.WriteLine($"── {name} ({type}) ──");

    // Same brief → same prompt + seed for both paths of this pair; jobId varies per product so
    // different products still draw different placements/palettes (real-system behaviour).
    var brief = new SceneBrief(
        JobId: 7000 + i,
        Scene: scene,
        LightMode: LightMode.SoftStudio,
        Channel: AiStudioChannel.Square,
        VariationCount: 1,
        JewelryType: type,
        PinnedRole: CompositionRole.Main,
        Mode: VariationMode.Explore,
        UserDirection: null
    );
    var variation = composer.Compose(brief)[0];
    var spec = new RenderSpec(
        variation.Prompt,
        variation.Seed,
        ModelId,
        channel.Width,
        channel.Height,
        channel.Tier
    );
    await File.WriteAllTextAsync(Path.Combine(outDir, $"{name}-prompt.txt"), variation.Prompt, ct);

    // ── A: cutout-first (today's pipeline) ─────────────────────────────────────
    var note = new StringBuilder();
    await using (var png = await ToPngAsync(file, ct))
    {
        var dataUri =
            $"data:image/png;base64,{Convert.ToBase64String(png.GetBuffer(), 0, (int)png.Length)}";
        var cleaned = await provider.RemoveBackgroundAsync(dataUri, ct);
        if (cleaned.IsSuccess)
        {
            await using var cutout = cleaned.Value;
            await SaveAsync(cutout, Path.Combine(outDir, $"{name}-cutout.png"), ct);
            cutout.Position = 0;
            var a = await provider.GenerateVariationsAsync(
                [new ProviderImageInput.InMemory(cutout, "image/png")],
                [spec],
                ct
            );
            if (a[0].IsSuccess)
            {
                await using var img = a[0].Value;
                await SaveAsync(img, Path.Combine(outDir, $"{name}-A-cutout.webp"), ct);
                Console.WriteLine("A (cutout-first): OK");
            }
            else
            {
                note.Append($"A render failed: {a[0].Error.Code}. ");
                Console.WriteLine($"A (cutout-first) FAILED: {a[0].Error.Code}");
            }
        }
        else
        {
            note.Append($"BiRefNet failed: {cleaned.Error.Code}. ");
            Console.WriteLine($"BiRefNet FAILED: {cleaned.Error.Code}");
        }
    }

    // ── B: direct edit (no cutout — Google/fal design intent) ──────────────────
    await using (var png = await ToPngAsync(file, ct))
    {
        var b = await provider.GenerateVariationsAsync(
            [new ProviderImageInput.InMemory(png, "image/png")],
            [spec],
            ct
        );
        if (b[0].IsSuccess)
        {
            await using var img = b[0].Value;
            await SaveAsync(img, Path.Combine(outDir, $"{name}-B-direct.webp"), ct);
            Console.WriteLine("B (direct edit): OK");
        }
        else
        {
            note.Append($"B render failed: {b[0].Error.Code}.");
            Console.WriteLine($"B (direct edit) FAILED: {b[0].Error.Code}");
        }
    }

    File.Copy(file, Path.Combine(outDir, Path.GetFileName(file)), overwrite: true);
    rows.Add((name, note.ToString()));
}

// Side-by-side viewer: input | cutout | A | B per row.
var html = new StringBuilder(
    "<!doctype html><meta charset='utf-8'><title>A/B-1: cutout vs direct</title>"
        + "<style>body{font-family:sans-serif;background:#111;color:#eee}table{border-collapse:collapse}"
        + "td,th{border:1px solid #444;padding:6px;vertical-align:top}img{max-width:340px;display:block}</style>"
        + "<h1>A/B-1 — A: BiRefNet cutout-first · B: direct edit</h1><table>"
        + "<tr><th>Ürün</th><th>Girdi</th><th>Cutout</th><th>A (cutout)</th><th>B (direkt)</th><th>Not</th></tr>"
);
foreach (var (name, note) in rows)
{
    var original = Path.GetFileName(inputs.First(f => Path.GetFileNameWithoutExtension(f) == name));
    html.Append(
        $"<tr><td>{name}</td><td><img src='{original}'></td><td><img src='{name}-cutout.png'></td>"
            + $"<td><img src='{name}-A-cutout.webp'></td><td><img src='{name}-B-direct.webp'></td><td>{note}</td></tr>"
    );
}
html.Append("</table>");
var indexPath = Path.Combine(outDir, "index.html");
await File.WriteAllTextAsync(indexPath, html.ToString(), ct);
Console.WriteLine($"\nDone. Open: {indexPath}");
return 0;

static JewelryType TypeFromName(string name)
{
    var n = name.ToLowerInvariant();
    if (n.Contains("bilezik") || n.Contains("bracelet"))
        return JewelryType.Bracelet;
    if (n.Contains("kupe") || n.Contains("küpe") || n.Contains("earring"))
        return JewelryType.Earring;
    if (n.Contains("set") || n.Contains("takim") || n.Contains("takım"))
        return JewelryType.Set;
    if (n.Contains("yuzuk") || n.Contains("yüzük") || n.Contains("ring"))
        return JewelryType.Ring;
    if (n.Contains("kolye") || n.Contains("necklace") || n.Contains("zincir"))
        return JewelryType.Necklace;
    return JewelryType.Unknown;
}

static string? FindEnvPath()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        var candidate = Path.Combine(dir.FullName, "src", "backend", ".env");
        if (File.Exists(candidate))
            return candidate;
    }
    return null;
}

static string ReadApiKey(string envPath)
{
    const string key = "AiStudio__FalAi__ApiKey=";
    foreach (var line in File.ReadLines(envPath))
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith(key, StringComparison.OrdinalIgnoreCase))
            return trimmed[key.Length..].Trim().Trim('"');
    }
    throw new InvalidOperationException("AiStudio__FalAi__ApiKey not found in src/backend/.env");
}

// Photos are normalised exactly like the real pipeline's inputs: PNG (the universal fal edit-model
// input, alpha-safe) with the longest side capped — matching the frontend's pre-upload compression.
static async Task<MemoryStream> ToPngAsync(string path, CancellationToken ct)
{
    using var image = await Image.LoadAsync(path, ct);
    if (Math.Max(image.Width, image.Height) > 1600)
        image.Mutate(x =>
            x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(1600, 1600) })
        );
    var ms = new MemoryStream();
    await image.SaveAsPngAsync(ms, ct);
    ms.Position = 0;
    return ms;
}

static async Task SaveAsync(Stream stream, string path, CancellationToken ct)
{
    stream.Position = 0;
    await using var file = File.Create(path);
    await stream.CopyToAsync(file, ct);
}

/// <summary>Fixed-value IOptionsMonitor — the harness has no config reload.</summary>
sealed class StaticMonitor<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue => value;

    public T Get(string? name) => value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

/// <summary>Minimal console logger so provider errors (fal status codes, bodies) are visible in the run output.</summary>
sealed class ConsoleLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    ) =>
        Console.WriteLine(
            $"[{logLevel}] {formatter(state, exception)}{(exception is null ? "" : $" :: {exception.Message}")}"
        );
}
