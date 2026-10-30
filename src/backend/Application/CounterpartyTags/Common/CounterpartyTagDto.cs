namespace KuyumSmart.Application.CounterpartyTags.Common;

/// <summary>A label the tenant puts on its own customers — VIP, toptancı, düzenli.</summary>
/// <param name="Color">
/// Design-system token name, not a hex value: the chip has to stay readable when the app switches
/// theme, and a stored <c>#ffdd00</c> cannot.
/// </param>
public sealed record CounterpartyTagDto(int Id, string Name, string? Color, int CounterpartyCount);

/// <summary>A tag as it appears on a customer row — just enough to draw the chip.</summary>
public sealed record CounterpartyTagChipDto(int Id, string Name, string? Color);
