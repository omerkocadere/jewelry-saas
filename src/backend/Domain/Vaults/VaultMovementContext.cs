namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// Everything a drawer movement needs beyond its transaction, valuable, quantity and type: when it
/// happened, who did it, and why.
/// </summary>
/// <param name="OccurredAt">When it happened at the counter — not when the row was written.</param>
/// <param name="ActorId">The user who recorded it, if there was one.</param>
/// <param name="ActorFullName">
/// Snapshot of that user's name. Denormalised on purpose: the drawer's history has to keep reading
/// correctly after the seller leaves and their user row is soft-deleted.
/// </param>
/// <param name="Description">Free text shown on the movement line.</param>
/// <remarks>
/// <para>Grouped rather than passed one by one, the same way <c>CurrentAccountEntryContext</c> is:
/// these travel together and none of them is a decision the factory makes.</para>
///
/// <para><b>No source.</b> What wrote a movement is its <see cref="VaultTransaction"/>'s to say, and
/// the movement is created into one. <b>No price and no has value</b> either: what a fiş line was
/// worth is on the fiş, and nothing else that moves a drawer earns anything; see
/// <see cref="VaultMovement"/>.</para>
/// </remarks>
public sealed record VaultMovementContext(
    DateTimeOffset OccurredAt,
    int? ActorId,
    string ActorFullName,
    string? Description = null
);
