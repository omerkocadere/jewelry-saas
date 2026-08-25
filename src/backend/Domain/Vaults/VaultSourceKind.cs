namespace KuyumSmart.Domain.Vaults;

/// <summary>What kind of document a drawer movement came from.</summary>
/// <remarks>
/// Paired with <see cref="VaultMovement.SourceId"/> rather than a foreign key per source: the sources
/// live in different aggregates and a nullable FK per kind would grow a column every time a new one
/// appears. Same shape as <c>CurrentAccountSourceKind</c>.
/// </remarks>
public enum VaultSourceKind
{
    /// <summary>Typed in directly — an opening balance, a deposit, an expense.</summary>
    Manual = 0,

    /// <summary>A sale or purchase document (fiş).</summary>
    SaleDocument = 1,

    /// <summary>A transfer between two drawers.</summary>
    VaultTransfer = 2,

    /// <summary>A count session that found a difference.</summary>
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
}
