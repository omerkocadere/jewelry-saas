using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// Counting a drawer: what the book says, what is physically there, and the difference between them.
/// </summary>
/// <remarks>
/// <para><b>The morning check and the evening count are the same thing.</b> Opening the day is a count
/// whose expected figures happen to be yesterday's closing ones, and giving it its own entity would be
/// two code paths for one act — one of which would eventually get the sign wrong. The screen may say
/// "gün açılışı"; the row says <see cref="VaultCount"/>.</para>
///
/// <para><b>One open count per drawer.</b> Enforced by a filtered unique index, not by a check in a
/// handler: two sheets open at once are two people counting the same drawer, and the shop would be
/// left with two different answers to one question.</para>
///
/// <para><b>Closing writes nothing to the drawer.</b> It records, per line, what was counted and how
/// far that is from what the drawer held at that moment — and stops there. A count cannot tell two
/// missing grams that were lost from two that were rung up wrong or never there, and moving the drawer
/// on that guess would bury the question under a movement nobody decided on. A real shortage or
/// surplus is the admin's to correct by hand, with a movement that says what happened.</para>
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
    /// phone; without this both closes succeed, and the second overwrites the differences the first
    /// recorded with figures measured against a drawer that may have moved in between.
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
    /// Records how far one line's count is from what the drawer holds <i>now</i> — see
    /// <see cref="VaultCountLine.Difference"/>.
    /// </summary>
    /// <param name="liveQuantity">
    /// The balance at close time, not <see cref="VaultCountLine.ExpectedQuantity"/>. <b>This is the
    /// trap.</b> A sale can settle while the sheet is open, and measuring against the figure the sheet
    /// showed would report that sale as a shortage — the seller counted correctly, and the sheet would
    /// say the drawer is missing what the customer walked out with. Only the live figure compares like
    /// with like.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// The line belongs to another sheet. A programmer error, and one that would settle a drawer
    /// against figures counted somewhere else — no seller can act on it, so it throws rather than
    /// returning a refusal.
    /// </exception>
    public void Settle(VaultCountLine line, decimal liveQuantity)
    {
        if (!Lines.Contains(line))
            throw new InvalidOperationException($"Line {line.Id} does not belong to count {Id}.");

        line.Settle(
            line.CountedQuantity is { } counted && counted != liveQuantity ? counted - liveQuantity : null
        );
    }

    /// <summary>Marks the sheet closed. The caller has already settled every line.</summary>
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
