using KuyumSmart.Application.AiStudio.Credits.GetLedger;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Get;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.GetCuration;
using KuyumSmart.Application.AiStudio.Studio.Library;
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Counterparties.GetCounterparties;
using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Application.InventoryStocks.GetInventoryScanProducts;
using KuyumSmart.Application.InventoryStocks.GetInventoryStocks;
using KuyumSmart.Application.Products.GetDeletedProducts;
using KuyumSmart.Application.Products.GetProducts;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSoldItems;
using KuyumSmart.Application.Tenants.GetAll;
using KuyumSmart.Application.Transfers.GetList;
using KuyumSmart.Application.Users.GetAll;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Transfers;
using KuyumSmart.Tests.TestSupport;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A list is sorted only by a column it offers the caller. The order used to be the client's text handed to
/// Dynamic LINQ as it came, which sorts by any expression over any column of the row.
/// </summary>
/// <remarks>
/// The bug this pins, as it was read off a running server: a counter seller, from whom the product list
/// withholds the cost, the workmanship and the margin, asked for <c>OrderBy=FixedCost desc</c> and got the
/// pieces ranked by their cost — and <c>FixedCost > 1000 desc</c> answered whether one piece cost more than a
/// thousand. A redaction that leaves the order behind has redacted nothing.
/// </remarks>
public class SortColumnsTests
{
    private static readonly SortColumns Columns = SortColumns.Of(
        "code",
        ("categoryName", "Category.Name"),
        new SortColumn("price", "price", Computed: true)
    );

