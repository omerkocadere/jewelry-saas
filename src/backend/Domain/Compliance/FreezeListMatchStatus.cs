namespace KuyumSmart.Domain.Compliance;

/// <summary>Stored as int; members only appended.</summary>
public enum FreezeListMatchStatus
{
    /// <summary>Waiting for the owner. Holds the card's transactions.</summary>
    Pending = 1,

    /// <summary>The owner said it is somebody else. Holds nothing.</summary>
    FalsePositive = 2,

    /// <summary>The owner said it is the listed person. Holds the card's transactions for as long as the entry is listed.</summary>
    Confirmed = 3,

    /// <summary>
    /// What it was about no longer applies: the card changed, or no longer matches, or the entry left the list. Replaced by a
    /// newer review where there is still something to decide. Holds nothing and cannot be decided; comes back if the card
    /// is changed back.
    /// </summary>
    Superseded = 4,
}
