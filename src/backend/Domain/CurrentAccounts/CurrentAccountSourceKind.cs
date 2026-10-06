namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>What kind of document a current-account entry came from.</summary>
/// <remarks>
/// Paired with <see cref="CurrentAccountEntry.SourceId"/> rather than a foreign key per source: the
/// sources live in different aggregates and a nullable FK per kind would grow a column every time a
/// new one appears.
/// </remarks>
public enum CurrentAccountSourceKind
{
    /// <summary>Typed in directly — an opening balance, a correction, a counter collection.</summary>
    Manual = 0,

    /// <summary>A sale or purchase document (fiş).</summary>
    SaleDocument = 1,

    /// <summary>Goods taken in by weight from a workshop or a wholesaler (mal alış).</summary>
    StockPurchase = 2,
}
