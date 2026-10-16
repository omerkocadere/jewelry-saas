namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The documents the order-tracking panel sends to ikas — products, option sets, the merchant, and orders in the detail a
/// tracking row needs. Fixed at compile time; every input travels as a variable.
/// </summary>
/// <remarks>
/// Validated against the live v2 schema (2026-10-15, store <c>elistarcom</c>): a product variant names its own variant
/// types (<c>variantTypeName</c>), an order line's customer text is an option of type TEXT, and a parcel's carrier and
/// number are on <c>orderPackages.trackingInfo</c>.
/// </remarks>
internal static class IkasShopDocuments
{
    public const string Merchant = """
        query Merchant { getMerchant { id } }
        """;

    public const string ListProducts = """
        query ListProducts($pagination: PaginationInput) {
          listProduct(pagination: $pagination) {
            count
            hasNext
            data {
              id name deleted productOptionSetId
              variants {
                isActive deleted
                variantValues { variantTypeName variantValueName }
                images { imageId isMain order }
                prices { sellPrice discountPrice }
              }
            }
          }
        }
        """;

    public const string ListOptionSets = """
        query ListOptionSets { listProductOptionSet { id options { name type order } } }
        """;

    public const string ListTrackedOrders = """
        query ListTrackedOrders($pagination: PaginationInput, $updatedAt: DateFilterInput, $sort: String) {
          listOrder(pagination: $pagination, updatedAt: $updatedAt, sort: $sort) {
            count
            data {
              id orderNumber orderedAt status orderPackageStatus cancelledAt deliveredAt customerOrderCount
              note giftPackageNote totalFinalPrice
              customer { fullName phone }
              shippingAddress { firstName lastName phone addressLine1 addressLine2 city { name } district { name } }
              paymentMethods { type }
              shippingLines { finalPrice }
              orderPackages { createdAt trackingInfo { cargoCompany trackingNumber trackingLink } }
              orderLineItems {
                id quantity finalUnitPrice discountPrice price status
                variant { name productId mainImageId variantValues { variantTypeName variantValueName } }
                options { name type values { value } }
              }
            }
          }
        }
        """;
}
