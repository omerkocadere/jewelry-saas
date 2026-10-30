using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.GetSoldItems;

/// <summary>
/// What sold over a period, line by line, newest first — the list under the sales report's figures.
/// </summary>
/// <remarks>
/// <para><b>The same lines the report counts</b> — both read <see cref="SoldLines"/> — so the figures and
/// the list under them are two readings of one set of rows. A line is a row here, whatever it holds:
/// two çeyrek rung up together are one row of two pieces.</para>
///
/// <para>Not cacheable: it is the one part of the owner's page read live, so a sale rung up a minute ago
/// is on it at once.</para>
/// </remarks>
public sealed record GetSoldItemsQuery
    : QueryParamsBase,
        IQuery<PaginatedList<SoldItemDto>>,
        ITenantScoped,
        IOpenToSuperAdmin
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    /// <remarks>
    /// Not the name, nor the hallmark: the table prints what SQL does not hold until the page is in hand — a coin's
    /// hallmark from the catalogue, a valuable's or an unnamed piece's label in place of its empty name — so an order on
    /// the stored columns would put a çeyrek among the watches. A column is offered only where the order is the one
    /// the reader sees.
    /// </remarks>
    internal static readonly SortColumns Sorts = SortColumns.Of("soldAt", "weight", "lineTotal", "sellerName");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    /// <summary>First day of the period, a UTC calendar date. Falls back to today, as does <see cref="To"/>.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day of the period, inclusive.</summary>
    public DateOnly? To { get; init; }

    /// <summary>Optional store filter. Null = all stores.</summary>
    public int? StoreId { get; init; }
}

internal sealed class GetSoldItemsQueryHandler(
    IApplicationDbContext dbContext,
    IGoldCoinCatalog coinCatalog,
    TimeProvider timeProvider
) : IQueryHandler<GetSoldItemsQuery, PaginatedList<SoldItemDto>>
{
    /// <summary>The order the list opens in: the sale just made is the first row.</summary>
    private const string NewestFirst = "SoldAt desc";

    public async Task<Result<PaginatedList<SoldItemDto>>> Handle(
        GetSoldItemsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Defaulted rather than left open: an omitted bound reads as "the day", and every fiş the tenant
        // ever wrote is not what anyone asking meant. UTC days, cut where the sales report cuts its own.
        var today = timeProvider.GetUtcToday();
        var from = (request.From ?? today).AtMidnightUtc();
        var until = (request.To ?? today).AtMidnightUtc().EndOfDayExclusive();

        var lines = SoldLines.Of(
            SoldLines.Completed(dbContext, request.StoreId).Where(d => d.OccurredAt >= from && d.OccurredAt < until),
            SoldLines.Cards(dbContext)
        );

        var page = await lines
            .Select(x => new SoldItemDto
            {
                Id = x.Line.Id,
                SaleDocumentId = x.Fis.Id,
                DocumentNo = x.Fis.DocumentNo,
                SoldAt = x.Fis.OccurredAt,
                ProductId = x.Line.ProductId,
                ProductCode = x.Line.ProductCode,
                ProductName = x.Line.ProductName,
                ShortCode = x.Card!.ShortCode,
                CategoryId = (int?)x.Card.CategoryId,
                Valuable = x.Line.Kind,
                GoldCoinId = x.Line.GoldCoinId,
                Purity = x.Line.Purity,
                Weight = x.Grams,
                Pieces = x.Pieces,
                LineTotal = x.Line.LineTotal,
                Currency = x.Fis.Currency,
                SellerId = x.Fis.SellerId,
                SellerName = x.Fis.SellerFullName,
                StoreId = x.Fis.StoreId,
            })
            // The line's id ends the sort (QueryableExtensions.OrderBy), so a page boundary cannot hand the
            // same row out twice.
            .OrderBy(request.OrderBy ?? NewestFirst, GetSoldItemsQuery.Sorts)
            .PageByAsync(request, lines, cancellationToken);

        // Names for the page in hand, off the catalogs rather than joined into the query: a category's
        // code, a coin's code and hallmark, a store's name — and which of the sellers have since left.
        var catalogs = await SoldCatalogs.LoadAsync(dbContext, coinCatalog, cancellationToken);
        var deletedSellerIds = await dbContext.Users.DeletedIdsAsync(
            page.Items.Select(i => i.SellerId),
            cancellationToken
        );

        return Result.Success(
            page.Map(item =>
                item with
                {
                    CategoryCode = item.CategoryId is { } category
                        ? catalogs.CategoryCodes.GetValueOrDefault(category)
                        : null,
                    CoinCode =
                        item.GoldCoinId is { } coin && catalogs.Coins.TryGetValue(coin, out var facts)
                            ? facts.Code
                            : null,
                    Purity = SoldGoods.Purity(item.Purity, item.GoldCoinId, catalogs.Coins),
                    SellerIsDeleted = item.SellerId is { } seller && deletedSellerIds.Contains(seller),
                    StoreName = catalogs.StoreNames.GetValueOrDefault(item.StoreId, string.Empty),
                }
            )
        );
    }
}
