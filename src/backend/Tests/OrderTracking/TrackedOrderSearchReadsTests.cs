using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The order list looks the term up once a page: the orders it finds are read by their ids, with their pieces and the
/// pieces' choices, and no statement after it runs the search again.
/// </summary>
/// <remarks>
/// A search reads every order of the tenant that the other filters leave, and each piece of the ones its name and numbers
/// do not answer — on PROD about 8,500 pages a statement. Read as one query split in three, the page, its pieces and
/// their choices each ran it again, and the count a fourth time.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TrackedOrderSearchReadsTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Three orders: two of Emel Acemi's, each a necklace in 60 cm with letters on it, and one of Berfin Ay's.</summary>
    private async Task<FakeCurrentUser> TenantAsync()
    {
        var user = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(user);
        db.TrackedOrders.AddRange(
            Order(1, "Emel Acemi", "H-A-H"),
            Order(2, "Berfin Ay", "M P A"),
            Order(3, "Emel Acemi", "N, K, C")
        );
        await db.SaveChangesAsync();
        return user;
    }

    private static TrackedOrder Order(int number, string customer, string letters) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddHours(-number),
                new OrderCustomer(customer, "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [
                    new OrderLineDraft(
                        null,
                        null,
                        "Harfli Kolye",
                        null,
                        1,
                        1000m,
                        new LineAttributes(letters, [new LineChoice(LineField.Size, "Zincir Boyu", "60 cm")])
                    ),
                ],
                1,
                Now
            )
            .Value;

    /// <summary>The statements that looked the term up among the tenant's orders.</summary>
    private static List<SentStatement> Searches(StatementSpy spy) =>
        [.. spy.Sent.Where(s => s.Sql.Contains("[CustomerSearchKey] LIKE", StringComparison.Ordinal))];

    private async Task<(PaginatedList<TrackedOrderListItemDto> Page, StatementSpy Spy)> ListAsync(
        FakeCurrentUser tenant,
        GetTrackedOrdersQuery query
    )
    {
        var spy = new StatementSpy();
        await using var read = fixture.CreateContext(tenant, spy);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            query,
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return (page.Value, spy);
    }

    /// <summary>
    /// A page the search does not fill is its every match: the term is looked up once, and the page's orders, pieces and
    /// choices are read by their ids.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASearchPage_LooksTheTermUpOnce()
    {
        var tenant = await TenantAsync();

        var (page, spy) = await ListAsync(tenant, new GetTrackedOrdersQuery { SearchTerm = "acemi", PageSize = 25 });

        Assert.Equal([1, 3], page.Items.Select(o => o.Number).Order());
        Assert.Equal(2, page.TotalCount);
        Assert.All(page.Items, o => Assert.Equal("60 cm", Assert.Single(Assert.Single(o.Lines).Choices).Value));
        var search = Assert.Single(Searches(spy));
        Assert.DoesNotContain("[TrackedOrderLineChoices]", search.Sql, StringComparison.Ordinal);
    }

    /// <summary>
    /// A short page after the first is the last, and the full pages before it count too: 55 orders by 25 a page leave 5
    /// on the third, and the total is 55 in 3 pages, told without a count.
    /// </summary>
    [RequiresDockerFact]
    public async Task AShortPageAfterTheFirst_KeepsTheWholeTotal()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenant))
        {
            db.TrackedOrders.AddRange(Enumerable.Range(1, 55).Select(n => Order(n, "Emel Acemi", "H-A-H")));
            await db.SaveChangesAsync();
        }

        var (page, spy) = await ListAsync(
            tenant,
            new GetTrackedOrdersQuery
            {
                SearchTerm = "acemi",
                PageNumber = 3,
                PageSize = 25,
            }
        );

        Assert.Equal([51, 52, 53, 54, 55], page.Items.Select(o => o.Number));
        Assert.Equal(55, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.Single(Searches(spy));
    }

    /// <summary>
    /// A page the search fills, or one past its end, does not tell how many there are: the count looks the term up a
    /// second time, and nothing else does.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData(1, new[] { 1 })]
    [InlineData(5, new int[0])]
    public async Task APageThatDoesNotTellTheTotal_IsCounted(int pageNumber, int[] numbers)
    {
        var tenant = await TenantAsync();

        var (page, spy) = await ListAsync(
            tenant,
            new GetTrackedOrdersQuery
            {
                SearchTerm = "acemi",
                PageNumber = pageNumber,
                PageSize = 1,
            }
        );

        Assert.Equal(numbers, page.Items.Select(o => o.Number));
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, Searches(spy).Count);
        Assert.All(
            Searches(spy),
            s => Assert.DoesNotContain("[TrackedOrderLineChoices]", s.Sql, StringComparison.Ordinal)
        );
    }
}
