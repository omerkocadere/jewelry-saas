using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// One immutable line in a drawer's history (kasa hareketi).
/// </summary>
/// <remarks>
/// <para>Movements are never edited or deleted — a mistake is corrected by recording the opposite
/// movement. That is what lets a drawer's contents be reconstructed for any moment, and what makes a
/// morning count something you can explain rather than merely disagree with.</para>
///
/// <para><b>A line of a transaction.</b> Every movement belongs to a <see cref="VaultTransaction"/> —
/// the fiş, transfer, cari entry or hand-typed entry that wrote it on this drawer — and only the
/// transaction names that source, so a line cannot disagree with its transaction about where it came
/// from. Its drawer is the transaction's drawer: <see cref="Create"/> copies it, and the database holds
/// the pair with a foreign key over both columns.</para>
///
/// <para><b>A ledger line and nothing more:</b> which drawer, which valuable, how much, what kind of
/// movement, when, and who. It carries no price and no has value. Profit lives on the fiş
/// (<c>SaleDocument.Profits</c>), which reads its legs off its own lines; every other operation — a
/// transfer, a deposit, a cari collection — earns nothing, so a quantity is all it has to say. A figure
/// stored here as well would be a second answer to a question the document already answers.</para>
///
/// <para>Signed by <see cref="VaultMovementTypeExtensions.NaturalSign"/>: positive means the drawer
/// holds more. <see cref="Create"/> is the only way in, and it refuses a quantity whose sign
/// contradicts its type.</para>
///
/// <para>The valuable is persisted as its four plain columns and exposed as
/// <see cref="Asset"/>, which EF ignores — the same shape <see cref="VaultBalance"/> uses, so a
/// movement can find its matching balance row by equality.</para>
/// </remarks>
public sealed class VaultMovement : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>The drawer — always the one its <see cref="Transaction"/> is on.</summary>
    /// <remarks>
    /// Kept on the line as well, because the drawer's balance, its "last moved" clock and the history's
    /// asset filter all read lines by drawer; the composite foreign key to the transaction keeps the two
    /// from parting.
    /// </remarks>
    public int VaultId { get; private set; }

    public int VaultTransactionId { get; private set; }

    /// <summary>The transaction this line belongs to, and through it the source that wrote it.</summary>
    public VaultTransaction Transaction { get; private set; } = null!;

    // ── The valuable, as columns ──────────────────────────────────────────────
    public ValuableKind Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public Karat? Purity { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>The valuable this movement is of. Computed from the columns; EF-ignored.</summary>
    public ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>
    /// Signed: positive means the drawer holds more afterwards. Never zero. Money, grams or pieces
    /// depending on <see cref="Kind"/>.
    /// </summary>
    public decimal Quantity { get; private set; }

    public VaultMovementType MovementType { get; private set; }

    public string? Description { get; private set; }

    /// <summary>When it happened at the counter — not when the row was written.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    public int? ActorId { get; private set; }

    /// <summary>
    /// Snapshot of who recorded it. Denormalised on purpose: the drawer's history has to keep reading
    /// correctly after the seller leaves and their user row is soft-deleted.
    /// </summary>
    public string ActorFullName { get; private set; } = string.Empty;

    private VaultMovement() { }

    /// <param name="transaction">
    /// The transaction the line belongs to — from <c>VaultPosting.EnsureTransactionAsync</c>. The line
    /// is on its drawer.
    /// </param>
    /// <param name="quantity">
    /// A positive magnitude — "two çeyrek out", not "−2 çeyrek". Direction never travels in the sign.
    /// </param>
    /// <param name="direction">
    /// Required for <see cref="VaultMovementType.Reversal"/>, the one type that goes both ways: it
    /// travels whichever way the movement it undoes did not. Ignored — and therefore best omitted — for
    /// every other type, whose direction is fixed by what it is. That is exactly
    /// <see cref="VaultMovementTypeExtensions.NaturalSign"/>'s null branch, and omitting it there
    /// throws rather than guessing a way for metal to go.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="asset"/> does not describe a valuable. A row claiming 22-karat dollars has no
    /// fine weight and no place on a count sheet, so it must not reach a drawer at all.
    /// </exception>
    public static VaultMovement Create(
        VaultTransaction transaction,
        ValuableRef asset,
        decimal quantity,
        VaultMovementType movementType,
        VaultMovementContext context,
        VaultDirection? direction = null
    )
    {
        ArgumentNullException.ThrowIfNull(transaction);

        // A zero movement moves no balance and only adds a line to the drawer's history; a negative
        // one means the caller is smuggling direction in the sign, which this signature exists to stop.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        return new VaultMovement
        {
            Transaction = transaction,
            VaultId = transaction.VaultId,
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = SignOf(movementType, direction) * quantity,
            MovementType = movementType,
            Description = context.Description,
            OccurredAt = context.OccurredAt,
            ActorId = context.ActorId,
            ActorFullName = context.ActorFullName,
        };
    }

    /// <summary>
    /// The movement that undoes this one: the same transaction, drawer, valuable and quantity, the other
    /// way.
    /// </summary>
    /// <param name="context">When, by whom and why — the original's own stamps describe the original.</param>
    /// <remarks>
    /// <para><b>In the original's transaction</b>, so a cancelled fiş or a transfer sent back reads as
    /// one block with its undo, at the time it began. The original has to be read with its
    /// <see cref="Transaction"/> for that — loading the transaction with its movements does it.</para>
    ///
    /// <para><b>The opposite quantity is the whole of it.</b> A movement carries nothing but a
    /// quantity, so nothing else can drift between an original and its undo, and the drawer lands
    /// exactly where it was before.</para>
    ///
    /// <para>Spelled here rather than at each caller because a flipped direction does not fail — it
    /// doubles the movement instead of cancelling it, and the balance it leaves is a perfectly valid
    /// number.</para>
    /// </remarks>
    public VaultMovement Reverse(VaultMovementContext context) =>
        Create(
            Transaction,
            Asset,
            Math.Abs(Quantity),
            VaultMovementType.Reversal,
            context,
            Quantity > 0m ? VaultDirection.Out : VaultDirection.In
        );

    /// <summary>
    /// The type's own direction, falling back to <paramref name="direction"/> for the one type that
    /// has none.
    /// </summary>
    /// <remarks>
    /// Neither way is the safe guess for an undo: one puts back metal the customer already took, the
    /// other takes out metal that is physically there. So the caller is made to say.
    /// </remarks>
    private static int SignOf(VaultMovementType movementType, VaultDirection? direction) =>
        movementType.NaturalSign()
        ?? (int?)direction
        ?? throw new ArgumentNullException(
            nameof(direction),
            $"A {movementType} movement goes either way — it needs an explicit direction."
        );
}
