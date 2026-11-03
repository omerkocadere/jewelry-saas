using System.Text.RegularExpressions;
using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>An order as the matching rules read it: only what a parcel is compared against, so the rules need no database.</summary>
/// <param name="OrderedOn">The tenant's calendar day the order was placed — the caller works it out, as DHL's ship day is a tenant day too.</param>
/// <param name="ExpectedDoorAmount">What the carrier is to collect at the door (<see cref="TrackedOrder.ExpectedDoorAmount"/>); null when the order does not say.</param>
/// <param name="Total">Lines plus shipping fee.</param>
/// <param name="HoldsParcel">The order already holds a parcel of DHL's export.</param>
public sealed record MatchCandidate(
    int OrderId,
    int Number,
    OrderChannel Channel,
    TrackedOrderStatus Status,
    DateOnly OrderedOn,
    string CustomerName,
    string City,
    OrderPaymentMethod? PaymentMethod,
    decimal? ExpectedDoorAmount,
    decimal Total,
    string? TrackingNumber,
    bool HoldsParcel
)
{
    public static MatchCandidate Of(TrackedOrder order, DateOnly orderedOn) =>
        new(
            order.Id,
            order.Number,
            order.Channel,
            order.Status,
            orderedOn,
            order.CustomerName,
            order.City,
            order.PaymentMethod,
            order.ExpectedDoorAmount(),
            order.Total,
            order.TrackingNumber,
            order.HoldsDhlParcel
        );
}

/// <summary>How the name on DHL's parcel reads against an order's customer.</summary>
public enum NameAgreement
{
    /// <summary>The same words, in any order.</summary>
    Same = 1,

    /// <summary>One name's words are among the other's, at least two shared: "Zeynep Arslan" and "Zeynep Arslan Demir".</summary>
    Partial = 2,

    /// <summary>The same number of words, each within one letter of its counterpart.</summary>
    Near = 3,

    Different = 4,
}

/// <summary>An order, or the several of one customer sent in one box, offered for a parcel, with what agrees.</summary>
/// <param name="OrdersAmount">What the offered orders expect at the door, summed (an order that does not say counts its total).</param>
public sealed record DhlSuggestion(
    IReadOnlyList<MatchCandidate> Orders,
    NameAgreement Name,
    bool CityAgrees,
    bool AmountAgrees,
    decimal OrdersAmount
);

/// <summary>
/// The rules that tie a DHL parcel to an order by itself and rank the orders to offer when none fits — pure, so what ties
/// a parcel is read and tested without a database (the spec's "Tying a parcel to its order").
/// </summary>
public static partial class DhlMatching
{
    private const int SameNameScore = 6;
    private const int PartialNameScore = 4;
    private const int NearNameScore = 3;
    private const int CityScore = 2;
    private const int AmountScore = 2;

