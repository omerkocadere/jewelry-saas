namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// Immutable snapshot of package metadata captured at the moment a <see cref="CreditLot"/> is created.
/// Grouped into a record to keep <see cref="CreditLot.Create"/> within parameter count limits.
/// </summary>
public record CreditLotSnapshot(string PackageName, decimal UnitPrice, int? PaymentId = null);
