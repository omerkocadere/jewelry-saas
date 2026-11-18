using KuyumSmart.Application.CounterpartyTags.Common;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Counterparties.Common;

/// <summary>One row of the customer list.</summary>
/// <param name="Balances">
/// Only the non-zero ones. A settled customer shows no chips rather than a row of zeros — the list
/// is scanned for who owes what.
/// </param>
/// <param name="LastMovementAt">
/// When the account last moved. On a phone this is the column that answers "is this a live customer
/// or a name from three years ago" without opening the card.
/// </param>
public sealed record CounterpartyListItemDto(
    int Id,
    string FullName,
    CounterpartyType Type,
    CounterpartyRole Role,
    string? PhoneNumber,
    string? City,
    bool MarketingConsent,
    IReadOnlyList<CounterpartyTagChipDto> Tags,
    IReadOnlyList<CurrentAccountBalanceDto> Balances,
    DateTimeOffset? LastMovementAt
);

/// <summary>The customer card itself — everything the edit form reads and writes.</summary>
public sealed record CounterpartyDto(
    int Id,
    string FullName,
    CounterpartyType Type,
    CounterpartyRole Role,
    string? PhoneNumber,
    string? Email,
    string? NationalId,
    string? TaxNumber,
    string? TaxOffice,
    string? Address,
    string? City,
    string? Notes,
    bool MarketingConsent,
    DateTimeOffset? MarketingConsentAt,
    decimal? CreditLimit,
    SettlementUnit? CreditLimitUnit,
    IReadOnlyList<CounterpartyTagChipDto> Tags,
    IReadOnlyList<CounterpartySpecialDateDto> SpecialDates,
    IReadOnlyList<CounterpartyMeasurementDto> Measurements
);

/// <summary>A recurring date on a customer card, with the countdown the reminder badge shows.</summary>
/// <param name="DaysUntil">
/// Computed server-side from the same window the reminder list uses, so a card and the home-screen
/// card can never disagree about how far away a birthday is.
/// </param>
public sealed record CounterpartySpecialDateDto(
    int Id,
    SpecialDateKind Kind,
    DateOnly Date,
    string? Label,
    int DaysUntil
);

/// <summary>A measurement kept on a customer card — ring size, bracelet length.</summary>
public sealed record CounterpartyMeasurementDto(
    int Id,
    CategoryMeasurementType MeasurementType,
    decimal Value,
    string? Note
);

/// <summary>One recorded conversation.</summary>
/// <param name="AuthorFullName">
/// Resolved after paging against a user query that ignores the soft-delete filter — a note whose
/// author has left the tenant still has to say who wrote it.
/// </param>
public sealed record CounterpartyNoteDto(
    int Id,
    CounterpartyNoteKind Kind,
    string Body,
    DateTimeOffset CreatedAt,
    int? CreatedBy,
    string? AuthorFullName,
    bool AuthorIsDeleted
);

/// <summary>A customer as the POS autocomplete needs them: enough to pick the right one, nothing more.</summary>
/// <param name="Balances">
/// Every open balance, each in its own unit, shown beside the name. A seller choosing a customer
/// mid-sale needs to see that they already owe 40,000 — or $1,500 — <i>before</i> the goods leave
/// the counter, not after. This was a lira-only column once, and a USD-preferring tenant's dollar
/// debts were simply invisible in the search list.
/// </param>
public sealed record CounterpartyOptionDto(
    int Id,
    string FullName,
    CounterpartyRole Role,
    string? PhoneNumber,
    IReadOnlyList<CurrentAccountBalanceDto> Balances
);

/// <summary>
/// The 360 view — what this customer has been worth, and where they stand.
/// </summary>
/// <param name="HasBought">
/// The has of the goods that went out to this customer — has altın off gold fişler, has gümüş off
/// silver ones — as those fişler valued them, which is the has their profit was worked out from. The
/// figure a jeweler actually thinks in: lira totals across three years of gold prices do not compare,
/// has does. Empty when they never bought metal goods.
/// <para>An entry's amount is <c>null</c> when any line behind it could not be valued. The whole list
/// is empty for a reader who may not see earnings: the endpoint is open to the counter, and a piece's
/// has gives away its işçilik.</para>
/// </param>
/// <param name="Currency">
/// The money <paramref name="TotalPurchases"/> is in — the tenant's preferred currency, which the
/// sum was also filtered by. Named on the DTO so the label and the figure cannot disagree.
/// </param>
/// <param name="DocumentCount">Completed fişler. A cancelled one is not trade and is not counted.</param>
public sealed record Counterparty360Dto(
    int CounterpartyId,
    string FullName,
    DisplayCurrency Currency,
    decimal TotalPurchases,
    IReadOnlyList<FineTotalDto> HasBought,
    int DocumentCount,
    DateTimeOffset? LastPurchaseAt,
    IReadOnlyList<CurrentAccountBalanceDto> Balances,
    IReadOnlyList<CounterpartySpecialDateDto> UpcomingDates
);

/// <summary>An upcoming birthday or anniversary, as the home-screen reminder card shows it.</summary>
public sealed record UpcomingSpecialDateDto(
    int CounterpartyId,
    string CounterpartyFullName,
    string? PhoneNumber,
    SpecialDateKind Kind,
    DateOnly Date,
    string? Label,
    int DaysUntil
);