    [GeneratedRegex(@"^IK-\d+-(\d+)-\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex IkasReference();

    /// <summary>A name's words folded and sorted, so "İLKNUR ŞAHİN" and "şahin ilknur" are one key.</summary>
    public static string NameKey(string name) => string.Join(' ', WordsOf(name));

    /// <summary>The ikas order number inside an ikas parcel's reference (<c>IK-680901-2822-1</c> → 2822); null for any other reference.</summary>
    public static int? IkasOrderNumberOf(string? reference) =>
        reference is not null
        && IkasReference().Match(reference.Trim()) is { Success: true } match
        && int.TryParse(match.Groups[1].Value, out var number)
            ? number
            : null;

    /// <summary>The panel's province for a city as DHL spells it (<c>AFYON</c> → Afyonkarahisar); null when it names none.</summary>
    public static string? ProvinceOf(string city) => TurkeyPlaces.FindCity(city);

    /// <summary>
    /// Whether an order may be tied to a parcel shipped on the given day without a person: a WhatsApp order still open,
    /// holding no parcel and no tracking number, placed on or before the ship day and at most <paramref name="windowDays"/> before it.
    /// </summary>
    public static bool MayTieAutomatically(MatchCandidate c, DateOnly shippedOn, int windowDays) =>
        c is
        {
            Channel: OrderChannel.WhatsApp,
            Status: TrackedOrderStatus.Open,
            HoldsParcel: false,
            TrackingNumber: null,
        }
        && c.OrderedOn <= shippedOn
        && c.OrderedOn >= shippedOn.AddDays(-windowDays);

    /// <summary>
    /// The order's id when exactly one order may be tied and agrees on name (the same words), province and door amount;
    /// null when none or several do. An order that expects no amount never equals DHL's.
    /// </summary>
    public static int? AutoMatch(DhlParcelData parcel, IReadOnlyList<MatchCandidate> candidates, int windowDays)
    {
        var nameKey = NameKey(parcel.RecipientName);
        var province = ProvinceOf(parcel.City);

        var fits = candidates
            .Where(c =>
                MayTieAutomatically(c, parcel.ShippedOn, windowDays)
                && NameKey(c.CustomerName) == nameKey
                && province is not null
                && ProvinceOf(c.City) == province
                && c.ExpectedDoorAmount == parcel.DoorAmount
            )
            .Take(2)
            .ToList();

        return fits.Count == 1 ? fits[0].OrderId : null;
    }

    /// <summary>
    /// The best <paramref name="take"/> offers for a parcel no rule tied: each order without a parcel, not cancelled and
    /// placed on or before the ship day (no window) that agrees on a name, or on city and amount together; and every pair of
    /// one customer's such orders whose amounts add up to DHL's. Highest score first, then the newest order.
    /// </summary>
    public static IReadOnlyList<DhlSuggestion> Suggest(DhlParcelData parcel, IReadOnlyList<MatchCandidate> candidates, int take)
    {
        var parcelKey = NameKey(parcel.RecipientName);
        var province = ProvinceOf(parcel.City);
        var offerable = candidates
            .Where(c => !c.HoldsParcel && c.Status != TrackedOrderStatus.Cancelled && c.OrderedOn <= parcel.ShippedOn)
            .ToList();

        var offers = new List<(DhlSuggestion Suggestion, int Score)>();

        foreach (var c in offerable)
        {
            var name = AgreementOf(parcelKey, NameKey(c.CustomerName));
            var city = CityAgrees(province, c);
            var amount = AmountOf(c) == parcel.DoorAmount;
            if (name == NameAgreement.Different && !(city && amount))
                continue;

            offers.Add((new DhlSuggestion([c], name, city, amount, AmountOf(c)), Score(name, city, amount)));
        }

        // Only pairs: a customer's two orders in one box is the case seen; larger sets multiply the guesses.
        if (parcel.DoorAmount > 0)
        {
            foreach (var customer in offerable.GroupBy(c => NameKey(c.CustomerName)))
            {
                var orders = customer.OrderBy(c => c.OrderedOn).ThenBy(c => c.Number).ToList();
                var name = AgreementOf(parcelKey, customer.Key);
                for (var i = 0; i < orders.Count; i++)
                for (var j = i + 1; j < orders.Count; j++)
                {
                    if (AmountOf(orders[i]) + AmountOf(orders[j]) != parcel.DoorAmount)
                        continue;

                    var city = CityAgrees(province, orders[i]) && CityAgrees(province, orders[j]);
                    if (name == NameAgreement.Different && !city)
                        continue;

                    offers.Add(
                        (
                            new DhlSuggestion([orders[i], orders[j]], name, city, true, parcel.DoorAmount),
                            Score(name, city, true)
                        )
                    );
                }
            }
        }

        return offers
            .OrderByDescending(o => o.Score)
            .ThenByDescending(o => o.Suggestion.Orders.Max(c => c.OrderedOn))
            .ThenByDescending(o => o.Suggestion.Orders.Max(c => c.Number))
            .Take(take)
            .Select(o => o.Suggestion)
            .ToList();
    }

    private static decimal AmountOf(MatchCandidate c) => c.ExpectedDoorAmount ?? c.Total;

    private static bool CityAgrees(string? parcelProvince, MatchCandidate c) =>
        parcelProvince is not null && ProvinceOf(c.City) == parcelProvince;

    private static int Score(NameAgreement name, bool city, bool amount) =>
        (name switch
        {
            NameAgreement.Same => SameNameScore,
            NameAgreement.Partial => PartialNameScore,
            NameAgreement.Near => NearNameScore,
            _ => 0,
        })
        + (city ? CityScore : 0)
        + (amount ? AmountScore : 0);

    private static NameAgreement AgreementOf(string parcelKey, string orderKey)
    {
        if (parcelKey == orderKey)
            return NameAgreement.Same;

        var parcelWords = parcelKey.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var orderWords = orderKey.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parcelWords.Length == 0 || orderWords.Length == 0)
            return NameAgreement.Different;

        var shared = parcelWords.Intersect(orderWords, StringComparer.Ordinal).Count();
        var (fewer, more) = parcelWords.Length <= orderWords.Length ? (parcelWords, orderWords) : (orderWords, parcelWords);
        if (shared >= 2 && shared == fewer.Length && fewer.Length < more.Length)
            return NameAgreement.Partial;

        // Both keys are sorted, so words pair up in order; a misspelt first letter can reorder them, and that
        // is a miss, not a guess worth offering.
        if (parcelWords.Length == orderWords.Length && parcelWords.Zip(orderWords).All(p => WithinOneEdit(p.First, p.Second)))
            return NameAgreement.Near;

        return NameAgreement.Different;
    }

    private static string[] WordsOf(string name)
    {
        var folded = name.FoldDiacritics();
        var words = new List<string>();
        var start = -1;
        for (var i = 0; i <= folded.Length; i++)
        {
            var isLetter = i < folded.Length && char.IsLetter(folded[i]);
            if (isLetter && start < 0)
                start = i;
            else if (!isLetter && start >= 0)
            {
                words.Add(folded[start..i]);
                start = -1;
            }
        }

        words.Sort(StringComparer.Ordinal);
        return [.. words];
    }

    /// <summary>Whether two words differ by at most one inserted, dropped or changed letter.</summary>
    private static bool WithinOneEdit(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1)
            return false;

        var i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i])
            i++;
        if (i == a.Length || i == b.Length)
            return true;

        var rest = (a.Length, b.Length) switch
        {
            var (x, y) when x == y => string.CompareOrdinal(a, i + 1, b, i + 1, x) == 0,
            var (x, y) when x > y => string.CompareOrdinal(a, i + 1, b, i, y - i) == 0,
            _ => string.CompareOrdinal(a, i, b, i + 1, a.Length - i) == 0,
        };
        return rest;
    }
}