    // ── The grammar ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("code", "code")]
    [InlineData("CODE desc", "code desc")]
    [InlineData("  code   ASC  ", "code")]
    [InlineData("categoryName desc", "Category.Name desc")]
    [InlineData("categoryName, code desc", "Category.Name, code desc")]
    [InlineData("price desc", "price desc")]
    public void AListOfItsColumns_IsASort_InTheListsOwnPaths(string orderBy, string runs) =>
        Assert.Equal(runs, Columns.Translate(orderBy));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("fixedCost")] // a column of the row the list does not offer
    [InlineData("Category.Name")] // the path, where the list offers the name
    [InlineData("code > 5 desc")] // a comparison: the question that reads a figure out
    [InlineData("code * 2")]
    [InlineData("iif(code > 5, 0, 1)")]
    [InlineData("code.Contains(\"a\")")]
    [InlineData("code sideways")] // a direction that is neither
    [InlineData("code desc desc")]
    [InlineData("code,")] // an empty term
    [InlineData("price, code")] // a computed column sorts alone
    [InlineData("code, price desc")]
    public void AnythingElse_IsNotASort(string? orderBy) => Assert.Null(Columns.Translate(orderBy));

    [Fact]
    public void NoColumns_IsNoSortAtAll() => Assert.Null(SortColumns.None.Translate("id"));

    /// <summary>
    /// The sort helper is handed the columns with the text, and a text that is not a sort of them is a
    /// programming error by then — the gate refuses it first — never a query.
    /// </summary>
    [Fact]
    public void TheSortHelper_RunsNothingTheColumnsDoNotOffer()
    {
        var rows = Array.Empty<Product>().AsQueryable();

        Assert.Throws<ArgumentException>(() => rows.OrderBy("fixedCost desc", GetProductsQuery.Sorts));
        Assert.Throws<ArgumentException>(() => rows.OrderBy("FixedCost > 1000 desc", GetProductsQuery.SortsWithCost));
    }

    // ── The gate ──────────────────────────────────────────────────────────────

    /// <summary>A list that says nothing about its order.</summary>
    private sealed record Unsorted : QueryParamsBase, IQuery<int>;

    private static FakeCurrentUser As(string role) => new() { Role = role };

    private static async Task<bool> IsLetThroughAsync<TRequest>(TRequest request, FakeCurrentUser caller)
        where TRequest : QueryParamsBase
    {
        var ran = false;

        var result = await new SortValidationBehaviour<TRequest, Result<int>>(caller).Handle(
            request,
            _ =>
            {
                ran = true;
                return Task.FromResult(Result.Success(7));
            },
            CancellationToken.None
        );

        Assert.Equal(ran, result.IsSuccess);
        if (!ran)
            Assert.Equal(ListErrors.SortNotOffered, result.Error);

        return ran;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task AListAskedForNoOrder_IsAnswered(string? orderBy) =>
        Assert.True(await IsLetThroughAsync(new Unsorted { OrderBy = orderBy }, As(AppRoles.StoreStaff)));

    /// <summary>Closed by default: a list that declares no column has its own order and takes no other.</summary>
    [Fact]
    public async Task AListThatDeclaresNoColumn_TakesNoOrder() =>
        Assert.False(await IsLetThroughAsync(new Unsorted { OrderBy = "created desc" }, As(AppRoles.TenantAdmin)));

    /// <summary>
    /// The case it exists for. The margin, the workmanship and the cost are withheld from a counter seller, and
    /// none of them — nor a question about one — is an order the list gives them.
    /// </summary>
    [Theory]
    [InlineData("profitMargin desc")]
    [InlineData("fixedCost desc")]
    [InlineData("workmanship")]
    [InlineData("FixedCost > 1000 desc, Id")]
    [InlineData("(Workmanship * NetWeight) desc")]
    public async Task ACounterSeller_CannotOrderTheProductsByWhatTheyCost(string orderBy) =>
        Assert.False(await IsLetThroughAsync(new GetProductsQuery { OrderBy = orderBy }, As(AppRoles.StoreStaff)));

    /// <summary>Those who read the margin sort by it; the cost and the workmanship are no column of the list for anyone.</summary>
    [Theory]
    [InlineData(AppRoles.TenantAdmin, "profitMargin desc", true)]
    [InlineData(AppRoles.StockOfficer, "profitMargin", true)]
    [InlineData(AppRoles.SuperAdmin, "profitMargin desc", true)]
    [InlineData(AppRoles.TenantAdmin, "fixedCost desc", false)]
    public async Task TheMargin_IsAnOrderForThoseWhoReadIt(string role, string orderBy, bool offered) =>
        Assert.Equal(offered, await IsLetThroughAsync(new GetProductsQuery { OrderBy = orderBy }, As(role)));

    /// <summary>What a counter seller's product table can send — the price among them, each way.</summary>
    [Theory]
    [InlineData("productName asc")]
    [InlineData("categoryName desc")]
    [InlineData("price asc")]
    [InlineData("price desc")]
    [InlineData("tenantName asc")]
    [InlineData("created desc")]
    public async Task TheProductTablesHeaders_AreOrdersForACounterSeller(string orderBy) =>
        Assert.True(await IsLetThroughAsync(new GetProductsQuery { OrderBy = orderBy }, As(AppRoles.StoreStaff)));

    // ── Every column, against its row ─────────────────────────────────────────

    /// <summary>Each offered column, run as the sort the list would run — a name that is no column of the row throws here.</summary>
    private static void AssertEveryColumnSorts<TRow>(SortColumns columns, string uniqueKey = "Id")
    {
        var rows = Array.Empty<TRow>().AsQueryable();

        foreach (var column in columns.All.Where(column => !column.Computed))
        {
            Assert.Empty(rows.OrderBy($"{column.Name} desc", columns, uniqueKey));
        }
    }

    /// <summary>
    /// A column a list declares has to be a column of what it sorts, or the header that sends it is a 500. The
    /// names are the client's and the paths the row's, and nothing but this reads the two against each other.
    /// </summary>
    [Fact]
    public void EveryColumnAListOffers_IsAColumnOfItsRows()
    {
        AssertEveryColumnSorts<Product>(GetProductsQuery.SortsWithCost);
        AssertEveryColumnSorts<Product>(GetDeletedProductsQuery.Sorts);
        AssertEveryColumnSorts<Counterparty>(GetCounterpartiesQuery.Sorts);
        AssertEveryColumnSorts<InventoryStock>(GetInventoryStocksQuery.Sorts);
        AssertEveryColumnSorts<InventoryProductDto>(
            GetInventoryScanProductsQuery.Sorts,
            nameof(InventoryProductDto.ProductId)
        );
        AssertEveryColumnSorts<SoldItemDto>(GetSoldItemsQuery.Sorts);
        AssertEveryColumnSorts<Tenant>(GetAllTenantsQuery.Sorts);
        AssertEveryColumnSorts<TransferRequest>(GetTransferRequestsQuery.Sorts);
        AssertEveryColumnSorts<IUser>(GetAllUsersQuery.Sorts);
        AssertEveryColumnSorts<AiStudioInspiration>(GetAiStudioInspirationsQuery.Sorts);
        AssertEveryColumnSorts<AiStudioInspiration>(GetAiStudioInspirationsForCurationQuery.Sorts);
        AssertEveryColumnSorts<AiStudioAsset>(GetAiStudioLibraryQuery.Sorts);
        AssertEveryColumnSorts<CreditTransaction>(GetCreditLedgerQuery.Sorts);
    }
}
