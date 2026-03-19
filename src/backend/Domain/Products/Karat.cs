using System.Text.Json.Serialization;

namespace KuyumSmart.Domain.Products;

/// <summary>
/// Gold karat values used in jewelry manufacturing.
/// Each karat represents a classification level; fineness is its decimal coefficient.
/// </summary>
/// <remarks>
/// [FromForm] binding works by sending the numeric value (e.g. "8" for 8K).
/// ASP.NET Core's EnumConverter resolves it via Enum.TryParse because Karat8 = 8.
/// [JsonStringEnumMemberName] only affects System.Text.Json (GET responses).
/// </remarks>
public enum Karat
{
    /// <summary>8 Karat - 333 ‰ (33.3% pure gold)</summary>
    [JsonStringEnumMemberName("8K")]
    Karat8 = 8,

    /// <summary>10 Karat - 417 ‰ (41.7% pure gold)</summary>
    [JsonStringEnumMemberName("10K")]
    Karat10 = 10,

    /// <summary>14 Karat - 585 ‰ (58.5% pure gold)</summary>
    [JsonStringEnumMemberName("14K")]
    Karat14 = 14,

    /// <summary>18 Karat - 750 ‰ (75.0% pure gold)</summary>
    [JsonStringEnumMemberName("18K")]
    Karat18 = 18,

    /// <summary>22 Karat - 916 ‰ (91.6% pure gold)</summary>
    [JsonStringEnumMemberName("22K")]
    Karat22 = 22,

    /// <summary>24 Karat - 999 ‰ (99.9% pure gold)</summary>
    [JsonStringEnumMemberName("24K")]
    Karat24 = 24,
}

/// <summary>
/// Helper class for karat-to-fineness calculations and conversions.
/// Provides millesimal fineness constants and helpers for each karat value.
/// </summary>
public static class KaratFineness
{
    // Public constants for use in LINQ expression trees — GetFineness() cannot be translated to SQL.
    public const decimal Karat8Fineness = 0.333m;
    public const decimal Karat10Fineness = 0.417m;
    public const decimal Karat14Fineness = 0.585m;
    public const decimal Karat18Fineness = 0.750m;
    public const decimal Karat22Fineness = 0.916m;
    public const decimal Karat24Fineness = 0.999m;

    /// <summary>
    /// Dictionary mapping karat values to their millesimal fineness (decimal fraction).
    /// Each value represents the proportion of pure gold in the alloy.
    /// </summary>
    private static readonly Dictionary<Karat, decimal> FinenessByKarat = new()
    {
        { Karat.Karat8, Karat8Fineness },
        { Karat.Karat10, Karat10Fineness },
        { Karat.Karat14, Karat14Fineness },
        { Karat.Karat18, Karat18Fineness },
        { Karat.Karat22, Karat22Fineness },
        { Karat.Karat24, Karat24Fineness },
    };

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
    /// Validates if a workmanship fee is valid.
    /// The fee must be in the range [0, 100).
    /// </summary>
    /// <param name="fee">Workmanship fee (e.g., 15.001)</param>
    /// <returns>True if the fee is valid</returns>
    public static bool IsValidWorkmanshipFee(decimal fee)
    {
        return fee >= 0m && fee < 100m;
    }

    /// <summary>
    /// Gets all available karat values.
    /// </summary>
    public static IEnumerable<Karat> GetAllKarats()
    {
        return FinenessByKarat.Keys.OrderBy(k => (int)k);
    }

    /// <summary>
    /// Gets a display string for a karat value (e.g., "14K (585)").
    /// </summary>
    /// <param name="karat">The karat value</param>
    /// <returns>Formatted display string</returns>
    public static string GetDisplayString(Karat karat)
    {
        return $"{(int)karat}K ({GetFinenessMark(karat)})";
    }
}
