using System.Collections.Frozen;
using System.Text.Json.Serialization;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// Purity (ayar) values for gold and silver jewelry.
/// Gold karats use values 8–24; silver ayar values use 800–999 (millesimal fineness mark).
/// </summary>
/// <remarks>
/// [FromForm] binding sends the numeric value ("8" for 8K, "925" for 925 ayar) — resolved via Enum.TryParse.
/// [JsonStringEnumMemberName] controls System.Text.Json serialization ("8K", "925", …) in API responses.
/// </remarks>
public enum Karat
{
    [JsonStringEnumMemberName("8K")]
    Karat8 = 8,

    [JsonStringEnumMemberName("10K")]
    Karat10 = 10,

    [JsonStringEnumMemberName("14K")]
    Karat14 = 14,

    [JsonStringEnumMemberName("18K")]
    Karat18 = 18,

    [JsonStringEnumMemberName("21K")]
    Karat21 = 21,

    [JsonStringEnumMemberName("22K")]
    Karat22 = 22,

    [JsonStringEnumMemberName("24K")]
    Karat24 = 24,

    [JsonStringEnumMemberName("800")]
    Silver800 = 800,

    [JsonStringEnumMemberName("835")]
    Silver835 = 835,

    [JsonStringEnumMemberName("925")]
    Silver925 = 925,

    [JsonStringEnumMemberName("999")]
    Silver999 = 999,
}

/// <summary>Fineness constants and metal-group sets for <see cref="Karat"/>. Safe to use in EF queries.</summary>
public static class KaratFineness
{
    // ── EF LINQ constants (inlined by the compiler — always SQL-translatable) ─────
    public const decimal Karat8Fineness = 0.333m;
    public const decimal Karat10Fineness = 0.417m;
    public const decimal Karat14Fineness = 0.585m;
    public const decimal Karat18Fineness = 0.750m;
    public const decimal Karat21Fineness = 0.875m; // Hallmark 875‰. Gulf-standard purity; reaches Turkish counters as scrap (hurda).
    public const decimal Karat22Fineness = 0.916m; // Jewelry hallmark standard (916‰) — not the mathematical fraction 22/24 = 0.9166…
    public const decimal Karat24Fineness = 0.999m; // Same numeric value as Silver999Fineness (both 99.9% pure) — intentional, distinct symbols.

    /// <summary>
    /// What a certified Turkish gram altın bar (Darphane / GMR / İAR) is actually stamped at — 995
    /// milyem, not <see cref="Karat24Fineness"/>'s 999.9. Confirmed 2026-08-24: 995 is the standard,
    /// dominant certified-ingot fineness in the Turkish market; 999.9 is the "has altın"/pure-reference
    /// figure a few premium refineries also sell. Used only by <see cref="KaratExtensions.GetBarFineness"/>
    /// for <c>ValuableKind.GoldBar</c> at 24K — scrap (hurda) assayed as 24K still books at
    /// <see cref="Karat24Fineness"/> until that question is settled; see <c>sorular.md</c>.
    /// </summary>
    public const decimal GoldBar24KaratFineness = 0.995m;

    public const decimal Silver800Fineness = 0.800m;
    public const decimal Silver835Fineness = 0.835m;
    public const decimal Silver925Fineness = 0.925m;
    public const decimal Silver999Fineness = 0.999m; // Same numeric value as Karat24Fineness (both 99.9% pure) — intentional, distinct symbols.

    // ── Metal-group sets ──────────────────────────────────────────────────────────
    public static readonly FrozenSet<Karat> GoldKarats = FrozenSet.Create(
        Karat.Karat8,
        Karat.Karat10,
        Karat.Karat14,
        Karat.Karat18,
        Karat.Karat21,
        Karat.Karat22,
        Karat.Karat24
    );

    /// <summary>
    /// The hallmarks a stamped bar (gram altın) may be held at — the subset of <see cref="GoldKarats"/>
    /// the provider quotes a direct market price for (<c>GRAM_ALTIN</c> / <c>AYAR_22</c> /
    /// <c>AYAR_14</c>; see <c>docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md</c>). Scrap keeps the full
    /// set — the shop's own milyem prices any hallmark — but a bar has nothing to price 8K/10K/18K/21K
    /// at: the market prints no bar quote for them, and deriving one by fineness ratio was the exact
    /// discount-nobody-agreed-to bug <see cref="ValuationMath.Bullion"/> exists to avoid.
    /// </summary>
    public static readonly FrozenSet<Karat> GoldBarKarats = FrozenSet.Create(Karat.Karat14, Karat.Karat22, Karat.Karat24);

