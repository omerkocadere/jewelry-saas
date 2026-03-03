using System.Text.Json.Serialization;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// Gold karat values used in jewelry manufacturing.
/// Each karat represents a specific level of gold purity (fineness).
/// </summary>
/// <remarks>
/// [FromForm] binding works by sending the numeric value (e.g. "8" for 8K).
/// ASP.NET Core's EnumConverter resolves it via Enum.TryParse because Karat8 = 8.
/// [JsonStringEnumMemberName] only affects System.Text.Json (GET responses).
/// </remarks>
public enum Karat
{
    /// <summary>8 Karat - 333 milyem (33.3% pure gold)</summary>
    [JsonStringEnumMemberName("8K")]
    Karat8 = 8,

    /// <summary>10 Karat - 417 milyem (41.7% pure gold)</summary>
    [JsonStringEnumMemberName("10K")]
    Karat10 = 10,

    /// <summary>14 Karat - 585 milyem (58.5% pure gold)</summary>
    [JsonStringEnumMemberName("14K")]
    Karat14 = 14,

    /// <summary>18 Karat - 750 milyem (75.0% pure gold)</summary>
    [JsonStringEnumMemberName("18K")]
    Karat18 = 18,

    /// <summary>22 Karat - 916 milyem (91.6% pure gold)</summary>
    [JsonStringEnumMemberName("22K")]
    Karat22 = 22,

    /// <summary>24 Karat - 999 milyem (99.9% pure gold)</summary>
    [JsonStringEnumMemberName("24K")]
    Karat24 = 24,
}

/// <summary>
/// Helper class for karat purity calculations and conversions.
/// Provides gold fineness (milyem) multipliers for each karat value.
/// </summary>
public static class KaratPurity
{
    /// <summary>
    /// Dictionary mapping karat values to their gold fineness multipliers (milyem as decimal).
    /// These multipliers represent the proportion of pure gold in the alloy.
    /// </summary>
    private static readonly Dictionary<Karat, decimal> Multipliers = new()
    {
        { Karat.Karat8, 0.333m }, // 333 milyem
        { Karat.Karat10, 0.417m }, // 417 milyem
        { Karat.Karat14, 0.585m }, // 585 milyem
        { Karat.Karat18, 0.750m }, // 750 milyem
        { Karat.Karat22, 0.916m }, // 916 milyem
        { Karat.Karat24, 0.999m }, // 999 milyem (pure gold)
    };

    /// <summary>
    /// Gets the gold fineness multiplier for the specified karat value.
    /// </summary>
    /// <param name="karat">The karat value</param>
    /// <returns>Decimal multiplier (e.g., 0.585 for 14K)</returns>
    /// <exception cref="ArgumentException">Thrown when karat value is not defined</exception>
    public static decimal GetMultiplier(Karat karat)
    {
        if (!Multipliers.TryGetValue(karat, out var multiplier))
        {
            throw new ArgumentException($"Unknown karat value: {karat}", nameof(karat));
        }

        return multiplier;
    }

    /// <summary>
    /// Gets the gold fineness in parts per thousand (milyem).
    /// </summary>
    /// <param name="karat">The karat value</param>
    /// <returns>Fineness in milyem (e.g., 585 for 14K)</returns>
    public static int GetMilyem(Karat karat)
    {
        return (int)(GetMultiplier(karat) * 1000);
    }

    /// <summary>
    /// Validates if a cost (milyem as decimal) is valid for the given karat.
    /// The cost must be greater than or equal to the karat's minimum fineness.
    /// </summary>
    /// <param name="karat">The karat value</param>
    /// <param name="cost">The cost (milyem as decimal, e.g., 0.585)</param>
    /// <returns>True if cost is valid for the karat</returns>
    public static bool IsValidCostForKarat(Karat karat, decimal cost)
    {
        var minCost = GetMultiplier(karat);
        return cost >= minCost && cost <= 1.000m;
    }

    /// <summary>
    /// Gets all available karat values.
    /// </summary>
    public static IEnumerable<Karat> GetAllKarats()
    {
        return Multipliers.Keys.OrderBy(k => (int)k);
    }

    /// <summary>
    /// Gets a display string for a karat value (e.g., "14K (585)").
    /// </summary>
    /// <param name="karat">The karat value</param>
    /// <returns>Formatted display string</returns>
    public static string GetDisplayString(Karat karat)
    {
        return $"{(int)karat}K ({GetMilyem(karat)})";
    }
}
