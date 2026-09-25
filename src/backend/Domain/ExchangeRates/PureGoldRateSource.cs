namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>Where the has gram rate a fiş was valued at came from.</summary>
/// <remarks>
/// <para><b>It cannot be worked out afterwards.</b> The feed comes back, rows pile up, and "was
/// there a fresh quote at that moment" stops having an answer. Unwritten, it is lost.</para>
///
/// <para>An enum rather than a <c>bool</c>: the day a third source appears, a two-valued field starts
/// lying about every row already stored under it.</para>
/// </remarks>
public enum PureGoldRateSource
{
    /// <summary>The feed answered, inside its freshness window.</summary>
    Feed = 1,

    /// <summary>
    /// The feed was silent and somebody at the counter typed it. Who they were is on the row's own
    /// actor fields.
    /// </summary>
    Entered = 2,

    /// <summary>
    /// The shop's own has fiyatı, set by its owner for the day — in force on that shop day only.
    /// </summary>
    /// <remarks>
    /// <para><b>Beats the feed, where <see cref="Entered"/> only fills its silence</b> — and the
    /// difference is who is speaking. A seller typing a rate on one fiş is working around an outage,
    /// and letting that overwrite a live quote would put the document's profit in the hands of whoever
    /// was at the counter. An owner setting the shop's has fiyatı is declaring policy, exactly as they
    /// declare a has çarpanı: the trade quotes its own board in the morning and works off it all day,
    /// and a shop that does this is not mistaken about the market — it is pricing against its own.</para>
    ///
    /// <para><b>It carries its date everywhere it is printed.</b> A figure that wins over the feed can
    /// go stale in a way a quote cannot, so every screen showing a rate from this source shows when it
    /// was set. Clearing the row is one action and returns the shop to the feed.</para>
    /// </remarks>
    Shop = 3,
}
