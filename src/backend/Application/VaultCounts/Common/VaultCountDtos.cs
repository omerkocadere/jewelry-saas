using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.Common;

/// <summary>One valuable on a count sheet.</summary>
/// <param name="CountedQuantity">
/// <c>null</c> means <b>not counted</b>, never "none there". A line counted as genuinely empty is an
/// explicit <c>0</c>, and the screen has to keep the two apart — an uncounted line is left alone at
/// close, a zeroed one reports the whole row missing.
/// </param>
/// <param name="Difference">
/// What was counted less what the drawer held at close, signed; zero on a line that came out even. Null
/// while the sheet is open and on an uncounted line. Not the same as counted minus expected: the drawer
/// can move while the sheet is open. Recorded only — nothing moves the drawer by it.
/// </param>
/// <param name="HeldAtClose">
/// What the drawer held when the sheet closed — the figure <paramref name="Difference"/> is measured
/// against. Null wherever <paramref name="Difference"/> is.
/// </param>
public sealed record VaultCountLineDto(
    int Id,
    ValuableRefDto Asset,
    decimal ExpectedQuantity,
    decimal? CountedQuantity,
    decimal? Difference,
    decimal? HeldAtClose
);

/// <summary>A count sheet and every line on it.</summary>
public sealed record VaultCountDto(
    int Id,
    int VaultId,
    string VaultName,
    VaultCountStatus Status,
    string? Notes,
    DateTimeOffset StartedAt,
    DateTimeOffset? ClosedAt,
    int? StartedByUserId,
    UserDisplay StartedBy,
    int? ClosedByUserId,
    UserDisplay? ClosedBy,
    IReadOnlyList<VaultCountLineDto> Lines
);
