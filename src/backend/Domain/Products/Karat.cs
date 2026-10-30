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

    /// <summary>
    /// 995‰, and it means the same thing whether the metal arrives as scrap, as a certified bar or as
    /// a finished piece: on a Turkish counter "24 ayar" <i>is</i> 995. The 999.9 figure is a refinery
    /// reference, not a hallmark anything trades at here. Settled 2026-09-02 — the bar side had moved
    /// to 995 on 2026-08-24 while scrap stayed at 999.9, and the split is what made a drawer and the
    /// fiş that filled it disagree about the same ten grams.
    /// </summary>
    public const decimal Karat24Fineness = 0.995m;

    public const decimal Silver800Fineness = 0.800m;
    public const decimal Silver835Fineness = 0.835m;
    public const decimal Silver925Fineness = 0.925m;
    public const decimal Silver999Fineness = 0.999m; // Fine silver really is 999 — 24K gold is 995 here, see Karat24Fineness.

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
    /// The one karat the tenant hands out by the gram: 24 ayar, gram altın. Gold is taken in at every karat in
    /// <see cref="GoldKarats"/> — the tenant's own milyem prices any hallmark it is brought — but only 24 ayar is
    /// ever <i>sold</i> loose. 22 ayar and 14 ayar reach a customer as finished pieces, which are barcoded
    /// stock and priced on the piece's own card.
    /// </summary>
    public const Karat GramGoldKarat = Karat.Karat24;

    /// <summary>
    /// Every gold hallmark below gram altın's: gold alloyed with another metal. Two things are made of it
    /// and nothing else is — the hurda a customer brings, and the finished jewellery a supplier delivers.
    /// 24 ayar is neither: gold at that hallmark is gram altın, and there is no 24-ayar piece of jewellery
    /// to label out of a delivery. Mirrored in `ALLOYED_GOLD_KARATS` on the client.
    /// </summary>
    public static readonly FrozenSet<Karat> AlloyedGoldKarats = GoldKarats
        .Where(karat => karat != GramGoldKarat)
        .ToFrozenSet();

    /// <summary>
    /// The one hallmark a silver bar (gümüş külçe) may be held at: the provider quotes exactly one silver
    /// instrument, <c>GUMUS_TL</c> — a gram of fine silver — and there is no 925 ingot trade to price
    /// against. Sterling reaches the counter as jewelry, which is barcoded stock and already has a home.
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

    /// <summary>The hallmark number stamped on the piece — 585 for 14K, 925 for sterling.</summary>
    public static int GetMark(this Karat karat) => (int)Math.Round(karat.GetFineness() * 1000m);

    /// <summary>Returns a human-readable display string (e.g. "14K (585)" for gold, "925" for silver).</summary>
    public static string GetDisplayString(this Karat karat) =>
        KaratFineness.GoldKarats.Contains(karat) ? $"{(int)karat}K ({karat.GetMark()})" : $"{karat.GetMark()}";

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
