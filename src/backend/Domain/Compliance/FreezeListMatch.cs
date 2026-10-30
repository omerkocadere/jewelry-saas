namespace KuyumSmart.Domain.Compliance;

/// <summary>A tenant's card that matched an entry of the freeze list, and the owner's decision about it.</summary>
/// <remarks>
/// <para><b>Keyed by what was compared.</b> A match is the card as it read (<see cref="CardFingerprint"/>) against the
/// entry as it read (<see cref="EntrySourceNumber"/>, <see cref="EntryFingerprint"/>). The owner's "somebody else" is
/// remembered for exactly that pair: change the card's name or number, or let MASAK update the entry, and the pair is a
/// new one — asked again, and held until answered.</para>
/// <para><b>The entry is copied.</b> The list is replaced whole on every change, so the owner's screen — and an audit
/// years later — read the entry from here, as it stood when it matched.</para>
/// </remarks>
public class FreezeListMatch : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    public FreezeListMatchKind Kind { get; set; }

    public string CardFingerprint { get; set; } = string.Empty;

    public string EntryFingerprint { get; set; } = string.Empty;

    public int EntrySourceNumber { get; set; }

    public FreezeListSection EntrySection { get; set; }

    public string EntryFullName { get; set; } = string.Empty;

    public string? EntryOtherNames { get; set; }

    public string? EntryIdentityText { get; set; }

    public string? EntryNationality { get; set; }

    public string? EntryBirthDate { get; set; }

    public string? EntryBirthPlace { get; set; }

    public string? EntryMotherName { get; set; }

    public string? EntryFatherName { get; set; }

    public string? EntryOrganization { get; set; }

    public string? EntryDecision { get; set; }

    public FreezeListMatchStatus Status { get; set; }

    public DateTimeOffset FirstSeenAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public int? DecidedByUserId { get; set; }

    public string? DecidedByFullName { get; set; }

    /// <summary>Why the owner said "somebody else" (required then), or a note on a confirmation. Kept eight years.</summary>
    public string? DecisionReason { get; set; }

    /// <summary>Whether the card's transactions stop for this match.</summary>
    public bool Holds => Status is FreezeListMatchStatus.Pending or FreezeListMatchStatus.Confirmed;

    public static FreezeListMatch Open(
        int tenantId,
        int counterpartyId,
        FreezeListEntry entry,
        FreezeListMatchKind kind,
        string entryFingerprint,
        string cardFingerprint,
        DateTimeOffset at
    ) =>
        new()
        {
            TenantId = tenantId,
            CounterpartyId = counterpartyId,
            Kind = kind,
            CardFingerprint = cardFingerprint,
            EntryFingerprint = entryFingerprint,
            EntrySourceNumber = entry.SourceNumber,
            EntrySection = entry.Section,
            EntryFullName = entry.FullName,
            EntryOtherNames = entry.OtherNames,
            EntryIdentityText = entry.IdentityText,
            EntryNationality = entry.Nationality,
            EntryBirthDate = entry.BirthDate,
            EntryBirthPlace = entry.BirthPlace,
            EntryMotherName = entry.MotherName,
            EntryFatherName = entry.FatherName,
            EntryOrganization = entry.Organization,
            EntryDecision = entry.Decision,
            Status = FreezeListMatchStatus.Pending,
            FirstSeenAt = at,
        };

    /// <summary>A waiting review whose card or entry has since changed. A decided one is a record and is left alone.</summary>
    public void Supersede()
    {
        if (Status == FreezeListMatchStatus.Pending)
            Status = FreezeListMatchStatus.Superseded;
    }

    /// <summary>A superseded review whose card is again exactly as it read: waiting for the owner, and holding, as before.</summary>
    public void Reopen()
    {
        if (Status == FreezeListMatchStatus.Superseded)
            Status = FreezeListMatchStatus.Pending;
    }

    public Result Decide(
        FreezeListMatchDecision decision,
        string? reason,
        int userId,
        string userFullName,
        DateTimeOffset at
    )
    {
        if (Status == FreezeListMatchStatus.Superseded)
            return Result.Failure(ComplianceErrors.MatchSuperseded);

        if (Status != FreezeListMatchStatus.Pending)
            return Result.Failure(ComplianceErrors.MatchAlreadyDecided);

        Status =
            decision == FreezeListMatchDecision.FalsePositive
                ? FreezeListMatchStatus.FalsePositive
                : FreezeListMatchStatus.Confirmed;
        DecisionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        DecidedAt = at;
        DecidedByUserId = userId;
        DecidedByFullName = userFullName;
        return Result.Success();
    }
}
