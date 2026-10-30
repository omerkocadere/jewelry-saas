using System.Collections.Frozen;

namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>What one feed is currently saying about one instrument, and whether to believe it.</summary>
/// <param name="Provider">The feed this reading came from.</param>
/// <param name="Rate">
/// Its newest row inside the freshness window, or <see langword="null"/> when it had none.
/// </param>
/// <param name="Verdict">The judgement on that row.</param>
public sealed record ProviderReading(Provider Provider, ExchangeRate? Rate, RateVerdict Verdict)
{
    /// <summary>A feed that wrote nothing recent enough to read.</summary>
    public static ProviderReading Silent(Provider provider) => new(provider, null, RateVerdict.Missing);

    /// <summary>The reading may be priced against.</summary>
    public bool IsUsable => Verdict.IsUsable;
}

/// <summary>
/// Every feed with something to say about one instrument, and which of them the counter trades on.
/// </summary>
/// <remarks>
/// <para><b>The choice is domain, not plumbing.</b> Which feed prices a trade decides what a customer
/// is charged, so it is settled here, once, in a type that can be tested without a database — rather
/// than inside whatever method happened to need a price.</para>
///
/// <para><b>A substitute never vetoes the primary.</b> A usable primary reading is taken even when a
/// second feed disagrees with it: two sources quoting a fast-moving metal seconds apart differ
/// routinely, and letting that disagreement block a sale would close the counter during exactly the
/// volatility a tenant most needs a price for. Disagreement surfaces as each feed's own deviation, where
/// a person can weigh it.</para>
/// </remarks>
public sealed record PairSnapshot(CurrencyCode Code, IReadOnlyList<ProviderReading> Readings, Provider? Chosen)
{
    /// <summary>The feed the counter should trade on, in priority order, or none.</summary>
    /// <param name="readings">
    /// One entry per feed that <b>has data</b>. Order does not matter; priority is taken from
    /// <see cref="Provider"/>, not from the caller.
    /// </param>
    /// <param name="allowFallback">
    /// <see langword="false"/> makes the primary the only acceptable source — stricter, and the
    /// counter goes to typed prices whenever it is down.
    /// </param>
    /// <remarks>
    /// <b>The primary is always reported, every other feed only when it has data.</b> A primary that
    /// has gone quiet is an incident and has to be visible, so it is listed as
    /// <see cref="ProviderStatus.Missing"/>. A second feed that no deployment writes to is not an
    /// incident, and listing it empty forever taught everyone to ignore an empty column — which is
    /// the same column that would have to be read if one were ever added.
    /// </remarks>
    public static PairSnapshot Resolve(CurrencyCode code, IEnumerable<ProviderReading> readings, bool allowFallback)
    {
        var byProvider = readings.Where(r => r.Rate is not null).ToFrozenDictionary(r => r.Provider);

        var listed = new List<ProviderReading>(byProvider.Count + 1);
        foreach (var provider in s_byPriority)
        {
            if (byProvider.TryGetValue(provider, out var reading))
                listed.Add(reading);
            else if (provider == Primary)
                listed.Add(ProviderReading.Silent(provider));
        }

        var eligible = allowFallback ? listed : listed.Where(r => r.Provider == Primary);

        return new PairSnapshot(code, listed, eligible.FirstOrDefault(r => r.IsUsable)?.Provider);
    }

    /// <summary>No feed offered a usable reading for this instrument.</summary>
    public static PairSnapshot Unavailable(CurrencyCode code) => new(code, [ProviderReading.Silent(Primary)], null);

    /// <summary>The feed read first, and the only one used when fallback is off.</summary>
    public static Provider Primary => s_byPriority[0];

    /// <summary>The row the counter should trade on, or <see langword="null"/> when there is none.</summary>
    public ExchangeRate? ChosenRate => Readings.FirstOrDefault(r => r.Provider == Chosen)?.Rate;

    /// <summary>The primary is down and a substitute is carrying the price.</summary>
    public bool IsFallback => Chosen is not null && Chosen != Primary;

    /// <summary>This instrument has no price; the seller has to type one.</summary>
    public bool IsUnavailable => Chosen is null;

    // Enum.GetValues orders by underlying value, which is the priority order — see Provider.
    private static readonly Provider[] s_byPriority = Enum.GetValues<Provider>();
}
