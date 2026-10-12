namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>What a card is screened by: its name and its numbers — and a fingerprint that changes when either does.</summary>
public sealed record CardIdentity(string FullName, string? NationalId, string? TaxNumber)
{
    public string NameKey { get; } = NameKeys.Of(FullName);

    public IReadOnlySet<string> Numbers { get; } = IdentityNumbers.OfCard(NationalId, TaxNumber);

    /// <summary>The card as it read when screened. An owner's "somebody else" is remembered for this fingerprint only.</summary>
    public string Fingerprint =>
        FreezeListContent.Sha256Hex($"{NameKey}|{string.Join(',', Numbers.Order(StringComparer.Ordinal))}");
}
