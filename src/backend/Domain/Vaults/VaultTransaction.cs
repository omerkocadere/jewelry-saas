namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// One transaction on one drawer — a fiş, a transfer, a cari entry or a movement typed in by hand — and
/// the ledger lines it wrote there.
/// </summary>
/// <remarks>
/// <para><b>A drawer's ledger has transactions and lines.</b> The lines are <see cref="VaultMovement"/>s
/// and this is the header they belong to. A drawer's history is listed, paged, sorted and filtered by
/// header, so reading a page costs that page and not the drawer's whole past, and a line can never
/// disagree with its transaction about where it came from: only the header names a source.</para>
///
/// <para><b>One per drawer and source.</b> A transfer has a header at each end; a fiş has one on the
/// drawer it was rung on and one in every bank account a tender of it settled into; a hand-typed
/// entry is a transaction of its own, with a line per valuable it names. The database holds all of it — a unique
/// index over <c>(VaultId, SourceKind, SourceId)</c>, and a check that a header has no source exactly
/// when it is <see cref="VaultSourceKind.Manual"/>.</para>
///
/// <para><b>A header with no lines is still a transaction.</b> A fiş rung on a drawer and paid wholly
/// by card moves nothing there — its money lands at the bank — and the drawer it was rung on still
/// lists it. Every completed fiş has a header on its drawer for that reason, whatever it moved.</para>
///
/// <para><b>Its time is when it began here, and nothing later moves it.</b> A cancelled fiş writes its
/// reversals into the same header days afterwards, and the block stays where the sale happened. That is
/// also why the lines keep their own times.</para>
///
/// <para><b>So the header is not always the earliest of its lines.</b> It is set once, from the first
/// line written into it, and a line written later with an <i>earlier</i> time leaves it as it is. Undo
/// lines are dated when the undo happens, so this needs a transaction dated ahead of the day it was
/// entered — neither a fiş nor a transfer refuses a future date. A fiş rung up today for tomorrow and
/// cancelled today, or a transfer dated tomorrow and refused or taken back today, gets undo lines dated
/// today, before its header. The history keeps listing it at the date it was given, and a date filter
/// over today still finds it, by those lines. That is deliberate: moving the header would move a
/// transaction the jeweler dated. A hand-typed entry never gets here: its undo lines carry the entry's
/// own date (<c>HandTypedEntries</c>), because a typo taken back never happened — or, once a count has
/// closed after that date, the time of the undo, which is later still.</para>
///
/// <para>Opened through <c>VaultPosting.EnsureTransactionAsync</c>, which finds the header a source
/// already has on the drawer before it opens another.</para>
/// </remarks>
public sealed class VaultTransaction : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int VaultId { get; private set; }

    /// <summary>What wrote the transaction — <see cref="VaultSourceKind.Manual"/> for a hand-typed movement.</summary>
    public VaultSourceKind SourceKind { get; private set; }

    /// <summary>The source's id; <c>null</c> exactly when <see cref="SourceKind"/> is <see cref="VaultSourceKind.Manual"/>.</summary>
    public int? SourceId { get; private set; }

    /// <summary>When the transaction first touched this drawer — at the counter, not when the row was written.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    private readonly List<VaultMovement> _movements = [];

    /// <summary>The lines it wrote on this drawer, reversals included; none for a fiş paid wholly by card.</summary>
    /// <remarks>
    /// Read-only on purpose. A line added here would reach the database without moving the drawer's
    /// balance; <c>VaultPosting.ApplyAsync</c> is the one way a line is written, and it moves both.
    /// </remarks>
    public IReadOnlyCollection<VaultMovement> Movements => _movements;

    private VaultTransaction() { }

    /// <param name="sourceId">
    /// The source's id — <c>null</c> for <see cref="VaultSourceKind.Manual"/>, and required, and already
    /// saved, for every other kind. A header naming source 0 is one no cancellation can ever find.
    /// </param>
    /// <exception cref="ArgumentException">
    /// A hand-typed transaction that names a source, or any other kind that names none.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A drawer or a source id that is not a saved row's.</exception>
    public static VaultTransaction Open(
        int vaultId,
        VaultSourceKind sourceKind,
        int? sourceId,
        DateTimeOffset occurredAt
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(vaultId);

        if ((sourceKind == VaultSourceKind.Manual) != (sourceId is null))
        {
            throw new ArgumentException(
                $"A {sourceKind} transaction {(sourceId is null ? "needs" : "cannot carry")} a source id.",
                nameof(sourceId)
            );
        }

        if (sourceId <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourceId), sourceId, "A source is named by its saved id.");

        return new VaultTransaction
        {
            VaultId = vaultId,
            SourceKind = sourceKind,
            SourceId = sourceId,
            OccurredAt = occurredAt,
        };
    }
}
