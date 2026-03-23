using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json.Serialization;

namespace KuyumSmart.Domain.Products;

/// <summary>Marks a <see cref="Karat"/> enum member with the <see cref="MetalType"/> it belongs to.</summary>
[AttributeUsage(AttributeTargets.Field)]
internal sealed class ForMetalAttribute(MetalType metal) : Attribute
{
    public MetalType Metal => metal;
}

/// <summary>
/// Purity (ayar) values for gold and silver jewelry.
/// Each value represents a fineness level; its decimal coefficient is the millesimal fineness.
/// Gold karats use values 8–24 (matching the karat number).
/// Silver ayar values use 800–999 (matching the millesimal fineness mark).
/// </summary>
/// <remarks>
/// [FromForm] binding works by sending the numeric value (e.g. "8" for 8K, "925" for 925 ayar).
/// ASP.NET Core's EnumConverter resolves it via Enum.TryParse because the enum value matches.
/// [JsonStringEnumMemberName] only affects System.Text.Json (GET responses).
/// </remarks>
public enum Karat
{
    // ── Gold ────────────────────────────────────────────────────────────────

    /// <summary>8 Karat gold — 333 ‰ (33.3% pure gold)</summary>
    [ForMetal(MetalType.Gold)]
    [JsonStringEnumMemberName("8K")]
    Karat8 = 8,

    /// <summary>10 Karat gold — 417 ‰ (41.7% pure gold)</summary>
    [ForMetal(MetalType.Gold)]
    [JsonStringEnumMemberName("10K")]
    Karat10 = 10,

    /// <summary>14 Karat gold — 585 ‰ (58.5% pure gold)</summary>
    [ForMetal(MetalType.Gold)]
    [JsonStringEnumMemberName("14K")]
    Karat14 = 14,

    /// <summary>18 Karat gold — 750 ‰ (75.0% pure gold)</summary>
    [ForMetal(MetalType.Gold)]
    [JsonStringEnumMemberName("18K")]
    Karat18 = 18,

    /// <summary>22 Karat gold — 916 ‰ (91.6% pure gold)</summary>
    [ForMetal(MetalType.Gold)]
    [JsonStringEnumMemberName("22K")]
    Karat22 = 22,

    /// <summary>24 Karat gold — 999 ‰ (99.9% pure gold)</summary>
    [ForMetal(MetalType.Gold)]
    [JsonStringEnumMemberName("24K")]
    Karat24 = 24,

    // ── Silver ───────────────────────────────────────────────────────────────

    /// <summary>800 ayar silver — 800 ‰ (80.0% pure silver)</summary>
    [ForMetal(MetalType.Silver)]
    [JsonStringEnumMemberName("800")]
    Silver800 = 800,

    /// <summary>835 ayar silver — 835 ‰ (83.5% pure silver)</summary>
    [ForMetal(MetalType.Silver)]
    [JsonStringEnumMemberName("835")]
    Silver835 = 835,

    /// <summary>925 ayar silver (Sterling) — 925 ‰ (92.5% pure silver)</summary>
    [ForMetal(MetalType.Silver)]
    [JsonStringEnumMemberName("925")]
    Silver925 = 925,

    /// <summary>999 ayar silver (Fine Silver) — 999 ‰ (99.9% pure silver)</summary>
    [ForMetal(MetalType.Silver)]
    [JsonStringEnumMemberName("999")]
    Silver999 = 999,
}

/// <summary>
/// Helper class for purity-to-fineness calculations and conversions.
/// Provides millesimal fineness constants and helpers for both gold and silver purity values.
/// </summary>
public static class KaratFineness
{
    // Public constants for use in LINQ expression trees — GetFineness() cannot be translated to SQL.

    // Gold
    public const decimal Karat8Fineness = 0.333m;
    public const decimal Karat10Fineness = 0.417m;
    public const decimal Karat14Fineness = 0.585m;
    public const decimal Karat18Fineness = 0.750m;
    public const decimal Karat22Fineness = 0.916m;
    public const decimal Karat24Fineness = 0.999m;

