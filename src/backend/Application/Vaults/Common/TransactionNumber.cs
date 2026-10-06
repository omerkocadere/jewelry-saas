using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The "Hareket No" a drawer's history prints for one transaction.
/// </summary>
/// <remarks>
/// <para><b>A fiş keeps its own number</b>, because that is what is printed on the paper in the
/// customer's hand and what a jeweler reads out when asked about a sale.</para>
///
/// <para><b>Everything else is a fixed letter and an id it already has</b> — <c>T</c> a transfer,
/// <c>S</c> a count, <c>C</c> a cari entry, <c>A</c> a stock purchase (alış), <c>E</c> a piece labelled
/// out of the drawer (etiket), each by its source's id, so a transfer reads the same at
/// both of its ends; <c>M</c> a movement typed in by hand, by its transaction's id. None of them has a
/// paper, and a numbering entity of their own would be a second sequence to keep gap-free for no
/// reader.</para>
///
/// <para><b>Why the transaction's id for a hand-typed entry.</b> It has no source to be numbered by,
/// and its transaction holds exactly that one entry — its lines, one or twenty, typed and saved
/// together, and nothing else ever joins a hand-typed transaction — so the transaction's id names the
/// entry as surely as a source id would, and is the id the history already carries.</para>
///
/// <para><b>Total over <see cref="VaultSourceKind"/></b>, a count included even though a count no
/// longer writes a movement: the screen that lists them all must not throw over a kind nobody
/// expected to see.</para>
/// </remarks>
internal static class TransactionNumber
{
    /// <param name="kind">What wrote the transaction — <see cref="VaultSourceKind.Manual"/> for a hand-typed row.</param>
    /// <param name="id">The source's id, or the transaction's own id for a hand-typed entry.</param>
    /// <param name="documentNo">
    /// The fiş's printed number; read for a fiş only, and required there. A fiş is never deleted, so a
    /// caller without it has a bug rather than a fiş to number some other way.
    /// </param>
    public static string For(VaultSourceKind kind, int id, string? documentNo) =>
        kind switch
        {
            VaultSourceKind.SaleDocument => string.IsNullOrWhiteSpace(documentNo)
                ? throw new ArgumentException("A fiş is numbered by the number printed on it.", nameof(documentNo))
                : documentNo,
            VaultSourceKind.VaultTransfer => $"T{id}",
            VaultSourceKind.VaultCount => $"S{id}",
            VaultSourceKind.CurrentAccountEntry => $"C{id}",
            VaultSourceKind.Manual => $"M{id}",
            // The purchase's own number, so the drawer and the purchase list read the same.
            VaultSourceKind.StockPurchase => StockPurchase.NumberOf(id),
            VaultSourceKind.Product => $"E{id}",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No number is defined for this source."),
        };
}
