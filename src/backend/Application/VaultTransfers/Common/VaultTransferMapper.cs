using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Common;

/// <summary>One transfer line, as the database can project it.</summary>
/// <remarks>
/// The four discriminator columns rather than a <see cref="ValuableRef"/>: <c>AssetKey</c> is a switch
/// over them that SQL could only express as a CASE chain nobody would keep in step, so the key is
/// filled after materialisation from the one implementation.
/// </remarks>
internal sealed record VaultTransferLineRow(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity
);

/// <summary>One transfer, as the database can project it.</summary>
/// <param name="MayReceive">
/// Whether the reader works the receiving drawer — <see cref="VaultAccess.Accessible"/>, asked inside the row's
/// own query, so a page of transfers costs no read per row to learn it.
/// </param>
internal sealed record VaultTransferRow(
    int Id,
    VaultTransferStatus Status,
    int SourceVaultId,
    string SourceVaultName,
    int TargetVaultId,
    string TargetVaultName,
    string? Description,
    DateTimeOffset OccurredAt,
    DateTimeOffset Created,
    int? InitiatedByUserId,
    int? ReviewedByUserId,
    DateTimeOffset? ReviewedAt,
    string? ReviewNote,
    bool MayReceive,
    IReadOnlyList<VaultTransferLineRow> Items
);

/// <summary>
/// Turns projected transfer rows into what the list and the detail screen show.
/// </summary>
/// <remarks>
/// One copy for both, so the two cannot disagree about a transfer's has total — a jeweler taps from the
/// list straight into the detail and reads the same figure twice. The has comes off the
/// <see cref="Valuer"/>'s holdings board, the one the Kasa card is valued from, so the drawer and the
/// transfer that emptied it cannot disagree either.
///
/// <para>And one copy of what the reader may do with each (<see cref="VaultTransferAccess"/>): the list's row
/// and the dialog it opens say the same of the same transfer, by the rule the two commands refuse on.</para>
/// </remarks>
internal static class VaultTransferMapper
{
    /// <param name="reader">Whose buttons the rows answer for.</param>
    public static async Task<Dictionary<int, VaultTransferDto>> MapAsync(
        IReadOnlyCollection<VaultTransferRow> rows,
        IApplicationDbContext context,
        Valuer valuer,
        ICurrentUser reader,
        CancellationToken cancellationToken
    )
    {
        if (rows.Count == 0)
            return [];

        var board = await valuer.HoldingsBoardAsync(cancellationToken);

        // Names are resolved separately, with the soft-delete filter lifted: a transfer started by
        // someone who has since left must still say who started it.
        var names = await context.Users.ResolveAsync(
            rows.SelectMany(r => new[] { r.InitiatedByUserId, r.ReviewedByUserId }),
            cancellationToken
        );

        return rows.ToDictionary(r => r.Id, r => Map(r, board, names, reader));
    }

    public static VaultTransferDto Map(
        VaultTransferRow row,
        ValuationBoard board,
        UserNameLookup names,
        ICurrentUser reader
    )
    {
        var lines = row
            .Items.Select(i => (Asset: ValuableRef.From(i.Kind, i.Currency, i.Purity, i.GoldCoinId), i.Quantity))
            .ToList();

        return new VaultTransferDto(
            row.Id,
            row.Status,
            row.SourceVaultId,
            row.SourceVaultName,
            row.TargetVaultId,
            row.TargetVaultName,
            row.Description,
            row.OccurredAt,
            row.Created,
            row.InitiatedByUserId,
            names.Get(row.InitiatedByUserId),
            row.ReviewedByUserId,
            row.ReviewedByUserId is null ? null : names.Get(row.ReviewedByUserId),
            row.ReviewedAt,
            row.ReviewNote,
            CanReview: VaultTransferAccess.ReviewRefusal(row.Status, row.InitiatedByUserId, row.MayReceive, reader)
                is null,
            CanCancel: VaultTransferAccess.CancelRefusal(row.Status, row.InitiatedByUserId, reader) is null,
            lines.Count,
            // A metal line needs no rate, so it always has a value — save a coin the board does not
            // carry, which the write path refused when the transfer was made. Such a line counts
            // nothing, as it does on the Kasa's stock screen, rather than turning a stale catalog into a
            // 500 on a list the seller can do nothing about.
            VaultHoldings.Of(lines, board).FineGoldGrams,
            [.. lines.Select(l => new VaultTransferItemDto(ValuableRefDto.From(l.Asset), l.Quantity))]
        );
    }
}
