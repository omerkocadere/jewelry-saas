using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// One sale: a goods line of a completed fiş — a barcoded piece off the shelf or a valuable out of the
/// drawer.
/// </summary>
/// <remarks>
/// The same lines the sales report counts, one by one — so a list of these and the figures over it are
/// two readings of one set of rows. A line is a product or a valuable, never both: the product members
/// are null on a valuable's line and <see cref="Valuable"/> is null on a product's.
/// </remarks>
public sealed record SoldItemDto
{
    /// <summary>The fiş line's own id.</summary>
    public int Id { get; init; }

    public int SaleDocumentId { get; init; }

    /// <summary>The number on the customer's paper copy.</summary>
    public string DocumentNo { get; init; } = string.Empty;

    /// <summary>When the fiş was rung up.</summary>
    public DateTimeOffset SoldAt { get; init; }

    public int? ProductId { get; init; }

    /// <summary>The piece's barcode as the fiş snapshotted it.</summary>
    public string? ProductCode { get; init; }

    /// <summary>The piece's name as the fiş snapshotted it. Null where nobody named the piece.</summary>
    public string? ProductName { get; init; }

    /// <summary>The piece's public page, where it has one.</summary>
    public string? ShortCode { get; init; }

    /// <summary>The piece's category, read off its card.</summary>
    public int? CategoryId { get; init; }

    /// <summary><c>Category.Code</c> — the client names the category from it, in the reader's language.</summary>
    public string? CategoryCode { get; init; }

    /// <summary>The valuable sold — a coin, gram altın, a bar, hurda.</summary>
    public ValuableKind? Valuable { get; init; }

    /// <summary>Which coin, when <see cref="Valuable"/> is one.</summary>
    public int? GoldCoinId { get; init; }

    /// <summary><c>GoldCoin.Code</c>, when <see cref="Valuable"/> is a coin — named client-side, as a category is.</summary>
    public string? CoinCode { get; init; }

    /// <summary>The karat sold at: the line's own, or the coin's catalog hallmark. Null for a fixed-cost piece.</summary>
    public Karat? Purity { get; init; }

    /// <summary>
    /// Grams: a shelf piece's net weight, or what a bar or hurda weighed. Null for a coin, which is
    /// counted, and for a piece nobody weighed.
    /// </summary>
    public decimal? Weight { get; init; }

    /// <summary>How many pieces the line sold: a coin's own count, and one for everything else.</summary>
    public int Pieces { get; init; }

    /// <summary>What the line came to, in <see cref="Currency"/>.</summary>
    public decimal LineTotal { get; init; }

    /// <summary>The money the fiş was written in.</summary>
    public DisplayCurrency Currency { get; init; }

    public int? SellerId { get; init; }

    /// <summary>The seller's name as the fiş snapshotted it.</summary>
    public string SellerName { get; init; } = string.Empty;

    /// <summary>The seller's account has since been deleted; the name above still stands.</summary>
    public bool SellerIsDeleted { get; init; }

    public int StoreId { get; init; }
    public string StoreName { get; init; } = string.Empty;
}
