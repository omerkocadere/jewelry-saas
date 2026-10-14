namespace KuyumSmart.Domain.Compliance;

/// <summary>Which part of MASAK's freeze list an entry sits in — the law it was frozen under.</summary>
/// <remarks>Stored as its int value; members are only ever appended.</remarks>
public enum FreezeListSection
{
    /// <summary>A — UN Security Council decisions (6415 md. 5). A match is reported "ivedilikle".</summary>
    UnSecurityCouncil = 1,

    /// <summary>B — a foreign country's request (6415 md. 6).</summary>
    ForeignRequest = 2,

    /// <summary>C — a domestic freeze (6415 md. 7).</summary>
    Domestic = 3,

    /// <summary>D — financing weapons of mass destruction (7262 md. 3/A–3/B).</summary>
    WeaponsOfMassDestruction = 4,
}
