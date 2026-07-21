using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Tests.Products;

public class ProductQueryExtensionsTests
{
    [Fact]
    public void OnlyScannable_AdmitsEveryNonDeletedState_SoOwnersCanOpenArchived()
    {
        var products = new[]
        {
            new Product { State = ProductState.Draft },
            new Product { State = ProductState.Active },
            new Product { State = ProductState.Sold },
            new Product { State = ProductState.Archived },
            new Product { State = ProductState.Deleted },
        }.AsQueryable();

        var states = products.OnlyScannable().Select(p => p.State).ToList();

        // Owners look up their own products by scan/shortcode; public access is gated separately in
        // ScanProductQuery. Excluding Archived here made the owner's archived product 404 in the
        // product-detail drawer — regression guard.
        Assert.Contains(ProductState.Draft, states);
        Assert.Contains(ProductState.Active, states);
        Assert.Contains(ProductState.Sold, states);
        Assert.Contains(ProductState.Archived, states);
        Assert.DoesNotContain(ProductState.Deleted, states);
    }
}
