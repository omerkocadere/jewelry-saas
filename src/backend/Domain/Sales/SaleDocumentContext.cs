namespace KuyumSmart.Domain.Sales;

/// <summary>
/// Who stood at the counter and when — the part of a fiş that is about people rather than money.
/// </summary>
/// <param name="OccurredAt">When the deal was struck, not when the row was written.</param>
/// <param name="SellerId">The user who rang it up, if there was one.</param>
/// <param name="SellerFullName">
/// Snapshot of that user's name. Denormalised on purpose: the fiş has to keep reading correctly after
/// the seller leaves and their user row is soft-deleted.
/// </param>
/// <remarks>
/// Grouped rather than passed one by one, the same way <c>VaultMovementContext</c> is: these travel
/// together and none of them is a decision the factory makes.
/// </remarks>
public sealed record SaleDocumentContext(DateTimeOffset OccurredAt, int? SellerId, string SellerFullName);
