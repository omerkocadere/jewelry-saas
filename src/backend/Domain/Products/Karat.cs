using System.Collections.Frozen;
using System.Text.Json.Serialization;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// Purity (ayar) values for gold and silver jewelry.
/// Gold karats use values 8–24; silver ayar values use 800–999 (millesimal fineness mark).
/// <c>None = 0</c> is reserved for FixedCost products (no purity).
/// </summary>
/// <remarks>
/// [FromForm] binding sends the numeric value ("8" for 8K, "925" for 925 ayar) — resolved via Enum.TryParse.
/// [JsonStringEnumMemberName] controls System.Text.Json serialization ("8K", "925", …) in API responses.
/// </remarks>
public enum Karat
{
    None = 0,

    [JsonStringEnumMemberName("8K")]
    Karat8 = 8,

    [JsonStringEnumMemberName("10K")]
    Karat10 = 10,

    [JsonStringEnumMemberName("14K")]
    Karat14 = 14,

    [JsonStringEnumMemberName("18K")]
    Karat18 = 18,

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

/// <summary>
/// Purity-to-fineness helpers and metal-group membership.
/// Constants are public for use in EF LINQ expression trees — <see cref="GetFineness"/> cannot be translated to SQL.
/// </summary>
public static class KaratFineness
{
    // ── EF LINQ constants ─────────────────────────────────────────────────────────
    public const decimal Karat8Fineness = 0.333m;
    public const decimal Karat10Fineness = 0.417m;
    public const decimal Karat14Fineness = 0.585m;
    public const decimal Karat18Fineness = 0.750m;
    public const decimal Karat22Fineness = 0.916m;
    public const decimal Karat24Fineness = 0.999m;
    public const decimal Silver800Fineness = 0.800m;
    public const decimal Silver835Fineness = 0.835m;
    public const decimal Silver925Fineness = 0.925m;
    public const decimal Silver999Fineness = 0.999m;

    // ── Metal-group sets ──────────────────────────────────────────────────────────
    public static readonly FrozenSet<Karat> GoldKarats = FrozenSet.Create(
        Karat.Karat8,
        Karat.Karat10,
        Karat.Karat14,
        Karat.Karat18,
        Karat.Karat22,
        Karat.Karat24
    );

    public static readonly FrozenSet<Karat> SilverKarats = FrozenSet.Create(
        Karat.Silver800,
        Karat.Silver835,
        Karat.Silver925,
        Karat.Silver999
    );

    // ── Runtime fineness lookup ───────────────────────────────────────────────────
    private static readonly FrozenDictionary<Karat, decimal> FinenessByKarat = new Dictionary<Karat, decimal>
    {
        [Karat.Karat8] = Karat8Fineness,
        [Karat.Karat10] = Karat10Fineness,
        [Karat.Karat14] = Karat14Fineness,
        [Karat.Karat18] = Karat18Fineness,
        [Karat.Karat22] = Karat22Fineness,
        [Karat.Karat24] = Karat24Fineness,
        [Karat.Silver800] = Silver800Fineness,
        [Karat.Silver835] = Silver835Fineness,
        [Karat.Silver925] = Silver925Fineness,
        [Karat.Silver999] = Silver999Fineness,
    }.ToFrozenDictionary();

    public static decimal GetFineness(Karat karat)
    {
        if (!FinenessByKarat.TryGetValue(karat, out var fineness))
            throw new ArgumentException($"Unknown karat: {karat}", nameof(karat));
        return fineness;
    }

    public static int GetFinenessMark(Karat karat) => (int)Math.Round(GetFineness(karat) * 1000);

    public static IEnumerable<Karat> GetAllKarats() => GoldKarats.Concat(SilverKarats).OrderBy(k => (int)k);

    public static string GetDisplayString(Karat karat)
    {
        if (karat == Karat.None)
            return string.Empty;
        return GoldKarats.Contains(karat) ? $"{(int)karat}K ({GetFinenessMark(karat)})" : $"{GetFinenessMark(karat)}";
    }

    public static bool IsValidFor(this Karat purity, MetalType metalType) =>
        metalType switch
        {
            MetalType.Gold => GoldKarats.Contains(purity),
            MetalType.Silver => SilverKarats.Contains(purity),
            _ => false,
        };
}
