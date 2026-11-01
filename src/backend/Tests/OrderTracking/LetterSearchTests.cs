using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Harflerle": the list finds a letter necklace by its letters in any order. Letters the term leaves out may be on the
/// piece; a piece of exactly the term's letters comes first.
/// </summary>
/// <remarks>
/// The tenant's orders, newest first by number (#1 is the newest): #1 "İ+R+E+M+SONSUZ+BOŞ KALP" (eimr), #2 "M R E İ A"
/// (aeimr), #3 "Y büyük E S küçük" (esy), #4 "A+A+B" (aab), #5 "A B" (ab), #6 a bracelet "K L" and a necklace "E,İ,M,R"
/// (kl, eimr), #7 "İ I" (ii), #8 "R+İ+M+E+R" (eimrr) and #9 "irem", a name, so no charms. Another tenant has "İ R E M".
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class LetterSearchTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 9, 0, 0, TimeSpan.Zero);

    private sealed record Seeded(FakeCurrentUser User, int Kolye, int Bileklik);

    private async Task<Seeded> TenantAsync()
    {
        var user = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(user);
        var kolye = OrderProductKind.Create("Kolye", 1);
        var bileklik = OrderProductKind.Create("Bileklik", 2);
        db.OrderProductKinds.AddRange(kolye, bileklik);
        await db.SaveChangesAsync();

        var necklace = Product("Aile Kolyesi", kolye.Id);
        var bracelet = Product("Harfli Bileklik", bileklik.Id);
        db.OrderCatalogProducts.AddRange(necklace, bracelet);
        await db.SaveChangesAsync();

        db.TrackedOrders.AddRange(
            Order(1, Piece(necklace, "İ+R+E+M+SONSUZ+BOŞ KALP")),
            Order(2, Piece(necklace, "M R E İ A")),
            Order(3, Piece(necklace, "Y büyük E S küçük")),
            Order(4, Piece(necklace, "A+A+B")),
            Order(5, Piece(necklace, "A B")),
            Order(6, Piece(bracelet, "K L"), Piece(necklace, "E,İ,M,R")),
            Order(7, Piece(necklace, "İ I")),
            Order(8, Piece(necklace, "R+İ+M+E+R")),
            Order(9, Piece(necklace, "irem"))
        );
        await db.SaveChangesAsync();

        var other = FakeCurrentUser.ATenant();
        await using var theirs = fixture.CreateContext(other);
        theirs.TrackedOrders.Add(Order(1, new OrderLineDraft(null, null, "Kolye", null, 1, 1000m, new("İ R E M"))));
        await theirs.SaveChangesAsync();

        return new Seeded(user, kolye.Id, bileklik.Id);
    }

    private static OrderCatalogProduct Product(string name, int kindId)
    {
        var product = OrderCatalogProduct.FromChannel(name);
        product.TakeChannel(name, null, 1000m, null, true, []);
        product.Classify(kindId, [], CatalogFulfilment.Stock);
        return product;
    }

    private static OrderLineDraft Piece(OrderCatalogProduct product, string written) =>
        new(product.Id, null, product.Name, null, 1, 1000m, new LineAttributes(written));

    private static TrackedOrder Order(int number, params OrderLineDraft[] lines) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddHours(-number),
                new OrderCustomer("Emel Acemi", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                lines,
                1,
                Now
            )
            .Value;

    private static GetTrackedOrdersQuery Letters(string term) =>
        new() { SearchTerm = term, SearchIn = OrderSearchScope.Letters };

    private async Task<PaginatedList<TrackedOrderListItemDto>> PageAsync(
        FakeCurrentUser user,
        GetTrackedOrdersQuery query,
        StatementSpy? spy = null
    )
    {
        await using var read = spy is null ? fixture.CreateContext(user) : fixture.CreateContext(user, spy);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            query,
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return page.Value;
    }

    /// <summary>The numbers of the orders found, as the list puts them: "1,6,2".</summary>
    private async Task<string> NumbersAsync(Seeded tenant, GetTrackedOrdersQuery query) =>
        string.Join(',', (await PageAsync(tenant.User, query)).Items.Select(o => o.Number));

    /// <summary>The letters in any order find the same orders, the exact set first, then those holding more.</summary>
    [RequiresDockerTheory]
    [InlineData("mire")]
    [InlineData("eimr")]
    [InlineData("rime")]
    [InlineData("E-İ M R")]
    [InlineData("R İ M E")]
    public async Task TheLettersInAnyOrder_FindTheExactSetFirst(string term)
    {
        var tenant = await TenantAsync();

        Assert.Equal("1,6,2,8", await NumbersAsync(tenant, Letters(term)));
    }

    /// <summary>
    /// A piece is found when it holds each of the term's letters as often as the term does. Letters left out of the term
    /// may be on it: "em" finds every piece holding an e and an m. A letter typed twice must be on it twice; once typed,
    /// once is enough.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData("em", "1,2,6,8")]
    [InlineData("mir", "1,2,6,8")]
    [InlineData("ea", "2")]
    [InlineData("es", "3")]
    [InlineData("ŞEY", "3")]
    [InlineData("aab", "4")]
    [InlineData("aba", "4")]
    [InlineData("ab", "5,4")]
    [InlineData("aa", "4")]
    [InlineData("aaa", "")]
    [InlineData("rr", "8")]
    [InlineData("mirer", "8")]
    [InlineData("e_m%", "1,2,6,8")]
    [InlineData("[a]_b^", "5,4")]
    public async Task APiece_HoldingTheLettersAsOften_IsFound(string term, string numbers)
    {
        var tenant = await TenantAsync();

        Assert.Equal(numbers, await NumbersAsync(tenant, Letters(term)));
    }

    /// <summary>İ, I, ı and i are one letter, as on every search box of the panel: two of them are #7's "İ I" alone.</summary>
    [RequiresDockerTheory]
    [InlineData("ıI")]
    [InlineData("İi")]
    [InlineData("ii")]
    public async Task TurkishLetters_AreFoundWithOrWithoutTheirMarks(string term)
    {
        var tenant = await TenantAsync();

        Assert.Equal("7", await NumbersAsync(tenant, Letters(term)));
    }

    [RequiresDockerFact]
    public async Task LettersNoPieceHolds_FindNothing()
    {
        var tenant = await TenantAsync();

        Assert.Equal("", await NumbersAsync(tenant, Letters("xq")));
        Assert.Equal(0, (await PageAsync(tenant.User, Letters("xq"))).TotalCount);
    }

    /// <summary>
    /// The other modes read as before: "irem" is a substring of #1's writing and #9's name, and "mire" a substring of none;
    /// by letters, #9's name holds no charm.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheOtherModes_AreUnchanged()
    {
        var tenant = await TenantAsync();

        Assert.Equal("1,9", await NumbersAsync(tenant, new() { SearchTerm = "irem" }));
        Assert.Equal(
            "1,9",
            await NumbersAsync(tenant, new() { SearchTerm = "irem", SearchIn = OrderSearchScope.Personalization })
        );
        Assert.Equal("", await NumbersAsync(tenant, new() { SearchTerm = "mire" }));
        Assert.Equal("1,6,2,8", await NumbersAsync(tenant, Letters("irem")));
    }

    /// <summary>The letters are looked for on the piece the filters chose: the bracelet beside #6's necklace holds none.</summary>
    [RequiresDockerFact]
    public async Task TheLetters_AreLookedForOnThePieceTheFiltersChose()
    {
        var tenant = await TenantAsync();

        Assert.Equal("", await NumbersAsync(tenant, Letters("mire") with { ProductKindId = tenant.Bileklik }));
        Assert.Equal("6", await NumbersAsync(tenant, Letters("kl") with { ProductKindId = tenant.Bileklik }));
        Assert.Equal("1,6,2,8", await NumbersAsync(tenant, Letters("mire") with { ProductKindId = tenant.Kolye }));
    }

    /// <summary>
    /// The exact set is looked for on the piece the filters chose, as the letters are. #1's bracelet reads exactly "E M"
    /// and its necklace "E M A" only holds the letters; #2's necklace reads exactly "M E". With "Kolye" picked #2's
    /// necklace is the exact set and comes first, though #1 is newer; with "Bileklik" picked #1's bracelet is.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheExactSet_IsLookedForOnThePieceTheFiltersChose()
    {
        var user = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(user))
        {
            var kolye = OrderProductKind.Create("Kolye", 1);
            var bileklik = OrderProductKind.Create("Bileklik", 2);
            db.OrderProductKinds.AddRange(kolye, bileklik);
            await db.SaveChangesAsync();
            var necklace = Product("Aile Kolyesi", kolye.Id);
            var bracelet = Product("Harfli Bileklik", bileklik.Id);
            db.OrderCatalogProducts.AddRange(necklace, bracelet);
            await db.SaveChangesAsync();
            db.TrackedOrders.AddRange(
                Order(1, Piece(necklace, "E M A"), Piece(bracelet, "E M")),
                Order(2, Piece(necklace, "M E"))
            );
            await db.SaveChangesAsync();

            var tenant = new Seeded(user, kolye.Id, bileklik.Id);
            Assert.Equal("1,2", await NumbersAsync(tenant, Letters("em")));
            Assert.Equal("2,1", await NumbersAsync(tenant, Letters("em") with { ProductKindId = kolye.Id }));
            Assert.Equal("1", await NumbersAsync(tenant, Letters("em") with { ProductKindId = bileklik.Id }));
        }
    }

    /// <summary>The row leads with the piece the letters found, marked; the order's other pieces follow.</summary>
    [RequiresDockerFact]
    public async Task ThePieceTheLettersFound_LeadsItsRow()
    {
        var tenant = await TenantAsync();

        var six = Assert.Single((await PageAsync(tenant.User, Letters("mire"))).Items, o => o.Number == 6);

        Assert.Equal(["E,İ,M,R", "K L"], six.Lines.Select(l => l.Personalization));
        Assert.Equal([true, false], six.Lines.Select(l => l.IsMatch));
    }

    /// <summary>A chosen sort runs within each group: the exact set still first.</summary>
    [RequiresDockerTheory]
    [InlineData("number asc", "1,6,2,8")]
    [InlineData("number desc", "6,1,8,2")]
    public async Task AChosenSort_RunsWithinEachGroup(string sort, string numbers)
    {
        var tenant = await TenantAsync();

        Assert.Equal(numbers, await NumbersAsync(tenant, Letters("mire") with { OrderBy = sort }));
    }

    /// <summary>Page by page the order is the same, nothing twice and nothing skipped, and every page counts them all.</summary>
    [RequiresDockerFact]
    public async Task ThePages_AreOneStableOrder()
    {
        var tenant = await TenantAsync();

        var pages = new List<PaginatedList<TrackedOrderListItemDto>>();
        for (var page = 1; page <= 5; page++)
            pages.Add(await PageAsync(tenant.User, Letters("mire") with { PageNumber = page, PageSize = 1 }));

        Assert.Equal("1,6,2,8", string.Join(',', pages.SelectMany(p => p.Items).Select(o => o.Number)));
        Assert.All(pages, p => Assert.Equal(4, p.TotalCount));
    }

    /// <summary>The Excel holds what the list shows, in its order.</summary>
    [RequiresDockerFact]
    public async Task TheExcel_FollowsTheList()
    {
        var tenant = await TenantAsync();
        var sheet = new SheetCells();
        await using var read = fixture.CreateContext(tenant.User);

        var exported = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            sheet,
            sheet
        ).Handle(
            new ExportTrackedOrdersQuery { SearchTerm = "rime", SearchIn = OrderSearchScope.Letters },
            CancellationToken.None
        );

        Assert.True(exported.IsSuccess);
        Assert.Equal(
            "1,6,2,8",
            string.Join(',', sheet.Rows.Select(r => Convert.ToInt32(r["Export.OrderTracking.Number"])).Distinct())
        );
    }

    /// <summary>Another tenant's "İ R E M" is never found, and theirs find only theirs.</summary>
    [RequiresDockerFact]
    public async Task AnotherTenantsPieces_AreNeverFound()
    {
        var tenant = await TenantAsync();
        var page = await PageAsync(tenant.User, Letters("mire"));

        Assert.Equal(4, page.TotalCount);
        Assert.DoesNotContain(page.Items, o => o.Lines.Any(l => l.Personalization == "İ R E M"));

        var other = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(other))
        {
            db.TrackedOrders.Add(Order(3, new OrderLineDraft(null, null, "Kolye", null, 1, 1000m, new("M+İ+R+E"))));
            await db.SaveChangesAsync();
        }
        var theirs = await PageAsync(other, Letters("mire"));
        Assert.Equal("M+İ+R+E", Assert.Single(Assert.Single(theirs.Items).Lines).Personalization);
    }

    /// <summary>
    /// A page of a letters search looks the letters up once, in the statement that takes the page's ids and ranks the
    /// exact set first; the page's orders are read by those ids, and the pieces the letters found among them.
    /// </summary>
    [RequiresDockerFact]
    public async Task ALettersPage_LooksTheLettersUpOnce()
    {
        var tenant = await TenantAsync();
        var spy = new StatementSpy();

        var page = await PageAsync(tenant.User, Letters("mire") with { PageSize = 25 }, spy);

        Assert.Equal(4, page.TotalCount);
        var searches = spy.Sent.Where(s => s.Sql.Contains("[LetterKey] LIKE", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, searches.Count);
        var ids = Assert.Single(searches, s => s.Sql.Contains("OFFSET", StringComparison.Ordinal));
        var orderBy = ids.Sql[ids.Sql.LastIndexOf("ORDER BY", StringComparison.Ordinal)..];
        Assert.True(
            orderBy.IndexOf("[LetterKey] =", StringComparison.Ordinal) is var exact and >= 0
                && exact < orderBy.IndexOf("[OrderedAt]", StringComparison.Ordinal),
            orderBy
        );
        Assert.Contains("%e%i%m%r%", ids.Parameters.Values);
        Assert.Contains("eimr", ids.Parameters.Values);
        var marked = Assert.Single(searches, s => s != ids);
        Assert.DoesNotContain("OFFSET", marked.Sql, StringComparison.Ordinal);
        // A page the search does not fill tells its total: no count looks the letters up again.
        Assert.DoesNotContain(searches, s => s.Sql.Contains("COUNT(", StringComparison.Ordinal));
    }

    /// <summary>An export builder that keeps each row's cells under their headers, and builds nothing.</summary>
    private sealed class SheetCells : IExportBuilder
    {
        public List<Dictionary<string, object?>> Rows { get; } = [];

        public byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns)
        {
            Rows.AddRange(rows.Select(r => columns.ToDictionary(c => c.Header, c => c.Selector(r))));
            return [];
        }
    }
}

