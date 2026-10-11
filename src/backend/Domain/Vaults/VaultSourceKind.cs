namespace KuyumSmart.Domain.Vaults;

/// <summary>What wrote a drawer transaction.</summary>
/// <remarks>
/// Paired with <see cref="VaultTransaction.SourceId"/> rather than a foreign key per source: the
/// sources live in different aggregates and a nullable FK per kind would grow a column every time a new
/// one appears. Same shape as <c>CurrentAccountSourceKind</c>. It is the transaction's, never a
/// movement's — a line takes its source from the header it belongs to.
/// </remarks>
public enum VaultSourceKind
{
    /// <summary>Typed in directly — an opening balance, a deposit, an expense.</summary>
    Manual = 0,

    /// <summary>A sale or purchase document (fiş).</summary>
    SaleDocument = 1,

    /// <summary>A transfer between two drawers.</summary>
    VaultTransfer = 2,

    /// <summary>A count session. Retired as a writer: nothing records it any more.</summary>
    /// <remarks>
    /// A count used to settle its differences into the drawer with movements of its own; it now records
    /// the difference on the sheet and moves nothing, so no new transaction carries this kind. The
    /// member stays, and its number stays reserved, because rows written before that change still
    /// hold 3 — dropping it would leave them naming nothing, and reusing it would make them name
    /// something they were not.
    /// </remarks>
    VaultCount = 3,

    /// <summary>
    /// Money taken over the counter against a debt, or paid out against one.
    /// </summary>
    /// <remarks>
    /// Its own kind rather than <see cref="Manual"/>: a deposit somebody typed in and a collection
    /// that settled a customer's balance look identical in a drawer's history otherwise, and only one
    /// of them has a ledger entry on the other side to reconcile against.
    /// </remarks>
    CurrentAccountEntry = 4,

    /// <summary>Goods taken in by weight from a workshop or a wholesaler (mal alış).</summary>
    StockPurchase = 5,

    /// <summary>
    /// A piece barcoded out of the drawer's unbarcoded goods. The source id is the product's.
    /// </summary>
    /// <remarks>
    /// One transaction per piece, so a drawer's history can say which label took which grams — the
    /// question a short count of unbarcoded goods sends a jeweler there to ask.
    /// </remarks>
    Product = 6,
}
