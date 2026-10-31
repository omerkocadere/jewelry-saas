using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RecountCustomerPurchases : Migration
    {
        /// <summary>
        /// Every typed order's "N. sipariş" counted again by the new rule (<c>CustomerHistory.Recount</c>): a customer's
        /// purchases are every order not cancelled, a resend after a return among them and the customer's web orders —
        /// held by the key, as the record holds it — too; a repair is the purchase before it, a cancelled sale the next
        /// one when it came. Oldest first, by the day placed, per tenant and key. A web order keeps the web shop's own
        /// count; a typed order of no record, which only KuyumSmartTest holds, is left as it is. The tables are
        /// parameters so a test runs this on temp tables — the test database is created from the current model, already
        /// past this migration. Enum values written out: Channel 1 WhatsApp, 2 Web; Kind 3 repair; Status 4 cancelled.
        /// </summary>
        internal static string RecountSql(string orders, string customers) =>
            $"""
            UPDATE o SET CustomerOrderCount = n.Counted
            FROM {orders} o
            JOIN (
                SELECT m.Id, m.TenantId, m.Typed,
                       CASE WHEN m.Kind = 3 THEN m.Before ELSE m.Before + 1 END AS Counted
                FROM (
                    SELECT p.Id, p.TenantId, p.Typed, p.Kind,
                           COALESCE(
                               SUM(CASE WHEN p.Kind <> 3 AND p.Status <> 4 THEN 1 ELSE 0 END)
                                   OVER (PARTITION BY p.TenantId, p.CustomerKey ORDER BY p.OrderedAt, p.Id
                                         ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING),
                               0) AS Before
                    FROM (
                        SELECT x.Id, x.TenantId, c.[Key] AS CustomerKey, x.OrderedAt, x.Kind, x.Status, 1 AS Typed
                        FROM {orders} x
                        JOIN {customers} c ON c.TenantId = x.TenantId AND c.Id = x.CustomerId
                        WHERE x.Channel = 1
                        UNION ALL
                        SELECT w.Id, w.TenantId, w.CustomerKey, w.OrderedAt, w.Kind, w.Status, 0
                        FROM {orders} w
                        WHERE w.Channel = 2 AND w.CustomerKey <> N''
                          AND EXISTS (SELECT 1 FROM {customers} k WHERE k.TenantId = w.TenantId AND k.[Key] = w.CustomerKey)
                    ) p
                ) m
            ) n ON n.Id = o.Id AND n.TenantId = o.TenantId
            WHERE n.Typed = 1 AND o.CustomerOrderCount <> n.Counted
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RecountSql("[TrackedOrders]", "[WhatsAppCustomers]"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The counts are derived, and the ones they replaced were not kept: they are counted by the rule the code holds.
        }
    }
}
