using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>
/// One immutable movement on a customer's current account (cari hareket).
/// </summary>
/// <remarks>
/// <para>Entries are never edited or deleted — a mistake is corrected by posting the opposite
/// entry. That is what lets a statement be reconstructed for any date, and what makes a balance
/// something you can explain rather than merely read.</para>
///
/// <para>Signed by <see cref="CurrentAccountEntryTypeExtensions.NaturalSign"/>: positive means the
/// customer owes more. <see cref="Create"/> is the only way in, and it refuses an amount whose sign
/// contradicts its type.</para>
/// </remarks>
public sealed class CurrentAccountEntry : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CurrentAccountId { get; private set; }

    /// <summary>Money or metal — a gold debt is carried in grams, not converted to lira.</summary>
    public SettlementUnit Unit { get; private set; }

    /// <summary>Signed: positive increases what the customer owes. Never zero.</summary>
    public decimal Amount { get; private set; }

    public CurrentAccountEntryType EntryType { get; private set; }

    /// <summary>The document this movement came from, when it came from one.</summary>
    public CurrentAccountSourceKind SourceKind { get; private set; }

    public int? SourceId { get; private set; }

    /// <summary>The drawer the money or metal physically moved through, for collections and payments.</summary>
    public int? VaultId { get; private set; }

    public string? Description { get; private set; }

    /// <summary>When it happened at the counter — not when the row was written.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    public int? ActorId { get; private set; }

    /// <summary>
    /// Snapshot of who posted it. Denormalised on purpose: the statement has to keep reading
    /// correctly after the seller leaves and their user row is soft-deleted.
    /// </summary>
    public string ActorFullName { get; private set; } = string.Empty;

    private CurrentAccountEntry() { }

    /// <param name="amount">
    /// A positive magnitude — "collect 30,000", not "post −30,000". Direction never travels in the
    /// sign.
    /// </param>
    /// <param name="direction">
    /// Required for <see cref="CurrentAccountEntryType.Adjustment"/> and
    /// <see cref="CurrentAccountEntryType.OpeningBalance"/>, which go both ways. Ignored — and
    /// therefore best omitted — for every other type, whose direction is fixed by what it is.
    /// </param>
    public static CurrentAccountEntry Create(
        int currentAccountId,
        SettlementUnit unit,
        decimal amount,
        CurrentAccountEntryType entryType,
        CurrentAccountEntryContext context,
        LedgerDirection? direction = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(currentAccountId);

        // A zero entry moves no balance and only adds noise to a statement; a negative one means the
        // caller is smuggling direction in the sign, which is exactly what this signature prevents.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        return new CurrentAccountEntry
        {
            CurrentAccountId = currentAccountId,
            Unit = unit,
            Amount = SignOf(entryType, direction) * amount,
            EntryType = entryType,
            SourceKind = context.SourceKind,
            SourceId = context.SourceId,
            VaultId = context.VaultId,
            Description = context.Description,
            OccurredAt = context.OccurredAt,
            ActorId = context.ActorId,
            ActorFullName = context.ActorFullName,
        };
    }

    /// <summary>
    /// The type's own direction, falling back to <paramref name="direction"/> for the two types that
    /// have none.
    /// </summary>
    /// <remarks>
    /// A positive magnitude alone cannot say whether it is a debit or a credit, and there is no
    /// convention that guesses right for both a sale and a collection. So the type answers wherever
    /// it can, and where it cannot the caller is made to say — rather than being trusted to remember
    /// which sign the ledger uses.
    /// </remarks>
    private static int SignOf(CurrentAccountEntryType entryType, LedgerDirection? direction) =>
        entryType.NaturalSign()
        ?? (int?)direction
        ?? throw new ArgumentNullException(
            nameof(direction),
            $"A {entryType} entry goes either way — it needs an explicit direction."
        );
}
