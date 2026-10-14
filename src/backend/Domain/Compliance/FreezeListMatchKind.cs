namespace KuyumSmart.Domain.Compliance;

/// <summary>What matched. Stored as int; members only appended.</summary>
public enum FreezeListMatchKind
{
    /// <summary>The card's TCKN or VKN appears in the entry's identity text.</summary>
    Number = 1,

    /// <summary>The card's name equals the name (or another name) of an entry with no distinguishing information.</summary>
    Name = 2,
}
