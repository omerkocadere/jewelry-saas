using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A piece and each of its choices carry the order's tenant — even from a save whose scope stamps nothing, because the
/// keys carry it: the order's tenant number reaches the rows through them, and the database refuses a row under
/// another.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class LineChoiceTenancyTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);

    private static readonly OrderCustomer Customer = new(
        "Ayşe Yılmaz",
        "+905320001122",
        "İstanbul",
        "Avcılar",
        "Merkez mah."
    );

    private static OrderLineDraft Necklace() =>
        new(
            null,
            "p-2",
            "Çok Charmlı Eş Kolyesi",
            null,
            1,
            1499m,
            new LineAttributes(
                "A B",
                [new(LineField.Figure, "1. CHARM", "NAZAR"), new(LineField.Figure, "2. CHARM", "KALP")]
            ),
            ExternalLineId: "l-1"
        );

    /// <summary>A web order saved from a scope with no tenant, its tenant and number set on the order alone.</summary>
    [RequiresDockerFact]
    public async Task ASyncMadeOrder_CarriesItsTenantToEveryRow()
    {
        var tenant = FakeCurrentUser.ATenant().TenantId!.Value;
        int orderId;
        await using (var job = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
        {
            var row = TrackedOrder.Import(
                1,
                new ChannelOrder(
                    "ikas-1",
                    "4410",
                    Now,
                    Customer,
                    [Necklace()],
                    0m,
                    1499m,
                    OrderPaymentMethod.CreditCard,
                    null,
                    null,
                    1,
                    TrackedOrderStatus.Open,
                    new OrderShipment(null, null, null, null, null),
                    null,
                    Now
                ),
                Now
            );
            row.TenantId = tenant;
            job.TrackedOrders.Add(row);
            await job.SaveChangesAsync();
            orderId = row.Id;
        }

        await AssertEveryRowIsTheTenants(orderId, tenant);
    }

    /// <summary>An order typed in the panel: its number left as 0, stamped by the tenant's session.</summary>
    [RequiresDockerFact]
    public async Task ATypedOrder_CarriesItsTenantToEveryRow()
    {
        var user = FakeCurrentUser.ATenant();
        int orderId;
        await using (var db = fixture.CreateContext(user))
        {
            var order = TrackedOrder
                .Enter(
                    1,
                    Now,
                    Customer,
                    new OrderTerms(null, false, null, null),
                    OrderPaymentMethod.BankTransfer,
                    0m,
                    null,
                    [Necklace() with { ExternalProductId = null, ExternalLineId = null }],
                    1,
                    Now
                )
                .Value;
            Assert.Equal(0, order.TenantId);
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            orderId = order.Id;
        }

        await AssertEveryRowIsTheTenants(orderId, user.TenantId!.Value);
    }

    /// <summary>A choice written under another tenant's number than its piece's is refused, not hidden by the filter.</summary>
    [RequiresDockerFact]
    public async Task ARowOfAnotherTenant_IsRefusedByTheDatabase()
    {
        var user = FakeCurrentUser.ATenant();
        int lineId;
        await using (var db = fixture.CreateContext(user))
        {
            var order = TrackedOrder
                .Enter(
                    1,
                    Now,
                    Customer,
                    new OrderTerms(null, false, null, null),
                    OrderPaymentMethod.BankTransfer,
                    0m,
                    null,
                    [Necklace()],
                    1,
                    Now
                )
                .Value;
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            lineId = order.Lines.Single().Id;
        }

        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var insert = new SqlCommand(
            """
            INSERT INTO TrackedOrderLineChoices (TenantId, TrackedOrderLineId, Field, [Option], Value, Position)
            VALUES (@other, @line, 2, N'1. CHARM', N'AY', 2)
            """,
            connection
        );
        insert.Parameters.AddWithValue("@other", user.TenantId!.Value + 1);
        insert.Parameters.AddWithValue("@line", lineId);

        var refused = await Assert.ThrowsAsync<SqlException>(() => insert.ExecuteNonQueryAsync());
        // 547: the row breaks a foreign key.
        Assert.Equal(547, refused.Number);
    }

    /// <summary>The order, its piece and both choices, read back as stored — past the tenant filter, as no tenant.</summary>
    private async Task AssertEveryRowIsTheTenants(int orderId, int tenant)
    {
        await using var read = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        var order = await read
            .TrackedOrders.IgnoreQueryFilters()
            .Include(o => o.Lines)
            .SingleAsync(o => o.Id == orderId);
        var line = Assert.Single(order.Lines);
        var choices = await read
            .TrackedOrderLineChoices.IgnoreQueryFilters()
            .Where(c => c.TrackedOrderLineId == line.Id)
            .ToListAsync();

        Assert.Equal(tenant, order.TenantId);
        Assert.Equal(tenant, line.TenantId);
        Assert.Equal(2, choices.Count);
        Assert.All(choices, c => Assert.Equal(tenant, c.TenantId));
    }
}