    // Silver
    public const decimal Silver800Fineness = 0.800m;
    public const decimal Silver835Fineness = 0.835m;
    public const decimal Silver925Fineness = 0.925m;
    public const decimal Silver999Fineness = 0.999m;

    // Built once at startup from [ForMetal] attributes — adding a new Karat member
    // with the attribute automatically updates all derived lookups below.
    private static readonly FrozenDictionary<Karat, MetalType> MetalByKarat = typeof(Karat)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .ToFrozenDictionary(
            f => (Karat)f.GetValue(null)!,
            f =>
                f.GetCustomAttribute<ForMetalAttribute>()?.Metal
                ?? throw new InvalidOperationException($"Karat.{f.Name} is missing the [ForMetal] attribute.")
        );

    /// <summary>The set of all valid <see cref="Karat"/> values for gold jewelry.</summary>
    public static readonly FrozenSet<Karat> GoldKarats = MetalByKarat
        .Where(kv => kv.Value == MetalType.Gold)
        .Select(kv => kv.Key)
        .ToFrozenSet();

    /// <summary>The set of all valid <see cref="Karat"/> values for silver jewelry.</summary>
    public static readonly FrozenSet<Karat> SilverKarats = MetalByKarat
        .Where(kv => kv.Value == MetalType.Silver)
        .Select(kv => kv.Key)
        .ToFrozenSet();

    private static readonly FrozenDictionary<Karat, decimal> FinenessByKarat = new Dictionary<Karat, decimal>
    {
        { Karat.Karat8, Karat8Fineness },
        { Karat.Karat10, Karat10Fineness },
        { Karat.Karat14, Karat14Fineness },
        { Karat.Karat18, Karat18Fineness },
        { Karat.Karat22, Karat22Fineness },
        { Karat.Karat24, Karat24Fineness },
        { Karat.Silver800, Silver800Fineness },
        { Karat.Silver835, Silver835Fineness },
        { Karat.Silver925, Silver925Fineness },
        { Karat.Silver999, Silver999Fineness },
    }.ToFrozenDictionary();

    /// <summary>
    /// Gets the millesimal fineness (decimal fraction) for the specified karat value.
    /// </summary>
    /// <param name="karat">The karat value</param>
    /// <returns>Fineness as decimal fraction (e.g., 0.585 for 14K)</returns>
    /// <exception cref="ArgumentException">Thrown when karat value is not defined</exception>
    public static decimal GetFineness(Karat karat)
    {
        if (!FinenessByKarat.TryGetValue(karat, out var fineness))
        {
            throw new ArgumentException($"Unknown karat value: {karat}", nameof(karat));
        }

        return fineness;
    }

    /// <summary>
    /// Gets the fineness mark (hallmark number) in parts per thousand for the specified karat.
    /// </summary>
    /// <param name="karat">The karat value</param>
    /// <returns>Fineness mark (e.g., 585 for 14K)</returns>
    public static int GetFinenessMark(Karat karat)
    {
        return (int)Math.Round(GetFineness(karat) * 1000);
    }

    /// <summary>
    /// Gets all available karat values.
    /// </summary>
    public static IEnumerable<Karat> GetAllKarats()
    {
        return MetalByKarat.Keys.OrderBy(k => (int)k);
    }

    /// <summary>
    /// Gets a language-neutral display string for a karat value.
    /// Gold karats use karat notation (e.g., "14K (585)"); silver uses the millesimal fineness mark (e.g., "925").
    /// </summary>
    /// <param name="karat">The karat value</param>
    /// <returns>Formatted display string — no locale-specific text</returns>
    public static string GetDisplayString(Karat karat)
    {
        if (GoldKarats.Contains(karat))
            return $"{(int)karat}K ({GetFinenessMark(karat)})";

        return $"{GetFinenessMark(karat)}";
    }

    /// <summary>
    /// Returns true when <paramref name="purity"/> is a valid purity value for the given <paramref name="metalType"/>.
    /// </summary>
    public static bool IsValidFor(this Karat purity, MetalType metalType) =>
        MetalByKarat.TryGetValue(purity, out var metal) && metal == metalType;
}