/// <summary>"Harflerle" needs two letters at least, on the list and on its Excel alike; the other modes are unchanged.</summary>
public class LetterSearchValidationTests
{
    private static readonly GetTrackedOrdersQueryValidator List = new(new FakeLocalizer());
    private static readonly ExportTrackedOrdersQueryValidator Sheet = new(new FakeLocalizer());

    [Theory]
    [InlineData("e")]
    [InlineData("e 1")]
    [InlineData("12")]
    [InlineData("")]
    [InlineData(null)]
    public void FewerThanTwoLetters_AreRefused(string? term)
    {
        List.TestValidate(new GetTrackedOrdersQuery { SearchTerm = term, SearchIn = OrderSearchScope.Letters })
            .ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorMessage("Validation.OrderTracking.Letters.TooFew");
        Sheet
            .TestValidate(new ExportTrackedOrdersQuery { SearchTerm = term, SearchIn = OrderSearchScope.Letters })
            .ShouldHaveValidationErrorFor(x => x.SearchTerm)
            .WithErrorMessage("Validation.OrderTracking.Letters.TooFew");
    }

    [Theory]
    [InlineData("em")]
    [InlineData("e-m")]
    [InlineData("İı")]
    public void TwoLetters_AreTaken(string term)
    {
        List.TestValidate(new GetTrackedOrdersQuery { SearchTerm = term, SearchIn = OrderSearchScope.Letters })
            .ShouldNotHaveAnyValidationErrors();
        Sheet
            .TestValidate(new ExportTrackedOrdersQuery { SearchTerm = term, SearchIn = OrderSearchScope.Letters })
            .ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>One letter is still a search everywhere else.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(OrderSearchScope.Everywhere)]
    [InlineData(OrderSearchScope.Personalization)]
    public void OneLetter_IsASearchInTheOtherModes(OrderSearchScope? scope) =>
        List.TestValidate(new GetTrackedOrdersQuery { SearchTerm = "e", SearchIn = scope })
            .ShouldNotHaveAnyValidationErrors();
}
