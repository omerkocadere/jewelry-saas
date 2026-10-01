namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The GraphQL documents sent to ikas, fixed at compile time. Nothing a user typed is ever spliced into these —
/// every input travels as a variable.
/// </summary>
/// <remarks>
/// Validated against the live v2 schema (2026-09-30). A document ikas rejects is a bug on our side and fails
/// without a retry, so change one only after checking it against the schema: an app whose error rate climbs
/// past a quarter of its calls in an hour is locked out for an hour.
/// </remarks>
internal static class IkasGraphQlDocuments
{
    /// <summary>The list: only what a card on the phone shows, plus the invoice ids to count them.</summary>
    public const string ListOrders = """
        query ListOrders(
          $pagination: PaginationInput
          $orderedAt: DateFilterInput
          $orderPackageStatus: OrderPackageStatusEnumInputFilter
          $search: String
          $sort: String
        ) {
          listOrder(
            pagination: $pagination
            orderedAt: $orderedAt
            orderPackageStatus: $orderPackageStatus
            search: $search
            sort: $sort
          ) {
            count
            hasNext
            data {
              id
              orderNumber
              orderedAt
              status
              orderPaymentStatus
              orderPackageStatus
              totalFinalPrice
              currencyCode
              customer { fullName }
              billingAddress { firstName lastName company taxNumber }
              invoices { id }
            }
          }
        }
        """;

    /// <summary>One order in full, by its id.</summary>
    public const string GetOrder = """
        query GetOrder($id: String!) {
          listOrder(id: { eq: $id }, pagination: { page: 1, limit: 1 }) {
            count
            hasNext
            data {
              id
              orderNumber
              orderedAt
              paidAt
              cancelledAt
              status
              orderPaymentStatus
              orderPackageStatus
              totalPrice
              totalFinalPrice
              currencyCode
              note
              salesChannel { name }
              customer { fullName email phone }
              billingAddress {
                firstName lastName company taxNumber taxOffice identityNumber phone
                addressLine1 addressLine2 postalCode
                district { name } city { name } state { name } country { name }
              }
              shippingAddress {
                firstName lastName company taxNumber taxOffice identityNumber phone
                addressLine1 addressLine2 postalCode
                district { name } city { name } state { name } country { name }
              }
              orderLineItems {
                id quantity price discountPrice finalPrice taxValue status
                variant { name sku }
              }
              shippingLines { title finalPrice }
              orderAdjustments { name amount type }
              taxLines { price rate }
              paymentMethods { type paymentGatewayName price }
              invoices { id invoiceNumber type createdAt hasPdf appName }
            }
          }
        }
        """;

    /// <summary>An invoice's file: a URL or the PDF itself as base64, depending on how it was recorded.</summary>
    public const string DownloadInvoice = """
        mutation DownloadInvoice($input: GetOrderInvoicePdfUrlInput!) {
          downloadOrderInvoice(input: $input)
        }
        """;
}
