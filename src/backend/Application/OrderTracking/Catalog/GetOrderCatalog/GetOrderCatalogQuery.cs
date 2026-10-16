using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Catalog.GetOrderCatalog;

/// <summary>
/// A page of the catalogue — for the order form's product picker (the active ones, narrowed by kind and group) and the
/// settings screen (all of them, the unclassified first if asked).
/// </summary>
public sealed record GetOrderCatalogQuery : QueryParamsBase, IQuery<PaginatedList<CatalogProductDto>>, ITenantScoped
{
    internal static readonly SortColumns Sorts = SortColumns.Of(("name", nameof(OrderCatalogProduct.Name)));

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public int? KindId { get; init; }
    public int? GroupId { get; init; }

    /// <summary>Only the products new orders may pick.</summary>
    public bool? ActiveOnly { get; init; }

    /// <summary>Only the products the shop has not given a kind or a stock-or-drawing yet.</summary>
    public bool? UnclassifiedOnly { get; init; }

    /// <summary>These products and no others — an order being edited reads its pieces' products, retired ones too.</summary>
    public int[]? Ids { get; init; }
}

internal sealed class GetOrderCatalogQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetOrderCatalogQuery, PaginatedList<CatalogProductDto>>
{
    public async Task<Result<PaginatedList<CatalogProductDto>>> Handle(
        GetOrderCatalogQuery request,
        CancellationToken cancellationToken
    )
    {
        // A shop's catalogue is its web shop's products — tens, a few hundred — so a name or an alias is matched anywhere
        // in it, the way the staff remember a piece: "tasma", "kesisen". Word by word, every word somewhere: "aile 3"
        // finds "Aile Kolyesi ( 3 harfli )", where the whole term folded to one would not.
        var products = context.OrderCatalogProducts.AsNoTracking();
        foreach (var word in Words(request.SearchTerm))
            products = products.Where(p => p.SearchKey.Contains(word));

        var page = await products
            .WhereIf(request.Ids, p => request.Ids!.Contains(p.Id))
            .WhereIf(request.KindId, p => p.KindId == request.KindId!.Value)
            .WhereIf(request.GroupId, p => p.Groups.Any(g => g.GroupId == request.GroupId!.Value))
            .WhereIf(request.ActiveOnly == true, p => p.IsActive)
            .WhereIf(request.UnclassifiedOnly == true, p => p.KindId == null || p.Fulfilment == null)
            .OrderBy(request.OrderBy ?? "name", GetOrderCatalogQuery.Sorts)
            .Include(p => p.Groups)
            .PageByAsync(request, cancellationToken);

        var merchantId = await context
            .OrderTrackingSettings.Select(s => s.MerchantId)
            .FirstOrDefaultAsync(cancellationToken);
        return page.Map(p => CatalogProducts.ToDto(p, merchantId));
    }

    /// <summary>The typed words, each folded; at most five, a search's worth.</summary>
    private static IEnumerable<string> Words(string? term) =>
        (term ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(OrderSearchText.Compact)
            .Where(word => word.Length > 0)
            .Distinct()
            .Take(5);
}
