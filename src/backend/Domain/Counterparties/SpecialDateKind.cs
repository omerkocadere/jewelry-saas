namespace KuyumSmart.Domain.Counterparties;

/// <summary>What a recurring date on a customer card marks.</summary>
public enum SpecialDateKind
{
    Birthday = 0,
    Anniversary = 1,

    /// <summary>Anything else worth a reminder — a child's birthday, a religious holiday.</summary>
    Other = 2,
}
