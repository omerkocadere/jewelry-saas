namespace KuyumSmart.Domain.Customers;

/// <summary>A day of the year without a year — how a birthday or an anniversary actually repeats.</summary>
/// <remarks>
/// Stored on <see cref="CustomerSpecialDate"/> as two persisted computed columns so the reminder
/// query can match an indexed month and day instead of doing date arithmetic per row.
/// </remarks>
public readonly record struct MonthDay(int Month, int Day);
