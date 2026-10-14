namespace KuyumSmart.Domain.Compliance;

/// <summary>The seller's answer to "are these transactions linked?" (MASAK SSS 44). Stored as int; only appended.</summary>
public enum LinkedAnswer
{
    Linked = 1,
    NotLinked = 2,
}
