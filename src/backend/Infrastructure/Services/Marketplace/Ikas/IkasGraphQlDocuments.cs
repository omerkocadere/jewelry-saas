using System.Text;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The GraphQL documents sent to ikas, fixed at compile time. Nothing a user typed is ever spliced into these —
/// every input travels as a variable.
/// </summary>
/// <remarks>
/// Validated against the live v2 schema (2026-09-30; the two "changed since" reads, keyed by <c>updatedAt</c> and
/// <c>id</c>, again on 2026-10-20). A document ikas rejects is a bug on our side and fails
/// without a retry, so change one only after checking it against the schema: an app whose error rate climbs
/// past a quarter of its calls in an hour is locked out for an hour.
/// </remarks>
internal static class IkasGraphQlDocuments
{
    /// <summary>
    /// The list: what a row shows — its payment's method too, the same <c>paymentMethods</c> field <see cref="GetOrder"/>
    /// reads — the invoice ids to count them, and the phone and e-mail ikas's search matches.
    /// </summary>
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
            data {
              id
              orderNumber
              orderedAt
              status
              orderPaymentStatus
              orderPackageStatus
              totalFinalPrice
              currencyCode
              customer { fullName email phone }
              billingAddress { firstName lastName company taxNumber phone }
              paymentMethods { type }
              invoices { id }
            }
          }
        }
        """;

    /// <summary>
    /// The automatic invoicing run's read: paid orders — and the over-paid and part-paid ones a refund or a cancel of a line
    /// leaves — changed since a moment (<c>updatedAt</c>). Not by <c>orderedAt</c>: an order paid days after it was placed
    /// changes when it is paid. Only what the run decides on — each line's state, where alone a line cancel shows, and no
    /// customer, no address: it asks every few minutes, and reads the buyer of the one order it invoices. Read by key:
    /// <c>updatedAt</c> is the cursor and <c>id</c> leaves out what was already read of its millisecond.
    /// </summary>
    public const string ListPaidOrdersChangedSince = """
        query ListPaidOrdersChangedSince(
          $pagination: PaginationInput
          $updatedAt: DateFilterInput
          $id: StringFilterInput
          $orderPaymentStatus: OrderPaymentStatusEnumInputFilter
          $sort: String
        ) {
          listOrder(
            pagination: $pagination
            updatedAt: $updatedAt
            id: $id
            orderPaymentStatus: $orderPaymentStatus
            sort: $sort
          ) {
            data {
              id
              updatedAt
              orderedAt
              status
              orderPaymentStatus
              orderPackageStatus
              cancelledAt
              orderLineItems { status quantity }
              invoices { id }
            }
          }
        }
        """;

    /// <summary>
    /// The closure sweep's read: every order changed since a moment, paid or not, with each line's status — whether the
    /// channel cancelled or refunded it. No payment filter (a refund leaves the payment <c>OVER_PAID</c>) and, like the
    /// invoicing run's, no customer and no address, and read by the same key.
    /// </summary>
    public const string ListOrdersChangedSince = """
        query ListOrdersChangedSince(
          $pagination: PaginationInput
          $updatedAt: DateFilterInput
          $id: StringFilterInput
          $sort: String
        ) {
          listOrder(
            pagination: $pagination
            updatedAt: $updatedAt
            id: $id
            sort: $sort
          ) {
            data {
              id
              updatedAt
              status
              orderPackageStatus
              cancelledAt
              orderLineItems { status quantity }
            }
          }
        }
        """;

    /// <summary>
    /// How many orders each of <paramref name="periods"/> periods holds, in one call: an aliased <c>listOrder</c> per
    /// period (<c>p0</c>, <c>p1</c>, …), each asking for its count and nothing else. Only the aliases vary — every value,
    /// the periods included, travels as a variable.
    /// </summary>
    public static string CountOrders(int periods)
    {
        var document = new StringBuilder(
            "query CountOrders(\n  $orderPackageStatus: OrderPackageStatusEnumInputFilter\n"
        );
        for (var i = 0; i < periods; i++)
            document.Append($"  $p{i}: DateFilterInput\n");

        document.Append(") {\n");
        for (var i = 0; i < periods; i++)
        {
            document.Append(
                $"  p{i}: listOrder(pagination: {{ page: 1, limit: 1 }}, orderedAt: $p{i}, "
                    + "orderPackageStatus: $orderPackageStatus) { count }\n"
            );
        }

        return document.Append('}').ToString();
    }

    /// <summary>
    /// How many orders each of <paramref name="words"/> words is found in, in one call: an aliased <c>listOrder</c> per
    /// word (<c>w0</c>, <c>w1</c>, …) over the same days and parcel state, each asking for its count and nothing else.
    /// The words travel as variables; only the aliases vary.
    /// </summary>
    public static string CountWords(int words)
    {
        var document = new StringBuilder(
            "query CountWords(\n  $orderedAt: DateFilterInput\n  $orderPackageStatus: OrderPackageStatusEnumInputFilter\n"
        );
        for (var i = 0; i < words; i++)
            document.Append($"  $w{i}: String\n");

        document.Append(") {\n");
        for (var i = 0; i < words; i++)
        {
            document.Append(
                $"  w{i}: listOrder(pagination: {{ page: 1, limit: 1 }}, orderedAt: $orderedAt, "
                    + $"orderPackageStatus: $orderPackageStatus, search: $w{i}) {{ count }}\n"
            );
        }

        return document.Append('}').ToString();
    }

    /// <summary>One order in full, by its id.</summary>
    public const string GetOrder = """
        query GetOrder($id: String!) {
          listOrder(id: { eq: $id }, pagination: { page: 1, limit: 1 }) {
            count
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
                id quantity price discountPrice status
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

    /// <summary>An order's invoices and nothing else — what a download checks the invoice against, and names its file from.</summary>
    public const string Invoices = """
        query Invoices($id: String!) {
          listOrder(id: { eq: $id }, pagination: { page: 1, limit: 1 }) {
            data {
              id
              invoices { id invoiceNumber }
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

    /// <summary>The app these credentials belong to — <c>addOrderInvoice</c> names the app the invoice is issued by.</summary>
    /// <remarks>Shape from ikas's own example app (ikascom/ikas-app-examples, <c>graphql-requests.ts</c>).</remarks>
    public const string GetAuthorizedApp = """
        query GetAuthorizedApp {
          getAuthorizedApp { id }
        }
        """;

    /// <summary>
    /// Records an issued invoice on its order: the PDF as base64, its number, and our own data about it. The only write
    /// this client makes. <c>AddOrderInvoiceInput</c> per ikas's schema docs (read 2026-10-01); not yet sent to a live store.
    /// </summary>
    public const string AddOrderInvoice = """
        mutation AddOrderInvoice($input: AddOrderInvoiceInput!) {
          addOrderInvoice(input: $input) { id }
        }
        """;
}
