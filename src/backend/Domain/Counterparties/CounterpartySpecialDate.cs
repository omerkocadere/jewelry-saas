namespace KuyumSmart.Domain.Counterparties;

/// <summary>A recurring date worth reminding the tenant about.</summary>
/// <remarks>
/// <para>Not a column on <see cref="Counterparty"/>: a customer has more than one — their own birthday,
/// a wedding anniversary, a child's birthday — and each is its own reason for someone to walk in and
/// buy gold.</para>
///
/// <para><see cref="Month"/> and <see cref="Day"/> are persisted computed columns over
/// <see cref="Date"/>, indexed together. That is what lets the reminder query match
/// <see cref="SpecialDateWindow.Occurrences"/> directly instead of doing date arithmetic per row —
/// and it is why the window is expressed as month/day pairs in the first place.
/// EF writes neither; the database derives both.</para>
/// </remarks>
public class CounterpartySpecialDate : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    public SpecialDateKind Kind { get; set; }

    /// <summary>The full date. The year matters for "turning 40", the month and day for the reminder.</summary>
    public DateOnly Date { get; set; }

    /// <summary>Computed by the database from <see cref="Date"/>. Never assigned in code.</summary>
    /// <remarks><c>init</c>, not a private setter: EF materialises it, and nothing in the codebase writes it.</remarks>
    public int Month { get; init; }

    /// <inheritdoc cref="Month"/>
    public int Day { get; init; }

    /// <summary>Whose date it is, when it is not the customer's own — "eşinin doğum günü".</summary>
    public string? Label { get; set; }

    public virtual Counterparty? Counterparty { get; set; }

    /// <summary>This date as the recurring pair the reminder window works in.</summary>
    public MonthDay AsMonthDay() => new(Date.Month, Date.Day);
}
