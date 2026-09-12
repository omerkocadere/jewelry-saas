namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>Whether a provider's newest reading may be used to price anything.</summary>
/// <remarks>
/// Domain, not a DTO field: "is this rate usable" is the rule the counter trades on, and it is
/// decided the same way whether the answer ends up on a dashboard, in a product price, or in a
/// ledger entry. It reached the API as part of the status contract, which is why it used to live in
/// that DTO file — the wire shape is unchanged by moving it here.
/// </remarks>
public enum ProviderStatus
{
    /// <summary>Positive prices, and either within tolerance or with nothing to compare against.</summary>
    Valid,

    /// <summary>A price that cannot be trusted: a zeroed leg, or too far from its own recent median.</summary>
    Anomalous,

    /// <summary>Nothing recent enough to read. The provider is silent, not wrong.</summary>
    Missing,
}
