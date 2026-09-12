namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>Where the has gram rate a record was sealed at came from.</summary>
/// <remarks>
/// <para><b>It cannot be worked out afterwards.</b> The feed comes back, rows pile up, and "was
/// there a fresh quote at that moment" stops having an answer. Unwritten, it is lost.</para>
///
/// <para>An enum rather than a <c>bool</c>: a cancellation carries the original's seal and has to
/// carry its source with it — and the day a third source appears, a two-valued field starts lying
/// about every row already stored under it.</para>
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
}
