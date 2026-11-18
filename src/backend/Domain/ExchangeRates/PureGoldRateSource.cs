namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Where a has gram rate came from — the one a fiş was sealed at, or the one a drawer is counted at.
/// </summary>
/// <remarks>
/// <para><b>It cannot be worked out afterwards.</b> The feed comes back, rows pile up, and "was
/// there a fresh quote at that moment" stops having an answer. Unwritten, it is lost.</para>
///
/// <para><b>A fiş is sealed <see cref="Feed"/> or <see cref="Entered"/>, and nothing else.</b>
/// <see cref="Tenant"/> is read on the Kasa card and Varlıklarım; it is never written to a document.</para>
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
    /// The tenant's own has fiyatı, set by its owner for the day — in force on that tenant day only.
    /// </summary>
    /// <remarks>
    /// <para><b>Counts what the tenant holds, and seals no fiş.</b> Where the tenant has set one, the cash
    /// in its drawers is read at this figure rather than the feed's: the owner is saying what their
    /// stock is worth today, exactly as they declare a has çarpanı, and that does not move with every
    /// tick of the market. A fiş is another matter — a trade whose price, floor and profit have to work
    /// off the one rate the price was quoted at — so no document carries this value.</para>
    ///
    /// <para><b>It carries its date everywhere it is printed.</b> A figure that wins over the feed can
    /// go stale in a way a quote cannot, so every screen showing a rate from this source shows when it
    /// was set. Clearing the row is one action and returns the tenant to the feed.</para>
    /// </remarks>
    Tenant = 3,
}
