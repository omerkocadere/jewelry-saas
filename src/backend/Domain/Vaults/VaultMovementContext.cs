using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// Everything a drawer movement needs beyond its drawer, valuable, quantity and type: when it
/// happened, who did it, what it came from, and what it was worth at the time.
/// </summary>
/// <param name="OccurredAt">When it happened at the counter — not when the row was written.</param>
/// <param name="ActorId">The user who recorded it, if there was one.</param>
/// <param name="ActorFullName">
/// Snapshot of that user's name. Denormalised on purpose: the drawer's history has to keep reading
/// correctly after the seller leaves and their user row is soft-deleted.
/// </param>
/// <param name="SourceKind">The kind of document this came from.</param>
/// <param name="SourceId">That document's id, when there is one.</param>
/// <param name="UnitPrice">What one unit was priced at. Negotiated, so it cannot be re-derived later.</param>
/// <param name="Amount">What the whole line was worth, in <paramref name="Currency"/>.</param>
/// <param name="Currency">The money the valuation was expressed in.</param>
/// <param name="Description">Free text shown on the movement line.</param>
/// <remarks>
/// <para>Grouped rather than passed one by one, the same way <c>CurrentAccountEntryContext</c> is:
/// these travel together and none of them is a decision the factory makes.</para>
///
/// <para><b>No has-gram column.</b> A drawer's fine-metal total is the catalog applied to what the
/// drawer holds, and it is recomputed on every read — storing a copy per movement would be a second
/// answer to the same question, free to drift from the first. The price is different: it was
/// negotiated, nothing can re-derive it, so it is snapshotted here.</para>
/// </remarks>
public sealed record VaultMovementContext(
    DateTimeOffset OccurredAt,
    int? ActorId,
    string ActorFullName,
    VaultSourceKind SourceKind = VaultSourceKind.Manual,
    int? SourceId = null,
    decimal? UnitPrice = null,
    decimal? Amount = null,
    SettlementUnit? Currency = null,
    string? Description = null
);
