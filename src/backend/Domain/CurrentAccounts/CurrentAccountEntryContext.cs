namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>
/// Everything a current-account entry needs beyond its account, unit, amount and type: when it
/// happened, who did it, and what it came from.
/// </summary>
/// <param name="OccurredAt">When it happened at the counter — not when the row was written.</param>
/// <param name="ActorId">The user who posted it, if there was one.</param>
/// <param name="ActorFullName">
/// Snapshot of that user's name. Denormalised on purpose: the statement has to keep reading
/// correctly after the seller leaves and their user row is soft-deleted.
/// </param>
/// <param name="SourceKind">The kind of document this came from.</param>
/// <param name="SourceId">That document's id, when there is one.</param>
/// <param name="VaultId">The drawer the money or metal physically moved through.</param>
/// <param name="Description">Free text shown on the statement line.</param>
/// <remarks>
/// Grouped rather than passed one by one — the same reason <c>CreditLot.Create</c> takes a
/// <c>CreditLotSnapshot</c>. These travel together and none of them is a decision the factory makes.
/// </remarks>
public sealed record CurrentAccountEntryContext(
    DateTimeOffset OccurredAt,
    int? ActorId,
    string ActorFullName,
    CurrentAccountSourceKind SourceKind = CurrentAccountSourceKind.Manual,
    int? SourceId = null,
    int? VaultId = null,
    string? Description = null
);
