using System.Collections.Frozen;

namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Turns a stored feed price into the per-gram (or per-unit) figure every reader of it expects.
/// </summary>
/// <remarks>
/// <para><b>Four symbols arrive priced per kilogram.</b> The provider publishes has altın in euro, silver
/// in dollars and the bar in dollars and euro only at kilo scale — <c>DS_EURPURE</c>, <c>GUMUSUSD</c>,
/// <c>USDKG</c>, <c>EURKG</c> — and no gram quote exists for any of them (see
/// <c>docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md</c> § Kilo → gram). Read as a gram rate, one of them
/// values a euro fiş's has at a thousand times its worth, and still looks like a price.</para>
///
/// <para><b>The application divides, not the writer.</b> The contract once asked the SQL job that fills
/// the table to divide on the way in; measured on dev and prod (2026-09-23), it never had — every row of
/// all four since the day they started arriving is at kilo scale. The table therefore holds what the
/// provider published, and this is the one place that knows which of those numbers is a kilo. Keyed on
/// the provider's own symbol rather than on <see cref="CurrencyCode"/>, because the scale belongs to the
/// symbol: <c>DS_HAUGTRY</c> sits under the same <c>DS_</c> prefix and is not scaled at all.</para>
///
/// <para>A symbol the table left <c>null</c> — rows written before the column existed, and the demo seed —
/// is read as it stands: nothing says it is a kilo, and guessing from the magnitude is exactly the
/// arithmetic the contract refuses.</para>
/// </remarks>
public static class FeedUnits
{
    /// <summary>Grams in a kilogram — the whole of the conversion.</summary>
    private const decimal GramsPerKilo = 1000m;

    private static readonly FrozenSet<string> PerKiloSymbols = new[] { "DS_EURPURE", "GUMUSUSD", "USDKG", "EURKG" }
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when <paramref name="sourceSymbol"/> is published per kilogram.</summary>
    public static bool IsPerKilo(string? sourceSymbol) =>
        sourceSymbol is not null && PerKiloSymbols.Contains(sourceSymbol);

    /// <summary><paramref name="price"/> as read off <paramref name="sourceSymbol"/>, per gram.</summary>
    public static decimal PerGram(string? sourceSymbol, decimal price) =>
        IsPerKilo(sourceSymbol) ? price / GramsPerKilo : price;
}
