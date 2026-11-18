using System.Globalization;
using KuyumSmart.Domain.Sales;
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

    /// <summary>
    /// The letter each kind but a fiş leads with, read off <see cref="For"/> itself — a second list
    /// of letters would be one more thing to keep in step with it.
    /// </summary>
    private static readonly Dictionary<char, VaultSourceKind> KindByLetter = Enum.GetValues<VaultSourceKind>()
        .Where(kind => kind != VaultSourceKind.SaleDocument)
        .ToDictionary(kind => char.ToUpperInvariant(For(kind, 1, documentNo: null)[0]));

    /// <summary>
    /// Reads a number as printed — a letter and an id, <c>T14</c> — back into the kind and id it was
    /// made from. The inverse of <see cref="For"/>, for every kind but a fiş.
    /// </summary>
    /// <remarks>
    /// The letter is read in either case: it is typed from a screen, a slip or a phone call. A fiş's
    /// number is not read here, because it is not made of a letter and an id — it begins with its year.
    /// </remarks>
    /// <returns><c>false</c> for a letter no kind leads with, an id that is not a positive whole number, or anything with a tail.</returns>
    public static bool TryReadSource(string? number, out VaultSourceKind kind, out int id)
    {
        kind = default;
        id = 0;

        var typed = number?.Trim();

        return typed is { Length: > 1 }
            && KindByLetter.TryGetValue(char.ToUpperInvariant(typed[0]), out kind)
            && int.TryParse(typed.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out id)
            && id > 0;
    }

    /// <summary>
    /// Narrows a drawer's transaction headers to the one a typed "Hareket No" names — or to those a
    /// fiş's number begins with.
    /// </summary>
    /// <remarks>
    /// <para><b>A letter and an id is exact</b> — <c>T14</c> is transfer 14 and not 140 — and is a plain
    /// read of the header's own columns, so it costs one seek. A hand-typed entry has no source; its
    /// number is its transaction's own id.</para>
    ///
    /// <para><b>A fiş's number is matched from the front</b>, so the beginning of a long number said
    /// aloud finds it: <c>2026-0012</c> lists the tens of the year. From the front because that is
    /// what <c>(TenantId, DocumentNo)</c>'s index answers; a match anywhere inside a number would read
    /// every fiş the tenant has ever rung.</para>
    ///
    /// <para><b>A number nobody has finds nothing</b> — an unknown letter, an id too large to be one —
    /// and is not an error: the person typed what they were told, and an empty list says "not here".</para>
    /// </remarks>
    /// <param name="headers">The drawer's headers, already narrowed by whatever else was asked.</param>
    /// <param name="documents">The tenant's fişler, for the number printed on the paper.</param>
    /// <param name="number">What was typed; blank asks nothing.</param>
    public static IQueryable<VaultTransaction> Narrow(
        IQueryable<VaultTransaction> headers,
        IQueryable<SaleDocument> documents,
        string? number
    )
    {
        var typed = number?.Trim();

        if (string.IsNullOrEmpty(typed))
            return headers;

        // Every kind but a fiş leads with a letter, and no fiş number does — so the first character
        // says which of the two this is, and an unreadable one never falls through to the fişler.
        if (char.IsAsciiLetter(typed[0]))
        {
            if (!TryReadSource(typed, out var kind, out var id))
                return headers.Where(_ => false);

            return kind == VaultSourceKind.Manual
                ? headers.Where(t => t.SourceKind == VaultSourceKind.Manual && t.Id == id)
                : headers.Where(t => t.SourceKind == kind && t.SourceId == id);
        }

        var fisIds = documents.Where(d => d.DocumentNo.StartsWith(typed)).Select(d => d.Id);

        return headers.Where(t => t.SourceKind == VaultSourceKind.SaleDocument && fisIds.Contains(t.SourceId!.Value));
    }
}
