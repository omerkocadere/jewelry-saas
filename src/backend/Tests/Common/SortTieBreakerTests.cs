using System.Linq.Dynamic.Core.Exceptions;
using System.Text.RegularExpressions;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.GetCuration;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Counterparties.Crm.GetCounterpartyNotes;
using KuyumSmart.Application.CurrentAccounts.GetBalances;
using KuyumSmart.Application.Products.GetProducts;
using KuyumSmart.Application.Users.GetAll;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A list sorted by the order the client asked for is a total order: the id ends the sort, in the direction
/// the sort runs, unless the sort already names it. (Which orders a client may ask for is
/// <c>SortColumnsTests</c>'.)
/// </summary>
/// <remarks>
/// <para>What this guards is a page boundary. Rows that tie on every key the user sorted by come back in
/// whatever order the server likes, and not the same one twice — <c>OFFSET … FETCH</c> then repeats a row on
/// the next page and drops another. It was found on the product list, newest first, where rows that share a
/// <c>Created</c> came back in one order from one server and another from the next.</para>
///
/// <para>Half in memory, where the order itself can be read; half as the SQL EF emits, because the rule is
/// only worth anything if it reaches the <c>ORDER BY</c> — and there a key named twice is an error on the
/// server, not a tie.</para>
/// </remarks>
public partial class SortTieBreakerTests
{
    private sealed record Row(int Id, string Name, int Weight);

    /// <summary>A projection that carries no id of its own: one row a product.</summary>
    private sealed record Counted(int ProductId, string Code);

    /// <summary>Three that share a name, two of them a weight too.</summary>
    private static readonly Row[] Rows = [new(3, "a", 7), new(4, "b", 5), new(2, "a", 5), new(1, "a", 5)];

    private static readonly SortColumns RowColumns = SortColumns.Of("Name", "Weight");

    private static readonly SortColumns CountedColumns = SortColumns.Of("Code");

    private static int[] Ids(string sort) => [.. Rows.AsQueryable().OrderBy(sort, RowColumns).Select(row => row.Id)];

    [Fact]
    public void RowsThatTie_ComeInTheOrderOfTheirIds() => Assert.Equal([1, 2, 3, 4], Ids("Name"));

    /// <summary>Read the other way round, the list is its exact mirror — the ties with it.</summary>
    [Fact]
    public void ADescendingSort_BreaksItsTiesDescending() => Assert.Equal([4, 3, 2, 1], Ids("Name desc"));

    [Theory]
    [InlineData("Name, Weight desc", new[] { 3, 2, 1, 4 })]
    [InlineData("Name desc, Weight", new[] { 4, 1, 2, 3 })]
    public void ASortOfSeveralKeys_BreaksItsTiesTheWayItsLastKeyRuns(string sort, int[] expected) =>
        Assert.Equal(expected, Ids(sort));

    [Fact]
    public void AProjectionWithNoId_NamesTheColumnThatTellsItsRowsApart()
    {
        Counted[] rows = [new(9, "x"), new(7, "x"), new(8, "x")];

        var sorted = rows.AsQueryable().OrderBy("Code desc", CountedColumns, nameof(Counted.ProductId));

        Assert.Equal([9, 8, 7], sorted.Select(row => row.ProductId));
    }

