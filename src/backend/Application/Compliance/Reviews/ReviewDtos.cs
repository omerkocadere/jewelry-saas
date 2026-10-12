using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Reviews;

/// <summary>A row of the owner's review list.</summary>
public sealed record FreezeListMatchListItemDto(
    int Id,
    int CounterpartyId,
    string CounterpartyName,
    FreezeListMatchKind Kind,
    FreezeListSection EntrySection,
    FreezeListMatchStatus Status,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset? DecidedAt
);

/// <summary>One review: the shop's card beside the list's entry, the decision, and what a confirmed match obliges.</summary>
public sealed record FreezeListMatchDto(
    int Id,
    FreezeListMatchKind Kind,
    FreezeListMatchStatus Status,
    DateTimeOffset FirstSeenAt,
    MatchedCardDto Card,
    FreezeListEntryDto Entry,
    MatchDecisionDto? Decision,
    MatchDutiesDto? Duties
);

public sealed record MatchedCardDto(
    int Id,
    string FullName,
    CounterpartyType Type,
    string? NationalId,
    string? TaxNumber,
    string? City,
    bool HasOpenBalance
);

/// <summary>The entry as it read when it matched — or, on the platform screen, as the list holds it now.</summary>
public sealed record FreezeListEntryDto(
    int SourceNumber,
    FreezeListSection Section,
    string FullName,
    string? OtherNames,
    string? IdentityText,
    string? Nationality,
    string? BirthDate,
    string? BirthPlace,
    string? MotherName,
    string? FatherName,
    string? Organization,
    string? Decision
);

public sealed record MatchDecisionDto(string DecidedByFullName, DateTimeOffset DecidedAt, string? Reason);

/// <summary>What the owner must do about a confirmed match. The platform does none of it — MASAK has no API.</summary>
/// <param name="ReportImmediately">A UN Security Council entry: report "ivedilikle" (MASAK Genel Tebliği 34 md. 5).</param>
/// <param name="ReportBy">Otherwise the last day for the ŞİB, ten working days from the match (Tedbirler md. 28/2),
/// weekends skipped, public holidays not — so never later than the law's.</param>
/// <param name="ReportClaimsWithin30Days">The card has an open balance: a claim or debt to report within 30 days of the
/// Gazette (6415 md. 12/3).</param>
/// <param name="CashPaymentsForbidden">Any payment to them only to their own bank account (6415 md. 13/5).</param>
public sealed record MatchDutiesDto(
    bool ReportImmediately,
    DateOnly? ReportBy,
    bool ReportClaimsWithin30Days,
    bool CashPaymentsForbidden
);

/// <summary>How the shop's copy of the list stands — for the owner's page; no list content.</summary>
public sealed record FreezeListStateDto(DateTimeOffset? LastConfirmedAt, bool Unavailable);
