using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// One immutable movement in a drawer's history (kasa hareketi).
/// </summary>
/// <remarks>
/// <para>Movements are never edited or deleted — a mistake is corrected by recording the opposite
/// movement. That is what lets a drawer's contents be reconstructed for any moment, and what makes a
/// morning count something you can explain rather than merely disagree with.</para>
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

    public int VaultId { get; private set; }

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

    /// <summary>The document this movement came from, when it came from one.</summary>
    public VaultSourceKind SourceKind { get; private set; }

    public int? SourceId { get; private set; }

    /// <summary>What one unit was priced at, when a price was agreed. Negotiated — not re-derivable.</summary>
    public decimal? UnitPrice { get; private set; }

    /// <summary>What the line was worth in <see cref="ValuationCurrency"/>.</summary>
    public decimal? Amount { get; private set; }

    /// <summary>The money <see cref="Amount"/> is expressed in. Never a metal unit.</summary>
    public SettlementUnit? ValuationCurrency { get; private set; }

    // ── The has seal. See Stamp. ──────────────────────────────────────────────
    /// <summary>
    /// The has gram rate at the moment this movement happened, in <see cref="ValuationCurrency"/>.
    /// </summary>
    /// <remarks>
    /// <b>Recorded because it cannot be recovered.</b> Everything else on this row can be worked out
    /// again from the document behind it; a rate cannot. Left unstamped, the only way to ask later what
    /// the shop gained or lost on the cash in a drawer is to guess a historical rate per movement, and
    /// a guess produces a plausible number nobody can check. Same reason
    /// <c>SaleDocument.CurrentAccountRate</c> exists.
    /// </remarks>
    public decimal? PureGoldRate { get; private set; }

    /// <summary>
    /// <see cref="Amount"/> in grams of fine gold at <see cref="PureGoldRate"/> — what this movement was
    /// worth in metal when it moved.
    /// </summary>
    /// <remarks>
    /// <para><b>What was paid, not what is inside.</b> On a hurda coming in this is the has the shop
    /// gave up for it, which is a different number from the fine gold the metal physically carries —
    /// that one is <c>PureMetal</c>'s answer and the drawer already totals it in
    /// <c>VaultHoldings</c>. Reading one as the other is the mistake that once booked a whole silver
    /// drawer into the shop's gold position.</para>
    ///
    /// <para><c>null</c> whenever <see cref="Amount"/> or <see cref="ValuationCurrency"/> is — a
    /// movement with no price has no basis, and inventing one would be worse than leaving the question
    /// open.</para>
    /// </remarks>
    public decimal? PureGoldValue { get; private set; }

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

    /// <param name="quantity">
    /// A positive magnitude — "two çeyrek out", not "−2 çeyrek". Direction never travels in the sign.
    /// </param>
    /// <param name="direction">
    /// Required for <see cref="VaultMovementType.CountAdjustment"/>, which goes both ways. Ignored —
    /// and therefore best omitted — for every other type, whose direction is fixed by what it is.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="asset"/> does not describe a valuable. A row claiming 22-karat dollars has no
    /// price, no fine weight and no place on a count sheet, so it must not reach a drawer at all.
    /// </exception>
    public static VaultMovement Create(
        int vaultId,
        ValuableRef asset,
        decimal quantity,
        VaultMovementType movementType,
        VaultMovementContext context,
        VaultDirection? direction = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(vaultId);

        // A zero movement moves no balance and only adds a line to the drawer's history; a negative
        // one means the caller is smuggling direction in the sign, which this signature exists to stop.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        return new VaultMovement
        {
            VaultId = vaultId,
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            Quantity = SignOf(movementType, direction) * quantity,
            MovementType = movementType,
            SourceKind = context.SourceKind,
            SourceId = context.SourceId,
            UnitPrice = context.UnitPrice,
            Amount = context.Amount,
            ValuationCurrency = context.Currency,
            Description = context.Description,
            OccurredAt = context.OccurredAt,
            ActorId = context.ActorId,
            ActorFullName = context.ActorFullName,
        };
    }

    /// <summary>
    /// Seals what this movement was worth in fine gold at the moment it moved.
    /// </summary>
    /// <param name="pureGoldRate">
    /// The has gram rate in this movement's own <see cref="ValuationCurrency"/>. On a reversal, pass
    /// the <b>original</b> movement's rate — today's would invent an exchange gain on a transaction
    /// that never took a position.
    /// </param>
    /// <remarks>
    /// Applied by <c>VaultPosting</c>, the drawer's single writer, so no caller has to remember. A
    /// movement whose <see cref="Amount"/> or <see cref="ValuationCurrency"/> is null keeps a null
    /// stamp: there is nothing to value.
    /// </remarks>
    public void Stamp(decimal? pureGoldRate)
    {
        if (Amount is not { } amount || ValuationCurrency is null || pureGoldRate is not > 0m)
            return;

        PureGoldRate = pureGoldRate;
        PureGoldValue = Math.Round(amount / pureGoldRate.Value, 3, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// The type's own direction, falling back to <paramref name="direction"/> for the one type that
    /// has none.
    /// </summary>
    /// <remarks>
    /// Neither way is the safe guess for a count difference: one direction writes off metal that is
    /// physically there, the other invents metal that is not. So the caller is made to say.
    /// </remarks>
    private static int SignOf(VaultMovementType movementType, VaultDirection? direction) =>
        movementType.NaturalSign()
        ?? (int?)direction
        ?? throw new ArgumentNullException(
            nameof(direction),
            $"A {movementType} movement goes either way — it needs an explicit direction."
        );
}