    /// <summary>
    /// Loud, and on the first request: a list sorted from the client with nothing to tell two rows apart is
    /// not a list that can be paged, and silently leaving the ties in would bring the bug back.
    /// </summary>
    [Fact]
    public void AProjectionWithNoUniqueColumnNamed_IsRefused()
    {
        Counted[] rows = [new(9, "x")];

        Assert.Throws<ParseException>(() => rows.AsQueryable().OrderBy("Code", CountedColumns));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void NoSortAtAll_LeavesTheQueryAsItWas(string? sort)
    {
        var rows = Rows.AsQueryable();

        Assert.Same(rows, rows.OrderBy(sort, RowColumns));
    }

    // ── What reaches the server ───────────────────────────────────────────────

    private const string OrderBy = "ORDER BY ";

    [GeneratedRegex(@"\[\w+\]\.")]
    private static partial Regex TableAlias();

    /// <summary>The keys of the query's ORDER BY — its last, and its only one — without the table aliases EF chose.</summary>
    private static string SortKeys(IQueryable query)
    {
        var sql = query.ToQueryString();
        var keys = sql[(sql.LastIndexOf(OrderBy, StringComparison.Ordinal) + OrderBy.Length)..];

        return TableAlias().Replace(keys, string.Empty).Trim();
    }

    /// <summary>The product list as it opens: the case it was found on.</summary>
    [Fact]
    public void NewestFirst_EndsInTheIdDescending()
    {
        using var db = ModelOnlyContext.Create();

        Assert.Equal(
            "[Created] DESC, [Id] DESC",
            SortKeys(db.Products.OrderBy("created desc", GetProductsQuery.Sorts))
        );
    }

    [Fact]
    public void AnAscendingSort_EndsInTheIdAscending()
    {
        using var db = ModelOnlyContext.Create();

        Assert.Equal(
            "[FirstName], [LastName], [Id]",
            SortKeys(db.Users.OrderBy("firstName, lastName", GetAllUsersQuery.Sorts))
        );
    }

    /// <summary>
    /// A key named twice is not a tie-breaker, and the caller who sorted by the id — or ended a default with
    /// it, as the curation list does — already has a total order.
    /// </summary>
    [Theory]
    [InlineData("Id desc", "[Id] DESC")]
    [InlineData("id", "[Id]")]
    [InlineData("SortOrder, Id", "[SortOrder], [Id]")]
    [InlineData("Id, SortOrder desc", "[Id], [SortOrder] DESC")]
    public void ASortThatNamesTheId_IsLeftAsItIs(string sort, string expected)
    {
        using var db = ModelOnlyContext.Create();

        Assert.Equal(
            expected,
            SortKeys(db.AiStudioInspirations.OrderBy(sort, GetAiStudioInspirationsForCurationQuery.Sorts))
        );
    }

    /// <summary>Another table's id says nothing about which of two products comes first.</summary>
    [Fact]
    public void AnotherTablesColumn_IsNotTheRowsOwnId()
    {
        using var db = ModelOnlyContext.Create();

        Assert.Equal(
            "[Name] DESC, [Id] DESC",
            SortKeys(db.Products.OrderBy("categoryName desc", GetProductsQuery.Sorts))
        );
    }

    /// <summary>
    /// The one product sort written in LINQ — the price is an expression, not a column — ends the same way.
    /// </summary>
    [Theory]
    [InlineData(false, "[Id]")]
    [InlineData(true, "[Id] DESC")]
    public void TheProductListByPrice_EndsInTheId_TheWayThePriceRuns(bool descending, string lastKey)
    {
        using var db = ModelOnlyContext.Create();
        var price = GetProductsQueryHandler.PriceSortExpression(1m, 1m, 1m, 1m, 1m);

        var keys = SortKeys(GetProductsQueryHandler.SortedByPrice(db.Products, price, descending));

        Assert.EndsWith($", {lastKey}", keys);
    }

    /// <summary>
    /// The call list is sorted by a balance and then a name, and a tenant's book is full of cards that owe
    /// nothing; two of them called Ahmet Yılmaz tie on both.
    /// </summary>
    [Fact]
    public void TheCallList_EndsInTheAccountsId()
    {
        using var db = ModelOnlyContext.Create();

        var keys = SortKeys(GetCurrentAccountBalancesQueryHandler.CallList(db.CurrentAccounts, SettlementUnit.TRY));

        Assert.EndsWith(" DESC, [FullName], [Id]", keys);
    }

    /// <summary>Notes entered together carry one timestamp; the later of them is still the first read.</summary>
    [Fact]
    public void ACardsNotes_NewestFirst_EndInTheIdDescending()
    {
        using var db = ModelOnlyContext.Create();

        Assert.Equal(
            "[Created] DESC, [Id] DESC",
            SortKeys(GetCounterpartyNotesQueryHandler.NewestFirst(db.CounterpartyNotes))
        );
    }
}
