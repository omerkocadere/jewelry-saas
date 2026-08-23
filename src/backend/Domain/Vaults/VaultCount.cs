using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// Counting a drawer: what the book says, what is physically there, and the movement that settles the
/// difference.
/// </summary>
/// <remarks>
/// <para><b>The morning check and the evening count are the same thing.</b> Opening the day is a count
/// whose expected figures happen to be yesterday's closing ones, and giving it its own entity would be
/// two code paths for one act — one of which would eventually get the sign wrong. The screen may say
/// "gün açılışı"; the row says <see cref="VaultCount"/>.</para>
///
/// <para><b>One open count per drawer.</b> Enforced by a filtered unique index, not by a check in a
/// handler: two sheets open at once are two people counting a moving target, and whichever closes
/// second writes an adjustment against a balance the first already corrected.</para>
///
/// <para>Closing writes <see cref="VaultMovementType.CountAdjustment"/> movements and nothing else. It
/// never sets a balance directly — a drawer whose quantity changed with no movement explaining it is
/// exactly what the ledger promises cannot happen, and a count is the one operation most tempted to
/// do it.</para>
/// </remarks>
public sealed class VaultCount : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int VaultId { get; private set; }

    public Vault? Vault { get; set; }

    public VaultCountStatus Status { get; private set; } = VaultCountStatus.Open;

    public string? Notes { get; private set; }

    /// <summary>When counting began. The moment <see cref="VaultCountLine.ExpectedQuantity"/> describes.</summary>
    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public int? ClosedByUserId { get; private set; }

    public ICollection<VaultCountLine> Lines { get; private set; } = [];

    /// <summary>
    /// Optimistic concurrency token. Two sellers sharing a drawer both close the sheet on their own
    /// phone; without this the second close writes a second set of adjustments against a balance the
    /// first already corrected, and doubles every difference.
    /// </summary>
    [Timestamp]
    public byte[] RowVersion { get; private set; } = [];

    private VaultCount() { }

    public static VaultCount Open(int vaultId, DateTimeOffset startedAt, string? notes, IReadOnlyList<VaultCountLine> lines)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(vaultId);

        return new VaultCount
        {
            VaultId = vaultId,
            StartedAt = startedAt,
            Notes = notes,
            Lines = [.. lines],
        };
    }

    /// <summary>Adds a line for something found in the drawer that the book has no row for.</summary>
    public VaultCountLine AddSurplusLine(Valuables.ValuableRef asset)
    {
        var line = VaultCountLine.Open(asset, expectedQuantity: 0);
        Lines.Add(line);
        return line;
    }

    /// <summary>
    /// Works out what a close should write for one line, given what the drawer holds <i>now</i>, and
    /// stamps that answer onto the line.
    /// </summary>
    /// <param name="liveQuantity">
    /// The balance at close time, not <see cref="VaultCountLine.ExpectedQuantity"/>. <b>This is the
    /// trap.</b> A sale can settle while the sheet is open, and adjusting by the difference the sheet
    /// showed would undo that sale — the drawer would end up holding what it held before the customer
    /// walked in. The point of a count is to leave the drawer holding what was physically counted, and
    /// only the live figure gets there.
    /// </param>
    /// <returns>
    /// The signed adjustment the caller must now write as a movement, or <c>null</c> when the line was
    /// not counted or already agrees. Null means write nothing: a zero movement moves no balance and
    /// only adds a line to the history.
    /// </returns>
    /// <remarks>
    /// Deciding and recording are one call because they are one fact. Split in two, a caller can write
    /// the movement and forget the stamp, and the sheet then reports a difference that reconciles with
    /// nothing in the drawer.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The line belongs to another sheet. A programmer error, and one that would settle a drawer
    /// against figures counted somewhere else — no seller can act on it, so it throws rather than
    /// returning a refusal.
    /// </exception>
    public decimal? Settle(VaultCountLine line, decimal liveQuantity)
    {
        if (!Lines.Contains(line))
            throw new InvalidOperationException($"Line {line.Id} does not belong to count {Id}.");

        var difference = line.CountedQuantity is { } counted && counted != liveQuantity
            ? counted - liveQuantity
            : (decimal?)null;

        line.Settle(difference);
        return difference;
    }

    /// <summary>Marks the sheet settled. The caller has already written the adjustments.</summary>
    /// <returns><c>false</c> when the sheet is no longer open — the caller turns that into a 409.</returns>
    public bool Close(int userId, DateTimeOffset closedAt)
    {
        if (Status != VaultCountStatus.Open)
            return false;

        Status = VaultCountStatus.Closed;
        ClosedByUserId = userId;
        ClosedAt = closedAt;
        return true;
    }

    /// <summary>Abandons the sheet. Nothing is written; the drawer is exactly as it was.</summary>
    /// <inheritdoc cref="Close"/>
    public bool Cancel(int userId, DateTimeOffset cancelledAt)
    {
        if (Status != VaultCountStatus.Open)
            return false;

        Status = VaultCountStatus.Cancelled;
        ClosedByUserId = userId;
        ClosedAt = cancelledAt;
        return true;
    }
}