    /// <summary>
    /// The one hallmark a silver bar (gümüş külçe) may be held at. Narrower than
    /// <see cref="GoldBarKarats"/> because the market is narrower: the provider quotes exactly one
    /// silver instrument, <c>GUMUS_TL</c> — a gram of fine silver — and there is no 925 ingot trade to
    /// price against. Sterling reaches the counter as jewelry or as scrap, and both of those already
    /// have a home.
    /// </summary>
    public static readonly FrozenSet<Karat> SilverBarKarats = FrozenSet.Create(Karat.Silver999);

    public static readonly FrozenSet<Karat> SilverKarats = FrozenSet.Create(
        Karat.Silver800,
        Karat.Silver835,
        Karat.Silver925,
        Karat.Silver999
    );
}

/// <summary>Runtime helpers for <see cref="Karat"/>. Do not use inside EF queries.</summary>
public static class KaratExtensions
{
    private static readonly FrozenDictionary<Karat, decimal> FinenessByKarat = new Dictionary<Karat, decimal>
    {
        [Karat.Karat8] = KaratFineness.Karat8Fineness,
        [Karat.Karat10] = KaratFineness.Karat10Fineness,
        [Karat.Karat14] = KaratFineness.Karat14Fineness,
        [Karat.Karat18] = KaratFineness.Karat18Fineness,
        [Karat.Karat21] = KaratFineness.Karat21Fineness,
        [Karat.Karat22] = KaratFineness.Karat22Fineness,
        [Karat.Karat24] = KaratFineness.Karat24Fineness,
        [Karat.Silver800] = KaratFineness.Silver800Fineness,
        [Karat.Silver835] = KaratFineness.Silver835Fineness,
        [Karat.Silver925] = KaratFineness.Silver925Fineness,
        [Karat.Silver999] = KaratFineness.Silver999Fineness,
    }.ToFrozenDictionary();

    /// <summary>Returns the fineness coefficient for this karat (e.g. 0.585 for 14K).</summary>
    public static decimal GetFineness(this Karat karat)
    {
        if (!FinenessByKarat.TryGetValue(karat, out var fineness))
            throw new ArgumentException($"Unknown karat: {karat}", nameof(karat));
        return fineness;
    }

    /// <summary>
    /// Fineness a stamped bar (gram altın) is actually certified at — <see cref="GetFineness"/> for
    /// every karat except 24K, where a certified bar is 995 milyem
    /// (<see cref="KaratFineness.GoldBar24KaratFineness"/>) rather than the 999.9 "has altın" figure
    /// <see cref="GetFineness"/> returns. Callers pricing or booking <c>ValuableKind.GoldBar</c> use
    /// this, never <see cref="GetFineness"/> directly — scrap keeps <see cref="GetFineness"/>.
    /// </summary>
    public static decimal GetBarFineness(this Karat karat) =>
        karat == Karat.Karat24 ? KaratFineness.GoldBar24KaratFineness : karat.GetFineness();

    /// <summary>Returns a human-readable display string (e.g. "14K (585)" for gold, "925" for silver).</summary>
    public static string GetDisplayString(this Karat karat)
    {
        var mark = (int)Math.Round(karat.GetFineness() * 1000);
        return KaratFineness.GoldKarats.Contains(karat) ? $"{(int)karat}K ({mark})" : $"{mark}";
    }

    /// <summary>Returns the compact label string used on ZPL thermal labels (e.g. "14K" for gold, "925" for silver).</summary>
    public static string ToLabelString(this Karat karat)
    {
        var n = (int)karat;
        return n <= 24 ? $"{n}K" : $"{n}";
    }

    /// <summary>Returns true when this purity value is valid for the given metal type. Returns false when metalType is null.</summary>
    public static bool IsValidFor(this Karat purity, MetalType? metalType) =>
        metalType switch
        {
            MetalType.Gold => KaratFineness.GoldKarats.Contains(purity),
            MetalType.Silver => KaratFineness.SilverKarats.Contains(purity),
            _ => false,
        };
}
