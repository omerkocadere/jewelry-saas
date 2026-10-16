using System.Globalization;
using System.Text.Json;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Places;

/// <summary>A province and its districts, spelled as the web shop and the carrier spell them.</summary>
public sealed record TurkeyCity(string City, IReadOnlyList<string> Districts);

/// <summary>
/// Turkey's 81 provinces and 973 districts — the list an address is checked against, so "Avcılar" cannot be filed under
/// Ankara.
/// </summary>
/// <remarks>
/// <para>Read once from the embedded <c>turkey-places.json</c>: ikas's own list (<c>listCity</c>/<c>listDistrict</c>,
/// 2026-10-15), the one every web order is already written in. Kept in the build rather than asked of ikas, so checking
/// an address never depends on the web shop answering.</para>
/// <para>Names are compared folded (<see cref="OrderSearchText.Compact"/>): "istanbul", "İSTANBUL" and "Istanbul" are one
/// province, and the answer always carries the list's own spelling.</para>
/// </remarks>
public static class TurkeyPlaces
{
    private static readonly CompareInfo Turkish = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

    private static readonly Lazy<Catalogue> Data = new(Load);

    /// <summary>Every province, alphabetically as Turkish sorts them, each with its districts likewise.</summary>
    public static IReadOnlyList<TurkeyCity> Cities => Data.Value.Cities;

    /// <summary>The province by any spelling, in the list's own.</summary>
    public static string? FindCity(string? name) =>
        name is null ? null : Data.Value.CityByKey.GetValueOrDefault(OrderSearchText.Compact(name));

    /// <summary>The district of that province by any spelling, in the list's own — null if the province has none by that name.</summary>
    public static string? FindDistrict(string? city, string? district)
    {
        if (FindCity(city) is not { } canonical || district is null)
            return null;
        return Data.Value.DistrictsByCity[canonical].GetValueOrDefault(OrderSearchText.Compact(district));
    }

    /// <summary>Every province that has a district by this name — one for "Avcılar", many for "Merkez".</summary>
    public static IReadOnlyList<string> CitiesWithDistrict(string district) =>
        Data.Value.CitiesByDistrictKey.GetValueOrDefault(OrderSearchText.Compact(district)) ?? [];

    private static Catalogue Load()
    {
        var assembly = typeof(TurkeyPlaces).Assembly;
        using var stream =
            assembly.GetManifestResourceStream("KuyumSmart.Application.OrderTracking.turkey-places.json")
            ?? throw new InvalidOperationException(
                "The embedded list of Turkey's provinces is missing from the build."
            );

        var rows =
            JsonSerializer.Deserialize<List<PlaceRow>>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("The embedded list of Turkey's provinces could not be read.");

        var comparer = Comparer<string>.Create((a, b) => Turkish.Compare(a, b, CompareOptions.IgnoreCase));
        var cities = rows.Select(r => new TurkeyCity(r.City, [.. r.Districts.Order(comparer)]))
            .OrderBy(c => c.City, comparer)
            .ToList();

        return new Catalogue(
            cities,
            cities.ToDictionary(c => OrderSearchText.Compact(c.City), c => c.City),
            cities.ToDictionary(c => c.City, c => c.Districts.ToDictionary(OrderSearchText.Compact, d => d)),
            cities
                .SelectMany(c => c.Districts.Select(d => (Key: OrderSearchText.Compact(d), c.City)))
                .GroupBy(x => x.Key)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(x => x.City)])
        );
    }

    private sealed record PlaceRow(string City, List<string> Districts);

    private sealed record Catalogue(
        IReadOnlyList<TurkeyCity> Cities,
        Dictionary<string, string> CityByKey,
        Dictionary<string, Dictionary<string, string>> DistrictsByCity,
        Dictionary<string, IReadOnlyList<string>> CitiesByDistrictKey
    );
}
