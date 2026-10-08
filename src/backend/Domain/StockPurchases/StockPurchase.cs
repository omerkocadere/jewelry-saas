using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.StockPurchases;

/// <summary>
/// Goods bought by weight from a workshop or a wholesaler (mal alış): what arrived, and what the shop
/// owes for it.
/// </summary>
/// <remarks>
/// <para><b>A quantity and a debt, and nothing else.</b> The goods land in a drawer as unbarcoded
/// jewellery (<see cref="ValuableKind.GoldJewelry"/>), by hallmark and by gram, and the supplier's
/// current account is debited with what was agreed — the fine gold in the goods, and the labour in the
/// unit it was quoted in. That is the whole document. It keeps no stock cost: nothing here averages
/// labour across purchases or takes it off again when the goods are sold, so a purchase tells the shop
/// whom it owes and what is in the drawer, not what a gram of its stock cost.</para>
///
/// <para><b>Not a fiş.</b> A counter document is priced in money against a locked rate and earns a
/// has profit; this one is denominated in has and labour from the start, needs no rate at all, and
/// earns nothing — it is a cost. Sharing <c>SaleDocument</c> would have meant a rate lock it does not
/// use and a single-unit residual it cannot fit: goods bought at three dollars a gram leave a has debt
/// and a dollar debt at once.</para>
///
/// <para><b>Never edited, only cancelled.</b> Like every ledger writer here: a wrong purchase is
/// cancelled, which reverses what it wrote, and the right one is recorded beside it.</para>
/// </remarks>
public sealed class StockPurchase : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public StockPurchaseStatus Status { get; private set; }

    /// <summary>The store whose drawer the goods went into. Denormalised from the drawer for filtering.</summary>
    public int StoreId { get; private set; }

    /// <summary>The drawer the goods were put in.</summary>
    public int VaultId { get; private set; }

    /// <summary>The supplier's card — the account the debt is carried on.</summary>
    public int CounterpartyId { get; private set; }

    /// <summary>When the goods were taken over — not when the row was written.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    public int? RecordedById { get; private set; }

    /// <summary>
    /// Snapshot of who recorded it. Denormalised on purpose: the document has to keep reading correctly
    /// after that user row is soft-deleted.
    /// </summary>
    public string RecordedByFullName { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public int? CancelledByUserId { get; private set; }

    public string? CancelledByFullName { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public ICollection<StockPurchaseLine> Lines { get; private set; } = [];

    /// <summary>The number the document is known by — <c>A418</c>. See <see cref="NumberOf"/>.</summary>
    public string Number => NumberOf(Id);

    private StockPurchase() { }

    /// <exception cref="ArgumentException">No lines. A purchase of nothing moves no drawer and owes nobody.</exception>
    public static StockPurchase Record(
        int storeId,
        int vaultId,
        int counterpartyId,
        IReadOnlyCollection<StockPurchaseLine> lines,
        StockPurchaseContext context,
        string? notes = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(storeId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(vaultId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(counterpartyId);

        if (lines.Count == 0)
            throw new ArgumentException("A stock purchase needs at least one line.", nameof(lines));

        return new StockPurchase
        {
            Status = StockPurchaseStatus.Completed,
            StoreId = storeId,
            VaultId = vaultId,
            CounterpartyId = counterpartyId,
            OccurredAt = context.OccurredAt,
            RecordedById = context.RecordedById,
            RecordedByFullName = context.RecordedByFullName,
            Notes = notes,
            Lines = [.. lines],
        };
    }

    /// <summary>What the shop owes for the goods — see <see cref="StockPurchaseDebt.Of"/>.</summary>
    public IReadOnlyList<StockPurchaseDebt> Debts() => StockPurchaseDebt.Of(Lines);

    /// <summary>
    /// Marks the purchase reversed. The caller writes the opposing movements.
    /// </summary>
    /// <returns>
    /// <c>false</c> when it was already cancelled — two phones racing, which the handler answers with a
    /// 409 rather than a second set of reversals.
    /// </returns>
    public bool Cancel(DateTimeOffset at, int? userId, string userFullName)
    {
        if (Status == StockPurchaseStatus.Cancelled)
            return false;

        Status = StockPurchaseStatus.Cancelled;
        CancelledAt = at;
        CancelledByUserId = userId;
        CancelledByFullName = userFullName;
        return true;
    }

    /// <summary>
    /// The number a purchase is known by: <c>A</c> for alış and the document's own id.
    /// </summary>
    /// <remarks>
    /// A fixed letter and an id it already has, like a transfer's <c>T</c> or a cari entry's <c>C</c> on
    /// a drawer's history. A purchase has no paper the supplier holds, so a gap-free sequence of its own
    /// would be numbering kept for no reader.
    /// </remarks>
    public static string NumberOf(int id) => $"A{id}";
}

/// <summary>When a purchase was taken over, and who recorded it.</summary>
public sealed record StockPurchaseContext(DateTimeOffset OccurredAt, int? RecordedById, string RecordedByFullName);

/// <summary>One register's worth of what a purchase owes its supplier.</summary>
/// <param name="Amount">A positive magnitude, at the ledger's precision. Direction is the entry type's.</param>
public sealed record StockPurchaseDebt(SettlementUnit Unit, decimal Amount)
{
    /// <summary>
    /// What a purchase of <paramref name="lines"/> owes, one figure per register — fine gold first,
    /// then each money.
    /// </summary>
    /// <remarks>
    /// <para><b>Folded from the lines, in one place.</b> The debt is a fact about the lines, so the
    /// document posting it and the list reading it back ask the same fold rather than each adding the
    /// lines up its own way.</para>
    ///
    /// <para><b>Fine gold is one figure:</b> the metal in every line and the labour of every line
    /// quoted in milyem. Both are has the shop owes the same supplier, and a statement that listed
    /// them apart would be listing one debt twice over.</para>
    ///
    /// <para><b>Rounded to the ledger's own precision,</b> two decimals for money and grams alike
    /// (<c>CurrentAccountBalanceConfiguration</c>) — the lines keep the milligram, and the figure an
    /// account is debited with is the figure that is stored, not one the column rounds on its own.</para>
    /// </remarks>
    public static IReadOnlyList<StockPurchaseDebt> Of(IEnumerable<StockPurchaseLine> lines)
    {
        var all = lines as IReadOnlyCollection<StockPurchaseLine> ?? [.. lines];

        var fineGold =
            all.Sum(line => line.FineGrams)
            + all.Where(line => line.LabourUnit is SettlementUnit.PureGoldGram).Sum(line => line.LabourAmount);

        var money = all.Where(line => line.LabourUnit.IsCurrency())
            .GroupBy(line => line.LabourUnit)
            .OrderBy(group => group.Key)
            .Select(group => new StockPurchaseDebt(group.Key, group.Sum(line => line.LabourAmount)));

        return
        [
            .. new[] { new StockPurchaseDebt(SettlementUnit.PureGoldGram, fineGold) }
                .Concat(money)
                .Select(debt => debt with { Amount = ToLedgerPrecision(debt.Amount) })
                .Where(debt => debt.Amount > 0m),
        ];
    }

    private static decimal ToLedgerPrecision(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
