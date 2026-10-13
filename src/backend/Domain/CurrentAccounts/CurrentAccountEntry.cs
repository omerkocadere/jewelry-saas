using KuyumSmart.Domain.Compliance;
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

    /// <summary>
    /// A hand-posted collection's or payment's value in lira, for identification. <c>null</c> on every other entry: a
    /// fiş's own entry carries none — the fiş does.
    /// </summary>
    public decimal? IdentificationAmountTry { get; private set; }

    /// <summary>The seller's answer when earlier entries of the customer reached the threshold together with this one.</summary>
    public LinkedAnswer? LinkedAnswer { get; private set; }

    public int? IdentityVerificationId { get; private set; }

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

        // At the ledger's precision before anything reads it. A has figure arrives with its milligram;
        // left to the column, the entry was rounded as it was stored while the balance it had moved
        // took the unrounded figure — and the account stood a centigram off its own statement.
        var held = AtLedgerPrecision(amount);

        // A zero entry moves no balance and only adds noise to a statement — zero as the ledger holds
        // it, so 0,004 is refused with 0: stored, it was a line of 0,00 nothing could take back, the
        // entry undoing it being an entry of nothing too. A negative one means the caller is smuggling
        // direction in the sign, which is exactly what this signature prevents.
        if (held <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(amount),
                amount,
                "An entry moves the balance by a positive amount."
            );

        return new CurrentAccountEntry
        {
            CurrentAccountId = currentAccountId,
            Unit = unit,
            Amount = SignOf(entryType, direction) * held,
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
    /// A figure as the ledger holds it: two decimals, away from zero — the kuruş for money, the centigram
    /// for metal, which is what a jeweler's scale reads.
    /// </summary>
    /// <remarks>
    /// <para><b>One precision for both registers, and it is the ledger's to state</b>: an entry and the
    /// balance it moves are stored at it (<c>CurrentAccountBalanceConfiguration</c>), so the figure an
    /// account is debited with has to be the figure that is stored, not one the column rounds on its own.
    /// <see cref="Create"/> applies it to every entry; a document that has to quote the debt before it is
    /// posted — a purchase's, folded from its lines — asks the same rule.</para>
    ///
    /// <para>The same arithmetic as <c>ValuationMath.RoundMoney</c> and not the same rule: that one is
    /// money's minor unit, and this one is also what a has debt of 12,345 g is carried at.</para>
    /// </remarks>
    public static decimal AtLedgerPrecision(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>Records a hand-posted collection's or payment's identification. A fiş's own entry carries none — the fiş does.</summary>
    public void StampIdentification(IdentificationStamp stamp)
    {
        IdentificationAmountTry = stamp.AmountTry;
        LinkedAnswer = stamp.LinkedAnswer;
        IdentityVerificationId = stamp.VerificationId;
    }

    /// <summary>
    /// The entry that undoes this one: the same account, unit and amount, the other way — an
    /// <see cref="CurrentAccountEntryType.Adjustment"/> naming the same source and drawer.
    /// </summary>
    /// <param name="at">When it is taken back — the original's own stamps describe the original.</param>
    /// <param name="description">What the statement line says: the reason given, or the document's number.</param>
    /// <remarks>
    /// <para><b>An adjustment, not the original's type with the sign turned.</b> On a statement this reads
    /// as a correction, which is what it is, and the source beside it says which fiş or purchase. A sale
    /// of the opposite sign could not be written anyway: <see cref="Create"/> signs a type by what it
    /// is.</para>
    ///
    /// <para><b>The source and the drawer are the original's</b>, never the caller's to name again: an
    /// undo filed under another document would leave the first one's debt standing on the statement with
    /// nothing beside it to say it was taken back.</para>
    ///
    /// <para>Spelled here rather than at each caller for the reason <c>VaultMovement.Reverse</c> is: a
    /// flipped direction does not fail — it doubles the debt instead of cancelling it, and the balance it
    /// leaves is a perfectly valid number.</para>
    /// </remarks>
    public CurrentAccountEntry Reverse(DateTimeOffset at, int? actorId, string actorFullName, string? description) =>
        Create(
            CurrentAccountId,
            Unit,
            Math.Abs(Amount),
            CurrentAccountEntryType.Adjustment,
            new CurrentAccountEntryContext(at, actorId, actorFullName, SourceKind, SourceId, VaultId, description),
            Amount > 0 ? LedgerDirection.Credit : LedgerDirection.Debit
        );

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
