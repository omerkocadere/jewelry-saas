namespace KuyumSmart.Domain.Compliance;

/// <summary>The owner's answer to a pending match.</summary>
public enum FreezeListMatchDecision
{
    FalsePositive = 1,
    Confirmed = 2,
}
