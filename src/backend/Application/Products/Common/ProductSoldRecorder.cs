using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The counter and the log line that go with a piece leaving the shelf.
/// </summary>
/// <remarks>
/// <para>Two paths sell a product — <c>MarkAsSoldCommand</c> at the product screen and
/// <c>CompleteSaleDocumentCommand</c> at the till — and only the first ever emitted these. The
/// <c>kuyumsmart.products.sold</c> counter therefore missed every sale a fiş made, which is most of
/// them, and a product's transition to <see cref="ProductState.Sold"/> left no log trace at all
/// unless it happened outside the POS.</para>
///
/// <para>Read off the entity rather than taken as parameters: the six <c>Sold*</c> columns move
/// together (see <see cref="Product.MarkSold"/>), so the figures reported here are the figures that
/// were written, not a second copy of the caller's arguments that can drift from them.</para>
///
/// <para><b>Call after the write has committed.</b> Both a counter and a log line are unconditional
/// side effects with no undo, and <c>ExecuteInTransactionAsync</c> retries its action — emitting
/// inside a transaction would count one sale twice the moment a deadlock is retried.</para>
/// </remarks>
internal static partial class ProductSoldRecorder
{
    public static void Record(ILogger logger, Product product, int tenantId)
    {
        KuyumSmartTelemetry.Metrics.ProductsSold.Add(
            1,
            new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, tenantId)
        );

        LogProductSold(
            logger,
            LogCodes.ProductSold,
            product.Id,
            tenantId,
            product.SoldPrice ?? 0m,
            product.SoldCurrencyCode ?? DisplayCurrency.TRY
        );
    }

    [LoggerMessage(
        LogLevel.Information,
        "Product sold [{LogCode}]: ProductId {ProductId}, TenantId {TenantId}, SalePrice {SalePrice} {Currency}"
    )]
    private static partial void LogProductSold(
        ILogger logger,
        string logCode,
        int productId,
        int tenantId,
        decimal salePrice,
        DisplayCurrency currency
    );
}
