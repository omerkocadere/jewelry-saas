namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// A feed that writes prices into the <c>ExchangeRates</c> table.
/// </summary>
/// <remarks>
/// <para><b>Value order is priority order.</b> The lowest value is the primary feed; anything above
/// it is a substitute, taken only when the ones before it have nothing usable. Nothing else in the
/// codebase ranks providers, so adding a feed means adding a member with the right value and nothing
/// more.</para>
///
/// <para><b>Only the primary is named.</b> Harem is a real source we read and can talk about. The
/// second slot deliberately is not: whether anything writes into it at all is a deployment fact, not
/// a fact about this application, and naming a vendor here spread that assumption into a DTO field,
/// a dashboard column and a product-row label — each asserting a provider that may never send a row.</para>
///
/// <para>Stored as its numeric value, so these names are free to change and the numbers are not.</para>
/// </remarks>
public enum Provider
{
    /// <summary>Harem Altın — the primary feed.</summary>
    Harem = 1,

    /// <summary>
    /// A second feed, if the deployment has one. Absent from a reading list rather than reported
    /// empty when nothing writes to it.
    /// </summary>
    Secondary = 2,
}
