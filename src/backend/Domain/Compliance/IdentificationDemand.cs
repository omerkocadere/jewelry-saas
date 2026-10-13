namespace KuyumSmart.Domain.Compliance;

public enum IdentifiedSource
{
    Fis = 1,
    CurrentAccountEntry = 2,
}

public enum IdentificationReason
{
    /// <summary>The transaction alone reaches the threshold.</summary>
    Amount = 1,

    /// <summary>It reaches it with earlier ones the seller said are linked.</summary>
    Linked = 2,
}

/// <summary>An earlier transaction of the customer counted toward the threshold. No name, no number but the fiş's.</summary>
public sealed record LinkedTransaction(
    IdentifiedSource Source,
    int Id,
    string? Number,
    DateTimeOffset OccurredAt,
    decimal AmountTry
);

/// <summary>What the counter is told when a transaction needs identification, or the linked-transaction question.</summary>
public sealed record IdentificationDemand(
    decimal ThresholdTry,
    decimal AmountTry,
    IdentificationReason Reason,
    IReadOnlyList<LinkedTransaction> Linked
);
