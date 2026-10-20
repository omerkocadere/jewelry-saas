using System.Net;
using System.Text;
using System.Text.Json;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Infrastructure.Services.Marketplace;
using KuyumSmart.Infrastructure.Services.Marketplace.Ikas;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Marketplace;

/// <summary>
/// The ikas wire, as verified against a live store on 2026-09-30: a form-encoded client-credentials token, a
/// GraphQL endpoint that reports an expired token as HTTP 200 with <c>LOGIN_REQUIRED</c> in the body, a malformed
/// query as HTTP 400, and money as JSON floats. What must hold: a refused call is never retried more than the
/// one token refresh (ikas blocks an app whose error rate climbs), the shop's free text never becomes part of
/// the query, and nothing ikas says is turned into a 401 for our own frontend.
/// </summary>
public class IkasClientTests
{
    private const string TokenUrl = "https://api.myikas.com/api/admin/oauth/token";
    private const string GraphQlUrl = "https://api.myikas.com/api/v2/admin/graphql";

    private static readonly IkasCredentials Shop = new("client-1", "s_secret", "1:1:100");

    private static readonly IkasOrderSearch LastThreeDays = new(
        new IkasOrderPeriod(
            new DateTimeOffset(2026, 9, 27, 21, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero)
        ),
        PackageStatus: null,
        Search: null,
        Page: 1,
        PageSize: 20
    );

    private sealed class Wire(Func<HttpRequestMessage, string?, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Calls { get; } = [];

        public int TokenCalls => Calls.Count(c => c.Request.RequestUri!.AbsoluteUri == TokenUrl);

        public int GraphQlCalls => Calls.Count(c => c.Request.RequestUri!.AbsoluteUri == GraphQlUrl);

        public (HttpRequestMessage Request, string? Body) LastGraphQl =>
            Calls.Last(c => c.Request.RequestUri!.AbsoluteUri == GraphQlUrl);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Calls)
                Calls.Add((request, body));
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Token(string token = "tok-1") =>
        Json($$"""{"access_token":"{{token}}","token_type":"Bearer","expires_in":14400}""");

    private const string LoginRequired =
        """{"errors":[{"message":"LOGIN_REQUIRED","path":["listOrder"],"extensions":{"code":"LOGIN_REQUIRED"}}],"data":null}""";

    private const string OneOrder = """
        {"data":{"listOrder":{"count":96,"hasNext":true,"data":[{
          "id":"1f481dc0","orderNumber":"3926","orderedAt":1790779987111,"status":"CREATED",
          "orderPaymentStatus":"WAITING","orderPackageStatus":"UNFULFILLED","totalFinalPrice":1798.2,"currencyCode":"TRY",
          "customer":{"fullName":"Ayşe Yılmaz","email":"ayse@example.com","phone":"+905321112233"},
          "billingAddress":{"firstName":"Ayşe","lastName":"Yılmaz","company":null,"taxNumber":null},
          "invoices":[]
        }]}}}
        """;

    private static IkasOptions Options(params string[] invoiceHosts) =>
        new()
        {
            TokenUrl = TokenUrl,
            GraphQlUrl = GraphQlUrl,
            InvoiceHostSuffixes = invoiceHosts.Length > 0 ? invoiceHosts : ["myikas.com"],
        };

    private static HybridCache NewCache()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }

    /// <summary>The client as the container composes it, over one wire: its API, its search reader and its invoice files.</summary>
    private static IkasClient Build(
        Wire wire,
        IkasOptions? options = null,
        HybridCache? cache = null,
        IkasCallBudget? budget = null
    )
    {
        var settings = Microsoft.Extensions.Options.Options.Create(options ?? Options());
        var http = new HttpClient(wire);
        cache ??= NewCache();
        var api = new IkasAdminApi(
            http,
            cache,
            budget ?? new IkasCallBudget(settings),
            settings,
            NullLogger<IkasAdminApi>.Instance
        );
        return new IkasClient(
            api,
            new IkasSearchReader(api, cache, settings),
            new IkasInvoiceFiles(http, settings, NullLogger<IkasInvoiceFiles>.Instance)
        );
    }

    /// <summary>A wire that issues tokens and answers every GraphQL call with <paramref name="graphQl"/>.</summary>
    private static Wire Answering(Func<string?, HttpResponseMessage> graphQl) =>
        new((request, body) => request.RequestUri!.AbsoluteUri == TokenUrl ? Token() : graphQl(body));

    // ─── token ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheToken_IsAFormEncodedClientCredentialsGrant()
    {
        var wire = Answering(_ => Json(OneOrder));

        await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        var (request, body) = wire.Calls.First(c => c.Request.RequestUri!.AbsoluteUri == TokenUrl);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("application/x-www-form-urlencoded", request.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("grant_type=client_credentials&client_id=client-1&client_secret=s_secret", body);
    }

    [Fact]
    public async Task TwoCalls_ShareOneToken()
    {
        var wire = Answering(_ => Json(OneOrder));
        var client = Build(wire);

        await client.ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);
        await client.ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(1, wire.TokenCalls);
    }

    [Fact]
    public async Task NewCredentials_NeverReuseTheOldToken()
    {
        var wire = Answering(_ => Json(OneOrder));
        var client = Build(wire);

        await client.ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);
        await client.ListOrdersAsync(Shop with { CacheScope = "1:1:200" }, LastThreeDays, CancellationToken.None);

        Assert.Equal(2, wire.TokenCalls);
    }

    [Fact]
    public async Task ARefusedTokenRequest_IsCredentialsRejected_NeverA401()
    {
        var wire = new Wire(
            (request, _) =>
                request.RequestUri!.AbsoluteUri == TokenUrl
                    ? Json("""{"error":"invalid_client"}""", HttpStatusCode.Unauthorized)
                    : Json(OneOrder)
        );

        var result = await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.CredentialsRejected, result.Error);
        Assert.Equal(0, wire.GraphQlCalls);
    }

    // ─── the query ────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheQuery_CarriesTheBearer_AndTheShopsTextOnlyAsAVariable()
    {
        var wire = Answering(_ => Json(OneOrder));

        // One word, so it reaches ikas whole: a space would split it into words, each its own search.
        await Build(wire).ListOrdersAsync(Shop, LastThreeDays with { Search = "3925\"}}){" }, CancellationToken.None);

        var (request, body) = wire.LastGraphQl;
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal("tok-1", request.Headers.Authorization.Parameter);

        using var json = JsonDocument.Parse(body!);
        Assert.DoesNotContain("3925", json.RootElement.GetProperty("query").GetString());
        Assert.Equal("3925\"}}){", json.RootElement.GetProperty("variables").GetProperty("search").GetString());
    }

    [Fact]
    public async Task TheDayRange_TravelsAsEpochMilliseconds_HalfOpen()
    {
        var wire = Answering(_ => Json(OneOrder));

        await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        using var json = JsonDocument.Parse(wire.LastGraphQl.Body!);
        var orderedAt = json.RootElement.GetProperty("variables").GetProperty("orderedAt");
        Assert.Equal(LastThreeDays.Period!.From.ToUnixTimeMilliseconds(), orderedAt.GetProperty("gte").GetInt64());
        Assert.Equal(LastThreeDays.Period.To.ToUnixTimeMilliseconds(), orderedAt.GetProperty("lt").GetInt64());
        Assert.False(orderedAt.TryGetProperty("lte", out _));
    }

    [Fact]
    public async Task ASearchOverEveryDay_AsksIkasWithNoDays()
    {
        var wire = Answering(_ => Json(OneOrder));

        await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Period = null, Search = "4155" }, CancellationToken.None);

        using var json = JsonDocument.Parse(wire.LastGraphQl.Body!);
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("variables").GetProperty("orderedAt").ValueKind);
    }

    // "##" is a search the screen sends with no days: asked as a plain list, it would be every order the shop has.
    [Fact]
    public async Task ASearchWithNothingToLookFor_FindsNothing_AndAsksIkasNothing()
    {
        var wire = Answering(_ => Json(OneOrder));

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Period = null, Search = "# #" }, CancellationToken.None);

        Assert.Empty(result.Value.Items);
        Assert.Equal(0, result.Value.TotalCount);
        Assert.Equal(0, wire.GraphQlCalls);
    }

    [Fact]
    public async Task APackageStatus_IsSentAsAnEnumFilter_AndNoneAsNull()
    {
        var wire = Answering(_ => Json(OneOrder));
        var client = Build(wire);

        await client.ListOrdersAsync(Shop, LastThreeDays with { PackageStatus = "DELIVERED" }, CancellationToken.None);
        using (var json = JsonDocument.Parse(wire.LastGraphQl.Body!))
            Assert.Equal(
                "DELIVERED",
                json.RootElement.GetProperty("variables")
                    .GetProperty("orderPackageStatus")
                    .GetProperty("eq")
                    .GetString()
            );

        await client.ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);
        using (var json = JsonDocument.Parse(wire.LastGraphQl.Body!))
            Assert.Equal(
                JsonValueKind.Null,
                json.RootElement.GetProperty("variables").GetProperty("orderPackageStatus").ValueKind
            );
    }

    [Fact]
    public async Task AnOrder_IsMapped_WithItsInstantItsMoneyAndItsBillingName()
    {
        var result = await Build(Answering(_ => Json(OneOrder)))
            .ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        var page = result.Value;
        Assert.Equal(96, page.TotalCount);
        var order = Assert.Single(page.Items);
        Assert.Equal("3926", order.OrderNumber);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1790779987111), order.OrderedAt);
        Assert.Equal(1798.2m, order.TotalFinalPrice);
        Assert.Equal("Ayşe Yılmaz", order.CustomerName);
        Assert.Equal(("+905321112233", "ayse@example.com"), (order.CustomerPhone, order.CustomerEmail));
        Assert.False(order.IsCorporate);
        Assert.Equal(0, order.InvoiceCount);
    }

    [Fact]
    public async Task ACompanyWithATaxNumber_IsNamedByTheCompany_AndCountsAsCorporate()
    {
        var corporate = OneOrder
            .Replace("\"company\":null", "\"company\":\"Maryle Ltd\"")
            .Replace("\"taxNumber\":null", "\"taxNumber\":\"1234567890\"")
            .Replace("\"invoices\":[]", "\"invoices\":[{\"id\":\"inv-1\"}]");

        var order = Assert.Single(
            (await Build(Answering(_ => Json(corporate))).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None))
                .Value
                .Items
        );

        Assert.Equal("Maryle Ltd", order.CustomerName);
        Assert.True(order.IsCorporate);
        Assert.Equal(1, order.InvoiceCount);
    }

    // ─── the search box ───────────────────────────────────────────────────────

    /// <summary>Orders newest first, as ikas sorts them; each name is the billing name ikas holds.</summary>
    private static string Orders(params (string Number, string FirstName, string LastName, long OrderedAt)[] orders) =>
        OrdersPage(hasNext: false, orders);

    /// <summary>An order as a list page carries it, with the contact ikas's search also reads.</summary>
    private sealed record Listed(
        string Number,
        string FirstName,
        string LastName,
        long OrderedAt,
        string? Email = null,
        string? Phone = null
    );

    /// <summary>One page of orders, newest first, out of <paramref name="count"/> ikas holds for the question.</summary>
    private static string ListedPage(int count, bool hasNext, params Listed[] orders)
    {
        var data = orders.Select(o => new
        {
            id = "id-" + o.Number,
            orderNumber = o.Number,
            orderedAt = o.OrderedAt,
            status = "CREATED",
            orderPaymentStatus = "PAID",
            orderPackageStatus = "UNFULFILLED",
            totalFinalPrice = 100,
            currencyCode = "TRY",
            customer = new
            {
                fullName = $"{o.FirstName} {o.LastName}",
                email = o.Email,
                phone = o.Phone,
            },
            billingAddress = new
            {
                firstName = o.FirstName,
                lastName = o.LastName,
                company = (string?)null,
                taxNumber = (string?)null,
            },
            invoices = Array.Empty<object>(),
        });
        return JsonSerializer.Serialize(
            new
            {
                data = new
                {
                    listOrder = new
                    {
                        count,
                        hasNext,
                        data,
                    },
                },
            }
        );
    }

    /// <summary>One page of <see cref="Orders"/>, saying whether ikas holds another after it.</summary>
    private static string OrdersPage(
        bool hasNext,
        params (string Number, string FirstName, string LastName, long OrderedAt)[] orders
    )
    {
        var data = orders.Select(o => new
        {
            id = "id-" + o.Number,
            orderNumber = o.Number,
            orderedAt = o.OrderedAt,
            status = "CREATED",
            orderPaymentStatus = "PAID",
            orderPackageStatus = "UNFULFILLED",
            totalFinalPrice = 100,
            currencyCode = "TRY",
            customer = new { fullName = $"{o.FirstName} {o.LastName}" },
            billingAddress = new
            {
                firstName = o.FirstName,
                lastName = o.LastName,
                company = (string?)null,
                taxNumber = (string?)null,
            },
            invoices = Array.Empty<object>(),
        });
        return JsonSerializer.Serialize(
            new
            {
                data = new
                {
                    listOrder = new
                    {
                        count = orders.Length,
                        hasNext,
                        data,
                    },
                },
            }
        );
    }

    private static readonly long Day1 = new DateTimeOffset(
        2026,
        9,
        28,
        10,
        0,
        0,
        TimeSpan.Zero
    ).ToUnixTimeMilliseconds();
    private static readonly long Day3 = new DateTimeOffset(
        2026,
        9,
        30,
        10,
        0,
        0,
        TimeSpan.Zero
    ).ToUnixTimeMilliseconds();

    private static JsonElement Variables(string body) =>
        JsonDocument.Parse(body).RootElement.GetProperty("variables").Clone();

    /// <summary>Live, 2026-10-01: "Başak" found nothing and "basak" found both Başaks. ikas folds its side only.</summary>
    [Fact]
    public async Task ATurkishName_IsSentFolded_TheWayIkasMatchesIt()
    {
        var wire = Answering(_ => Json(OneOrder));

        await Build(wire).ListOrdersAsync(Shop, LastThreeDays with { Search = "#Başak" }, CancellationToken.None);

        Assert.Equal("basak", Variables(wire.LastGraphQl.Body!).GetProperty("search").GetString());
    }

    private static bool IsWordCount(string? body) => body!.Contains("CountWords", StringComparison.Ordinal);

    private static int AskedPage(string? body) =>
        Variables(body!).GetProperty("pagination").GetProperty("page").GetInt32();

    /// <summary>A wire that answers the word count with these counts, in the order typed, and each list page with <paramref name="page"/>.</summary>
    private static Wire Searching(int[] wordCounts, Func<int, string> page) =>
        Answering(body =>
            IsWordCount(body)
                ? Json(
                    JsonSerializer.Serialize(
                        new
                        {
                            data = wordCounts
                                .Select((count, i) => (count, i))
                                .ToDictionary(w => $"w{w.i}", w => new { w.count }),
                        }
                    )
                )
                : Json(page(AskedPage(body)))
        );

    private static IEnumerable<(HttpRequestMessage Request, string? Body)> ListCalls(Wire wire) =>
        wire.Calls.Where(c => c.Request.RequestUri!.AbsoluteUri == GraphQlUrl && !IsWordCount(c.Body));

    /// <summary>
    /// ikas matches no two words together, so it is asked for one — the word in the fewest orders, counted first in one
    /// call — and the other words are matched here, which is also where the page and the total come from. The longest
    /// word is not the rarest: "gmail" is in hundreds of orders a month, "ayse" in a few.
    /// </summary>
    [Fact]
    public async Task SeveralWords_AskIkasForTheRarest_AndMatchTheRestHere()
    {
        var wire = Searching(
            [2, 40],
            _ => Orders(("3943", "Başak", "Kunalı", Day3), ("3343", "Başak", "Mutlu", Day3))
        );

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "Başak Kunalı" }, CancellationToken.None);

        var counted = Variables(wire.Calls.Single(c => IsWordCount(c.Body)).Body!);
        Assert.Equal(
            ("basak", "kunali"),
            (counted.GetProperty("w0").GetString(), counted.GetProperty("w1").GetString())
        );
        Assert.Equal(
            LastThreeDays.Period!.From.ToUnixTimeMilliseconds(),
            counted.GetProperty("orderedAt").GetProperty("gte").GetInt64()
        );

        var listed = Variables(Assert.Single(ListCalls(wire)).Body!);
        Assert.Equal("basak", listed.GetProperty("search").GetString());
        Assert.Equal(200, listed.GetProperty("pagination").GetProperty("limit").GetInt32());

        Assert.Equal("3943", Assert.Single(result.Value.Items).OrderNumber);
        Assert.Equal(1, result.Value.TotalCount);
        Assert.Null(result.Value.SearchScanLimit);
    }

    /// <summary>Every page of the rarest word is read before the others are matched — never only the first 200.</summary>
    [Fact]
    public async Task SeveralWords_ReadEveryPageOfTheRarest()
    {
        var wire = Searching(
            [300, 900],
            page =>
                page == 1
                    ? ListedPage(
                        300,
                        hasNext: true,
                        new Listed("3943", "Başak", "Kunalı", Day3),
                        new Listed("3101", "Başak", "Yılmaz", Day3)
                    )
                    : ListedPage(300, hasNext: false, new Listed("3200", "Başak", "Kunalı", Day1))
        );

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "başak kunalı" }, CancellationToken.None);

        Assert.Equal([1, 2], ListCalls(wire).Select(c => AskedPage(c.Body)).Order());
        Assert.Equal(["3943", "3200"], result.Value.Items.Select(o => o.OrderNumber));
        Assert.Null(result.Value.SearchScanLimit);
    }

    /// <summary>A word in no order means no order holds them all: the answer is empty, and nothing is listed to learn it.</summary>
    [Fact]
    public async Task AWordInNoOrder_EndsTheSearch_WithoutListingAnything()
    {
        var wire = Searching([2, 0], _ => throw new InvalidOperationException("nothing should be listed"));

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "başak qwerty" }, CancellationToken.None);

        Assert.Equal(1, wire.GraphQlCalls);
        Assert.Empty(result.Value.Items);
        Assert.Equal(0, result.Value.TotalCount);
    }

    /// <summary>
    /// The reading stops somewhere — ikas blocks an app that calls it too much — and where it stopped is said, never left
    /// for the list to look complete. Only a search whose every word is in thousands of orders gets there.
    /// </summary>
    [Fact]
    public async Task ASearchPastEveryPageItReads_SaysWhereItStopped()
    {
        var wire = Searching(
            [5000, 6000],
            _ => ListedPage(5000, hasNext: true, new Listed("3943", "Başak", "Kunalı", Day3))
        );

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "başak kunalı" }, CancellationToken.None);

        Assert.Equal(10, ListCalls(wire).Count());
        Assert.Equal(2000, result.Value.SearchScanLimit);
    }

    /// <summary>A number typed is first of all an order number: that order leads, then the phones it is part of.</summary>
    [Fact]
    public async Task ANumber_PutsItsOrderFirst()
    {
        var wire = Answering(_ =>
            Json(
                ListedPage(
                    3,
                    hasNext: false,
                    new Listed("3950", "Zerrin", "Kaymaz", Day3, Phone: "05563943222"),
                    new Listed("3943", "Başak", "Kunalı", Day1),
                    new Listed("3101", "Elif", "Karakuş", Day1, Phone: "05423943333")
                )
            )
        );

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "#3943" }, CancellationToken.None);

        Assert.Equal(["3943", "3950", "3101"], result.Value.Items.Select(o => o.OrderNumber));
    }

    /// <summary>A word in the customer's name ranks above the same word inside an e-mail address, newest first within each.</summary>
    [Fact]
    public async Task AName_ComesBeforeAnEmailThatHoldsIt()
    {
        var wire = Answering(_ =>
            Json(
                ListedPage(
                    3,
                    hasNext: false,
                    new Listed("3940", "Emre", "Kaya", Day3, Email: "emre.kaya@example.com"),
                    new Listed("3939", "Ayşe", "Demir", Day3),
                    new Listed("3800", "Ayşegül", "Kaya", Day1)
                )
            )
        );

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "Ayşe" }, CancellationToken.None);

        Assert.Equal(["3939", "3800", "3940"], result.Value.Items.Select(o => o.OrderNumber));
    }

    /// <summary>
    /// Ranking needs every match, so one word is read to its last page too — the first page says how many there are, and
    /// the rest are asked for at once rather than one after another.
    /// </summary>
    [Fact]
    public async Task OneWord_ReadsEveryPage_TheRestAtOnce()
    {
        var wire = Answering(body =>
            Json(
                ListedPage(
                    450,
                    hasNext: AskedPage(body) < 3,
                    new Listed($"39{AskedPage(body)}0", "Ayşe", "Demir", Day3)
                )
            )
        );

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "ayse", PageSize = 25 }, CancellationToken.None);

        Assert.Equal([1, 2, 3], ListCalls(wire).Select(c => AskedPage(c.Body)).Order());
        Assert.Equal(["3910", "3920", "3930"], result.Value.Items.Select(o => o.OrderNumber));
        Assert.Equal(3, result.Value.TotalCount);
        Assert.Null(result.Value.SearchScanLimit);
    }

    [Fact]
    public async Task OneWord_PastEveryPageItReads_SaysWhereItStopped()
    {
        var wire = Answering(body =>
            Json(ListedPage(5000, hasNext: true, new Listed($"3{AskedPage(body)}", "Ayşe", "Demir", Day3)))
        );

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "gmail" }, CancellationToken.None);

        Assert.Equal(10, wire.GraphQlCalls);
        Assert.Equal(2000, result.Value.SearchScanLimit);
    }

    /// <summary>
    /// ikas's search reads the phone and the e-mail, which a row does not show — so a row that matched there says
    /// where, and one whose number or name holds the match says nothing.
    /// </summary>
    [Fact]
    public async Task ASearchRow_SaysWhereItMatched_WhenTheRowCannotShowIt()
    {
        var wire = Answering(_ =>
            Json(
                ListedPage(
                    3,
                    hasNext: false,
                    new Listed("3950", "Zerrin", "Kaymaz", Day3, Phone: "0555 320 07 41"),
                    new Listed("3920", "Başak", "Kunalı", Day3),
                    new Listed("3101", "Elif", "Karakuş", Day1, Email: "elif20@yahoo.com")
                )
            )
        );

        var result = await Build(wire)
            .ListOrdersAsync(Shop, LastThreeDays with { Search = "20" }, CancellationToken.None);

        // Ranked as ever — the number, then the e-mail, then the phone — and each saying where it matched.
        (string, IkasSearchMatch?)[] expected =
        [
            ("3920", null),
            ("3101", IkasSearchMatch.Email),
            ("3950", IkasSearchMatch.Phone),
        ];
        Assert.Equal(expected, result.Value.Items.Select(o => (o.OrderNumber, o.MatchedOn)));
    }

    /// <summary>
    /// Each word counted is one more search at ikas: a pasted address is counted by its longest few words, and the rest
    /// are matched here like any other word ikas was not asked for.
    /// </summary>
    [Fact]
    public async Task ManyWords_CountTheLongestFew_InOneCall()
    {
        var wire = Searching([3, 5, 9, 1], _ => Orders());

        await Build(wire)
            .ListOrdersAsync(
                Shop,
                LastThreeDays with
                {
                    Search = "a Ayşe b Yılmaz c Kadıköy d 3200741",
                },
                CancellationToken.None
            );

        var count = wire.Calls.Single(c => IsWordCount(c.Body));
        var counted = Variables(count.Body!);
        Assert.Equal(
            ["ayse", "yilmaz", "kadikoy", "3200741"],
            Enumerable.Range(0, 4).Select(i => counted.GetProperty($"w{i}").GetString())
        );
        Assert.False(counted.TryGetProperty("w4", out _));
        Assert.DoesNotContain(
            "w4: listOrder",
            JsonDocument.Parse(count.Body!).RootElement.GetProperty("query").GetString()
        );
        Assert.Equal("3200741", Variables(Assert.Single(ListCalls(wire)).Body!).GetProperty("search").GetString());
    }

    /// <summary>Three pages of ikas, 450 Ayşes; each a row of its own.</summary>
    private static Wire ThreePagesOfAyse() =>
        Answering(body =>
            Json(
                ListedPage(
                    450,
                    hasNext: AskedPage(body) < 3,
                    new Listed($"39{AskedPage(body)}0", "Ayşe", "Demir", Day3)
                )
            )
        );

    /// <summary>
    /// A search's matches are read whole to rank them, so its later pages are cut from that one reading rather than
    /// reading every page of ikas again — ikas allows an app 50 calls in ten seconds, and a phone scrolling a broad
    /// search would spend them in a few flicks.
    /// </summary>
    [Fact]
    public async Task ASearchsLaterPages_AreCutFromItsFirstReading()
    {
        var wire = ThreePagesOfAyse();
        var client = Build(wire);
        var search = LastThreeDays with { Search = "ayse", PageSize = 2 };

        var first = await client.ListOrdersAsync(Shop, search, CancellationToken.None);
        var second = await client.ListOrdersAsync(Shop, search with { Page = 2 }, CancellationToken.None);

        Assert.Equal(3, ListCalls(wire).Count());
        Assert.Equal(["3910", "3920"], first.Value.Items.Select(o => o.OrderNumber));
        Assert.Equal(["3930"], second.Value.Items.Select(o => o.OrderNumber));
        Assert.Equal((3, 3), (first.Value.TotalCount, second.Value.TotalCount));
    }

    /// <summary>The first page is the question asked — a new search, a refresh — and always reads ikas again.</summary>
    [Fact]
    public async Task ASearchsFirstPage_AlwaysAsksIkas()
    {
        var wire = ThreePagesOfAyse();
        var client = Build(wire);
        var search = LastThreeDays with { Search = "ayse", PageSize = 2 };

        await client.ListOrdersAsync(Shop, search, CancellationToken.None);
        await client.ListOrdersAsync(Shop, search, CancellationToken.None);

        Assert.Equal(6, ListCalls(wire).Count());
    }

    /// <summary>A reading is the shop's own, of its own question: another shop's page, or another period's, asks ikas.</summary>
    [Fact]
    public async Task AnotherShopsOrPeriodsPage_IsNeverCutFromThisReading()
    {
        var wire = ThreePagesOfAyse();
        var client = Build(wire);
        var search = LastThreeDays with { Search = "ayse", PageSize = 2 };

        await client.ListOrdersAsync(Shop, search, CancellationToken.None);
        await client.ListOrdersAsync(
            Shop with
            {
                CacheScope = "2:7:100",
            },
            search with
            {
                Page = 2,
            },
            CancellationToken.None
        );
        await client.ListOrdersAsync(Shop, search with { Page = 2, Period = Today }, CancellationToken.None);

        Assert.Equal(9, ListCalls(wire).Count());
    }

    /// <summary>
    /// The broadest search reads two thousand orders, more than a megabyte as JSON — past what HybridCache stores of a
    /// value it serializes. The reading is held as it is, never serialized, so its later pages still come from it.
    /// </summary>
    [Fact]
    public async Task TheBroadestSearch_IsHeldWhole()
    {
        var longEmail = new string('x', 600) + "@example.com";
        var wire = Answering(body =>
            Json(
                ListedPage(
                    2000,
                    hasNext: true,
                    [
                        .. Enumerable
                            .Range(0, 200)
                            .Select(i => new Listed($"{AskedPage(body)}-{i}", "Ayşe", "Demir", Day3, Email: longEmail)),
                    ]
                )
            )
        );
        var client = Build(wire);
        var search = LastThreeDays with { Search = "ayse", PageSize = 50 };

        await client.ListOrdersAsync(Shop, search, CancellationToken.None);
        var later = await client.ListOrdersAsync(Shop, search with { Page = 40 }, CancellationToken.None);

        Assert.Equal(10, ListCalls(wire).Count());
        Assert.Equal(50, later.Value.Items.Count);
        Assert.Equal(2000, later.Value.TotalCount);
    }

    /// <summary>Without a search, no row has anything to point at.</summary>
    [Fact]
    public async Task AListWithoutASearch_PointsAtNothing()
    {
        var result = await Build(Answering(_ => Json(OneOrder)))
            .ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Null(Assert.Single(result.Value.Items).MatchedOn);
    }

    // ─── counting ─────────────────────────────────────────────────────────────

    private static readonly IkasOrderPeriod Today = new(
        new DateTimeOffset(2026, 9, 29, 21, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero)
    );

    private static readonly IkasOrderPeriod ThreeDays = LastThreeDays.Period!;

    /// <summary>Every period counted in one call: one aliased <c>listOrder</c> each, asking for its count and nothing else.</summary>
    [Fact]
    public async Task Counting_IsOneCall_WithOneAliasPerPeriod()
    {
        var wire = Answering(_ => Json("""{"data":{"p0":{"count":7},"p1":{"count":61}}}"""));

        var result = await Build(wire)
            .CountOrdersAsync(
                Shop,
                new IkasOrderCountSearch([Today, ThreeDays], "READY_FOR_SHIPMENT", "Çiğdem"),
                CancellationToken.None
            );

        Assert.Equal([new(7, AtLeast: false), new(61, AtLeast: false)], result.Value.Periods);
        Assert.Equal(1, wire.GraphQlCalls);

        using var json = JsonDocument.Parse(wire.LastGraphQl.Body!);
        var query = json.RootElement.GetProperty("query").GetString()!;
        Assert.Contains("p0: listOrder", query);
        Assert.Contains("p1: listOrder", query);
        Assert.DoesNotContain("data {", query);
        Assert.DoesNotContain("cigdem", query, StringComparison.OrdinalIgnoreCase);

        var variables = json.RootElement.GetProperty("variables");
        Assert.Equal("cigdem", variables.GetProperty("search").GetString());
        Assert.Equal("READY_FOR_SHIPMENT", variables.GetProperty("orderPackageStatus").GetProperty("eq").GetString());
        Assert.Equal(Today.From.ToUnixTimeMilliseconds(), variables.GetProperty("p0").GetProperty("gte").GetInt64());
        Assert.Equal(ThreeDays.To.ToUnixTimeMilliseconds(), variables.GetProperty("p1").GetProperty("lt").GetInt64());
    }

    /// <summary>A period ikas left unanswered is not a zero — the screen would show a count nobody took.</summary>
    [Fact]
    public async Task ACountIkasLeftOut_IsRejected_NotZero()
    {
        var wire = Answering(_ => Json("""{"data":{"p0":{"count":7}}}"""));

        var result = await Build(wire)
            .CountOrdersAsync(Shop, new IkasOrderCountSearch([Today, ThreeDays], null, null), CancellationToken.None);

        Assert.Equal(MarketplaceErrors.RequestRejected, result.Error);
    }

    /// <summary>Two words: the rarest word's matches across every period at once, and each period counted here.</summary>
    [Fact]
    public async Task TwoWordCounts_AreCountedHere_FromTheRarestWordAcrossThePeriods()
    {
        var wire = Searching(
            [2, 40],
            _ =>
                Orders(
                    ("3943", "Başak", "Kunalı", Day3),
                    ("3343", "Başak", "Mutlu", Day3),
                    ("3200", "Başak", "Kunalı", Day1)
                )
        );

        var result = await Build(wire)
            .CountOrdersAsync(
                Shop,
                new IkasOrderCountSearch([Today, ThreeDays], null, "Başak Kunalı"),
                CancellationToken.None
            );

        Assert.Equal([new(1, AtLeast: false), new(2, AtLeast: false)], result.Value.Periods);

        var asked = Variables(Assert.Single(ListCalls(wire)).Body!);
        Assert.Equal("basak", asked.GetProperty("search").GetString());
        Assert.Equal(
            ThreeDays.From.ToUnixTimeMilliseconds(),
            asked.GetProperty("orderedAt").GetProperty("gte").GetInt64()
        );
        Assert.Equal(
            ThreeDays.To.ToUnixTimeMilliseconds(),
            asked.GetProperty("orderedAt").GetProperty("lt").GetInt64()
        );
    }

    /// <summary>
    /// Counts of a search read past every page it may read are a floor, and say so like the list does — but only for a
    /// period reaching back past where the reading stopped. Newest first, it read every match of a later period.
    /// </summary>
    [Fact]
    public async Task TwoWordCounts_PastEveryPageRead_AreAFloor_OnlyWhereTheReadingStopped()
    {
        var wire = Searching(
            [5000, 6000],
            _ =>
                ListedPage(
                    5000,
                    hasNext: true,
                    new Listed("3943", "Başak", "Kunalı", Day3),
                    new Listed("3200", "Başak", "Kunalı", Day1)
                )
        );

        var result = await Build(wire)
            .CountOrdersAsync(
                Shop,
                new IkasOrderCountSearch([Today, ThreeDays], null, "Başak Kunalı"),
                CancellationToken.None
            );

        // Today starts after the oldest order read (Day1): every one of its matches was read. Three days reach past it.
        Assert.Equal([new(1, AtLeast: false), new(2, AtLeast: true)], result.Value.Periods);
    }

    /// <summary>
    /// One word is counted by ikas, exactly — but the list of a period holding more matches than a search reads holds
    /// only what it read, so the picker shows that, as a floor: a period's figure is the list it opens.
    /// </summary>
    [Fact]
    public async Task OneWordCounts_PastWhatASearchReads_ShowWhatTheListHolds_AsAFloor()
    {
        var wire = Answering(_ => Json("""{"data":{"p0":{"count":7},"p1":{"count":3500}}}"""));

        var result = await Build(wire)
            .CountOrdersAsync(Shop, new IkasOrderCountSearch([Today, ThreeDays], null, "20"), CancellationToken.None);

        Assert.Equal([new(7, AtLeast: false), new(2000, AtLeast: true)], result.Value.Periods);
    }

    /// <summary>Without a search ikas pages the list itself, so a count of any size is the list's, exactly.</summary>
    [Fact]
    public async Task CountsWithoutASearch_AreExact_HoweverLarge()
    {
        var wire = Answering(_ => Json("""{"data":{"p0":{"count":3500}}}"""));

        var result = await Build(wire)
            .CountOrdersAsync(Shop, new IkasOrderCountSearch([ThreeDays], null, null), CancellationToken.None);

        Assert.Equal([new(3500, AtLeast: false)], result.Value.Periods);
    }

    // ─── the shop's budget at ikas ────────────────────────────────────────────

    /// <summary>A budget of <paramref name="burst"/> calls at once, refilled by one more across a whole hour.</summary>
    private static IkasOptions Budgeted(int burst) =>
        new()
        {
            TokenUrl = TokenUrl,
            GraphQlUrl = GraphQlUrl,
            InvoiceHostSuffixes = ["myikas.com"],
            CallBudget = burst + 1,
            CallBurst = burst,
            CallWindow = TimeSpan.FromHours(1),
        };

    /// <summary>
    /// ikas allows an app 50 calls in ten seconds and counts every 429 past it toward the error rate that blocks the app
    /// for an hour. A call that would wait past a whole window — the shop's budget spent, its queue full — is refused
    /// here, never sent to be refused there.
    /// </summary>
    [Fact]
    public async Task ACallPastTheShopsBudget_IsNeverSentToIkas()
    {
        var options = Budgeted(burst: 1);
        using var budget = new IkasCallBudget(Microsoft.Extensions.Options.Options.Create(options));
        using var leave = new CancellationTokenSource();
        using var spent = await budget.TakeTurnAsync(Shop.ClientId, CancellationToken.None);
        var queued = budget.TakeTurnAsync(Shop.ClientId, leave.Token);
        var wire = Answering(_ => Json(OneOrder));

        var result = await Build(wire, options, budget: budget)
            .ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.RateLimited, result.Error);
        Assert.Empty(wire.Calls);
        await leave.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await queued);
    }

    /// <summary>A call past the burst waits for the budget to refill rather than failing: a busy second, not an error.</summary>
    [Fact]
    public async Task ACallPastTheBurst_WaitsItsTurn()
    {
        using var budget = new IkasCallBudget(
            Microsoft.Extensions.Options.Options.Create(
                new IkasOptions
                {
                    CallBudget = 2,
                    CallBurst = 1,
                    CallWindow = TimeSpan.FromSeconds(1),
                }
            )
        );
        using var first = await budget.TakeTurnAsync(Shop.ClientId, CancellationToken.None);

        var next = budget.TakeTurnAsync(Shop.ClientId, CancellationToken.None);

        Assert.False(next.IsCompleted);
        using var turn = await next.AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(turn.IsAcquired);
    }

    /// <summary>The budget is ikas's per app, and every shop brings its own: one shop's burst never makes another wait.</summary>
    [Fact]
    public async Task OneShopsBurst_NeverSpendsAnothersBudget()
    {
        var options = Budgeted(burst: 1);
        using var budget = new IkasCallBudget(Microsoft.Extensions.Options.Options.Create(options));
        using var spent = await budget.TakeTurnAsync(Shop.ClientId, CancellationToken.None);

        using var other = await budget.TakeTurnAsync("client-2", CancellationToken.None);

        Assert.True(other.IsAcquired);
    }

    [Fact]
    public void ABurstAsLargeAsTheBudget_IsRefusedAtStartup()
    {
        var options = new IkasOptions { CallBudget = 20, CallBurst = 20 };

        var errors = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(
            System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
                options,
                new System.ComponentModel.DataAnnotations.ValidationContext(options),
                errors,
                validateAllProperties: true
            )
        );
        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(IkasOptions.CallBurst)));
    }

    // ─── failures ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task LoginRequired_RefreshesTheTokenOnce_AndCarriesOn()
    {
        var answers = new Queue<string>([LoginRequired, OneOrder]);
        var wire = Answering(_ => Json(answers.Dequeue()));

        var result = await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, wire.TokenCalls);
        Assert.Equal(2, wire.GraphQlCalls);
    }

    [Fact]
    public async Task LoginRequiredTwice_IsCredentialsRejected_AfterExactlyOneRetry()
    {
        var wire = Answering(_ => Json(LoginRequired));

        var result = await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.CredentialsRejected, result.Error);
        Assert.Equal(2, wire.GraphQlCalls);
    }

    /// <summary>
    /// A refusal drops the shop's token only while it is still the refused one. Calls read in parallel are refused
    /// together; one of them has already fetched and stored a fresh token by the time another drops — and that one must
    /// not drop the fresh token, or every call behind it fetches a token of its own.
    /// </summary>
    [Fact]
    public async Task ARefusedToken_IsDropped_ButNeverAFresherOneAnotherCallStored()
    {
        var cache = NewCache();
        var refused = false;
        var wire = new Wire(
            (request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == TokenUrl)
                    return Token("tok-1");
                if (request.Headers.Authorization!.Parameter == "tok-1" && !refused)
                {
                    refused = true;
                    // While this call waited on ikas, a parallel one was refused too, and fetched and stored a fresh token.
                    cache
                        .SetAsync($"marketplace:ikas:token:{Shop.CacheScope}", "tok-2")
                        .AsTask()
                        .GetAwaiter()
                        .GetResult();
                    return Json(LoginRequired);
                }
                return Json(OneOrder);
            }
        );

        var result = await Build(wire, cache: cache).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, wire.TokenCalls);
        Assert.Equal("tok-2", wire.LastGraphQl.Request.Headers.Authorization!.Parameter);
    }

    /// <summary>A token endpoint answering with a page rather than JSON — a maintenance page, a proxy — is ikas being down.</summary>
    [Fact]
    public async Task ATokenAnswerThatIsNotJson_IsUnavailable_NotAnUnhandledError()
    {
        var wire = new Wire(
            (request, _) =>
                request.RequestUri!.AbsoluteUri == TokenUrl
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("<html>bakımdayız</html>", Encoding.UTF8, "text/html"),
                    }
                    : Json(OneOrder)
        );
        var client = Build(wire);

        Assert.Equal(
            MarketplaceErrors.Unavailable,
            (await client.ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None)).Error
        );
        Assert.Equal(
            MarketplaceErrors.Unavailable,
            (await client.VerifyCredentialsAsync("client-1", "s_secret", CancellationToken.None)).Error
        );
        Assert.Equal(0, wire.GraphQlCalls);
    }

    [Fact]
    public async Task AnHttp401_IsTreatedLikeLoginRequired()
    {
        var wire = Answering(_ => Json("{}", HttpStatusCode.Unauthorized));

        var result = await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.CredentialsRejected, result.Error);
        Assert.Equal(2, wire.GraphQlCalls);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task ARejectedQuery_FailsAtOnce_WithoutARetry(HttpStatusCode status)
    {
        var wire = Answering(_ =>
            Json(
                """{"errors":[{"message":"Cannot query field","extensions":{"code":"GRAPHQL_VALIDATION_FAILED"}}]}""",
                status
            )
        );

        var result = await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.RequestRejected, result.Error);
        Assert.Equal(1, wire.GraphQlCalls);
    }

    [Fact]
    public async Task Throttling_IsRateLimited_WithoutARetry()
    {
        var wire = Answering(_ => Json("{}", HttpStatusCode.TooManyRequests));

        var result = await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.RateLimited, result.Error);
        Assert.Equal(1, wire.GraphQlCalls);
    }

    [Fact]
    public async Task AServerError_IsUnavailable()
    {
        var result = await Build(Answering(_ => Json("{}", HttpStatusCode.BadGateway)))
            .ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.Unavailable, result.Error);
    }

    /// <summary>A body whose connection drops halfway through — the headers said 200, the bytes never came.</summary>
    private sealed class BrokenBody : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => 0;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("connection reset");

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task AConnectionDroppedMidBody_IsUnavailable_NotAnUnhandledError()
    {
        var result = await Build(
                Answering(_ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new BrokenBody()),
                })
            )
            .ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.Unavailable, result.Error);
    }

    [Fact]
    public async Task ATimeout_IsUnavailable()
    {
        var wire = new Wire(
            (request, _) =>
                request.RequestUri!.AbsoluteUri == TokenUrl
                    ? Token()
                    : throw new TaskCanceledException("HttpClient.Timeout")
        );

        var result = await Build(wire).ListOrdersAsync(Shop, LastThreeDays, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.Unavailable, result.Error);
    }

    [Fact]
    public async Task TheCallersOwnCancellation_Propagates()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Build(Answering(_ => Json(OneOrder))).ListOrdersAsync(Shop, LastThreeDays, cancelled.Token)
        );
    }

    // ─── verifying a connect ──────────────────────────────────────────────────

    [Fact]
    public async Task Verifying_TakesAFreshToken_AndReadsOneOrder()
    {
        var wire = Answering(_ => Json(OneOrder));

        var result = await Build(wire).VerifyCredentialsAsync("client-1", "s_secret", CancellationToken.None);

        Assert.True(result.IsSuccess);
        using var json = JsonDocument.Parse(wire.LastGraphQl.Body!);
        Assert.Equal(
            1,
            json.RootElement.GetProperty("variables").GetProperty("pagination").GetProperty("limit").GetInt32()
        );
    }

    [Fact]
    public async Task VerifyingWrongCredentials_IsInvalidCredentials_AndCachesNothing()
    {
        var wire = new Wire(
            (request, _) =>
                request.RequestUri!.AbsoluteUri == TokenUrl
                    ? Json("""{"error":"invalid_client"}""", HttpStatusCode.BadRequest)
                    : Json(OneOrder)
        );
        var client = Build(wire);

        Assert.Equal(
            MarketplaceErrors.InvalidCredentials,
            (await client.VerifyCredentialsAsync("client-1", "typo", CancellationToken.None)).Error
        );
        await client.VerifyCredentialsAsync("client-1", "typo", CancellationToken.None);

        Assert.Equal(2, wire.TokenCalls);
    }

    /// <summary>
    /// The token proves the pair; the one order read after it proves the app may read orders. A pair ikas accepts for
    /// an app it refuses orders to is the owner's to fix in ikas — told so on the form, never a server error.
    /// </summary>
    [Fact]
    public async Task VerifyingAnAppThatMayNotReadOrders_SaysSo()
    {
        var wire = Answering(_ =>
            Json("""{"errors":[{"message":"Forbidden","extensions":{"code":"FORBIDDEN"}}],"data":null}""")
        );

        var result = await Build(wire).VerifyCredentialsAsync("client-1", "s_secret", CancellationToken.None);

        Assert.Equal(MarketplaceErrors.OrdersNotReadable, result.Error);
        Assert.Equal(1, wire.GraphQlCalls);
    }

    /// <summary>ikas being busy while a pair is checked says nothing about the app: try again, not "fix the app".</summary>
    [Fact]
    public async Task VerifyingWhileIkasThrottles_IsRateLimited() =>
        Assert.Equal(
            MarketplaceErrors.RateLimited,
            (
                await Build(Answering(_ => Json("{}", HttpStatusCode.TooManyRequests)))
                    .VerifyCredentialsAsync("client-1", "s_secret", CancellationToken.None)
            ).Error
        );

    // ─── one order ────────────────────────────────────────────────────────────

    private const string FullOrder = """
        {"data":{"listOrder":{"count":1,"hasNext":false,"data":[{
          "id":"o-1","orderNumber":"3912","orderedAt":1790779987111,"paidAt":null,"cancelledAt":null,
          "status":"CREATED","orderPaymentStatus":"PAID","orderPackageStatus":"DELIVERED",
          "totalPrice":1998,"totalFinalPrice":1798.2,"currencyCode":"TRY","note":"Hediye paketi",
          "salesChannel":{"name":"marylebonesilver"},
          "customer":{"fullName":"Ayşe Yılmaz","email":"a@example.com","phone":"+905551112233"},
          "billingAddress":{"firstName":"Ayşe","lastName":"Yılmaz","company":null,"taxNumber":null,"taxOffice":null,
            "identityNumber":"11111111111","phone":"+905551112233","addressLine1":"Bağdat Cd. 1","addressLine2":null,
            "postalCode":"34710","district":{"name":"Kadıköy"},"city":{"name":"İstanbul"},"state":null,"country":{"name":"Türkiye"}},
          "shippingAddress":null,
          "orderLineItems":[{"id":"l-1","quantity":1,"price":1099,"discountPrice":999,"finalPrice":899.1,
            "status":"FULFILLED","variant":{"name":"Harfli Kolye","sku":null}}],
          "shippingLines":[{"title":"Ücretsiz Kargo","finalPrice":0}],
          "orderAdjustments":[{"name":"çokal az öde","amount":199.8,"type":"DECREMENT"}],
          "taxLines":[{"price":299.7,"rate":20}],
          "paymentMethods":[{"type":"CREDIT_CARD","paymentGatewayName":"iyzico","price":1798.2}],
          "invoices":[{"id":"inv-1","invoiceNumber":"MRY2026000000012","type":"INDIVIDUAL","createdAt":1790779990000,"hasPdf":true,"appName":"Faturam"}]
        }]}}}
        """;

    [Fact]
    public async Task AnOrder_ComesWithItsBillingAddressLinesAndInvoices()
    {
        var result = await Build(Answering(_ => Json(FullOrder))).GetOrderAsync(Shop, "o-1", CancellationToken.None);

        var order = result.Value;
        Assert.Equal("Kadıköy", order.BillingAddress!.District);
        Assert.Equal("11111111111", order.BillingAddress.IdentityNumber);
        Assert.Null(order.ShippingAddress);
        var line = Assert.Single(order.Lines);
        Assert.Equal(("Harfli Kolye", 1099m, 999m), (line.Name, line.ListPrice, line.SalePrice));
        Assert.True(Assert.Single(order.Adjustments).IsDiscount);
        Assert.Equal(new IkasTaxLineDto(20m, 299.7m), Assert.Single(order.TaxLines));
        Assert.Equal("MRY2026000000012", Assert.Single(order.Invoices).InvoiceNumber);
        Assert.Equal(1798.2m, Assert.Single(order.Payments).Amount);
    }

    [Fact]
    public async Task AnOrderIkasDoesNotHave_IsNotFound()
    {
        var result = await Build(
                Answering(_ => Json("""{"data":{"listOrder":{"count":0,"hasNext":false,"data":[]}}}"""))
            )
            .GetOrderAsync(Shop, "nope", CancellationToken.None);

        Assert.Equal(MarketplaceErrors.OrderNotFound, result.Error);
    }

    // ─── invoice file ─────────────────────────────────────────────────────────

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n");

    /// <summary>The order read first, then <c>downloadOrderInvoice</c> answering with <paramref name="download"/>.</summary>
    private static Wire InvoiceWire(string download, Func<HttpRequestMessage, HttpResponseMessage>? elsewhere = null) =>
        new(
            (request, body) =>
                request.RequestUri!.AbsoluteUri switch
                {
                    TokenUrl => Token(),
                    GraphQlUrl when body!.Contains("downloadOrderInvoice") => Json(
                        JsonSerializer.Serialize(new { data = new { downloadOrderInvoice = download } })
                    ),
                    GraphQlUrl => Json(FullOrder),
                    _ => elsewhere?.Invoke(request) ?? new HttpResponseMessage(HttpStatusCode.NotFound),
                }
        );

    [Fact]
    public async Task AnInvoiceUrl_OnIkassOwnHost_IsFetchedWithoutOurToken()
    {
        var wire = InvoiceWire(
            "https://cdn.myikas.com/invoices/inv-1.pdf",
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Pdf) }
        );

        var result = await Build(wire).DownloadInvoiceAsync(Shop, "o-1", "inv-1", CancellationToken.None);

        Assert.Equal(Pdf, result.Value.Content);
        Assert.Equal("MRY2026000000012.pdf", result.Value.FileName);
        var fetch = wire.Calls.Single(c => c.Request.RequestUri!.Host == "cdn.myikas.com");
        Assert.Null(fetch.Request.Headers.Authorization);
    }

    [Fact]
    public async Task AnInvoiceUrl_OnAStrangersHost_IsNeverFetched()
    {
        var wire = InvoiceWire("https://evil.example.com/inv.pdf");

        var result = await Build(wire).DownloadInvoiceAsync(Shop, "o-1", "inv-1", CancellationToken.None);

        Assert.Equal(MarketplaceErrors.InvoiceFileUnavailable, result.Error);
        Assert.DoesNotContain(wire.Calls, c => c.Request.RequestUri!.Host == "evil.example.com");
    }

    private static HttpResponseMessage RedirectTo(string location) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(location) } };

    [Fact]
    public async Task AnInvoiceRedirect_IsFollowedOnlyWhileItStaysOnIkassHosts()
    {
        // An allowed host may bounce the file to a CDN of ikas's own — followed, and checked again at each hop.
        var toCdn = InvoiceWire(
            "https://myikas.com/invoices/inv-1.pdf",
            request =>
                request.RequestUri!.Host == "myikas.com"
                    ? RedirectTo("https://cdn.myikas.com/inv-1.pdf")
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Pdf) }
        );
        Assert.Equal(
            Pdf,
            (await Build(toCdn).DownloadInvoiceAsync(Shop, "o-1", "inv-1", CancellationToken.None)).Value.Content
        );

        // Anywhere else is never asked, however it was reached: the first host is not a licence for the next.
        var toStranger = InvoiceWire(
            "https://myikas.com/invoices/inv-1.pdf",
            _ => RedirectTo("https://10.0.0.5/admin")
        );
        var refused = await Build(toStranger).DownloadInvoiceAsync(Shop, "o-1", "inv-1", CancellationToken.None);
        Assert.Equal(MarketplaceErrors.InvoiceFileUnavailable, refused.Error);
        Assert.DoesNotContain(toStranger.Calls, c => c.Request.RequestUri!.Host == "10.0.0.5");
    }

    [Fact]
    public async Task AnInvoiceWhoseDownloadDrops_IsUnavailable_NotAnUnhandledError()
    {
        // The file is streamed rather than buffered, so a dropped connection surfaces while reading it — as an
        // IOException, which HttpClient wraps for a buffered call but not for a stream the caller reads itself.
        var wire = InvoiceWire(
            "https://cdn.myikas.com/invoices/inv-1.pdf",
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenBody()) }
        );

        var result = await Build(wire).DownloadInvoiceAsync(Shop, "o-1", "inv-1", CancellationToken.None);

        Assert.Equal(MarketplaceErrors.InvoiceFileUnavailable, result.Error);
    }

    /// <summary>
    /// The unit wire above follows nothing, so the production handlers have to be asked directly: left to
    /// SocketsHttpHandler's defaults they would follow up to 50 hops to any host — an invoice past its host check, the
    /// API's bearer token to wherever a redirect points.
    /// </summary>
    [Theory]
    [InlineData(nameof(IkasAdminApi))]
    [InlineData(nameof(IkasInvoiceFiles))]
    public void TheRegisteredClients_NeverFollowARedirectOnTheirOwn(string client)
    {
        var services = new ServiceCollection();
        services.AddOptions<IkasOptions>();
        services.AddMarketplaceInfrastructure();
        var factory = services.BuildServiceProvider().GetRequiredService<IHttpMessageHandlerFactory>();

        HttpMessageHandler handler = factory.CreateHandler(client);
        while (handler is DelegatingHandler delegating)
            handler = delegating.InnerHandler!;

        var primary = Assert.IsType<SocketsHttpHandler>(handler);
        Assert.False(primary.AllowAutoRedirect);
    }

    /// <summary>The container puts the client together — its API, its search reader, its invoice files and the one budget.</summary>
    [Fact]
    public void TheContainer_ComposesTheClient()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHybridCache();
        services.AddOptions<IkasOptions>();
        services.AddMarketplaceInfrastructure();
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        Assert.IsType<IkasClient>(provider.GetRequiredService<Application.Common.Interfaces.Marketplace.IIkasClient>());
        Assert.Same(provider.GetRequiredService<IkasCallBudget>(), provider.GetRequiredService<IkasCallBudget>());
    }

    [Fact]
    public async Task ABase64Invoice_IsDecoded()
    {
        var result = await Build(InvoiceWire(Convert.ToBase64String(Pdf)))
            .DownloadInvoiceAsync(Shop, "o-1", "inv-1", CancellationToken.None);

        Assert.Equal(Pdf, result.Value.Content);
    }

    [Fact]
    public async Task SomethingThatIsNotAPdf_IsRefused()
    {
        var result = await Build(InvoiceWire(Convert.ToBase64String(Encoding.ASCII.GetBytes("<html>login</html>"))))
            .DownloadInvoiceAsync(Shop, "o-1", "inv-1", CancellationToken.None);

        Assert.Equal(MarketplaceErrors.InvoiceFileUnavailable, result.Error);
    }

    [Fact]
    public async Task AnInvoiceNotOnTheOrder_IsNotFound()
    {
        var result = await Build(InvoiceWire(Convert.ToBase64String(Pdf)))
            .DownloadInvoiceAsync(Shop, "o-1", "someone-elses", CancellationToken.None);

        Assert.Equal(MarketplaceErrors.InvoiceNotFound, result.Error);
    }

    // ─── the "changed since" reads ────────────────────────────────────────────

    private static readonly long T0 = new DateTimeOffset(2026, 10, 19, 8, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static readonly DateTimeOffset Since = DateTimeOffset.FromUnixTimeMilliseconds(T0);

    /// <summary>An order as <see cref="Store"/> keeps it: when it last changed (epoch ms), its payment and its lines.</summary>
    private sealed record StoredOrder(
        string Id,
        long UpdatedAt,
        string Payment = "PAID",
        string Status = "CREATED",
        long? CancelledAt = null,
        (string Status, int Quantity)[]? Lines = null
    )
    {
        public long OrderedAt { get; init; } = UpdatedAt;
    }

    /// <summary>
    /// ikas's <c>listOrder</c> over orders that may change between two calls, answered as ikas answers: the filters
    /// (<c>updatedAt</c>, <c>id</c>, <c>orderPaymentStatus</c>) applied at the moment of the call, then the sort — ties
    /// in the order the orders were stored — then the page.
    /// </summary>
    private sealed class Store
    {
        public List<StoredOrder> All { get; } = [];

        /// <summary>Runs after each answer, with the call's number from 1: what changes in ikas before the next call.</summary>
        public Action<int>? Between { get; set; }

        public List<JsonElement> Asked { get; } = [];

        /// <summary>The ids each call answered with, in the order answered.</summary>
        public List<string[]> Answered { get; } = [];

        public void Change(string id, Func<StoredOrder, StoredOrder> change)
        {
            var at = All.FindIndex(o => o.Id == id);
            All[at] = change(All[at]);
        }

        public Wire Wire() => Answering(Answer);

        private HttpResponseMessage Answer(string? body)
        {
            var asked = Variables(body!);
            Asked.Add(asked);

            IEnumerable<StoredOrder> rows = All;
            if (Filter(asked, "updatedAt") is { } updatedAt && updatedAt.TryGetProperty("gte", out var gte))
                rows = rows.Where(o => o.UpdatedAt >= gte.GetInt64());
            if (Filter(asked, "id") is { } id && id.TryGetProperty("nin", out var nin))
            {
                var read = nin.EnumerateArray().Select(e => e.GetString()).ToHashSet();
                rows = rows.Where(o => !read.Contains(o.Id));
            }
            if (Filter(asked, "orderPaymentStatus") is { } payment)
            {
                var taken = payment.GetProperty("in").EnumerateArray().Select(e => e.GetString()).ToHashSet();
                rows = rows.Where(o => taken.Contains(o.Payment));
            }

            rows = asked.GetProperty("sort").GetString() switch
            {
                "updatedAt" => rows.OrderBy(o => o.UpdatedAt),
                "-updatedAt" => rows.OrderByDescending(o => o.UpdatedAt),
                "-orderedAt" => rows.OrderByDescending(o => o.OrderedAt),
                var sort => throw new InvalidOperationException($"ikas sorts by {sort}?"),
            };

            var matching = rows.ToList();
            var pagination = asked.GetProperty("pagination");
            var limit = pagination.GetProperty("limit").GetInt32();
            var page = matching.Skip((pagination.GetProperty("page").GetInt32() - 1) * limit).Take(limit).ToList();
            Answered.Add([.. page.Select(o => o.Id)]);

            var json = JsonSerializer.Serialize(
                new
                {
                    data = new
                    {
                        listOrder = new
                        {
                            count = matching.Count,
                            data = page.Select(o => new
                            {
                                id = o.Id,
                                updatedAt = o.UpdatedAt,
                                orderedAt = o.OrderedAt,
                                status = o.Status,
                                orderPaymentStatus = o.Payment,
                                orderPackageStatus = "UNFULFILLED",
                                cancelledAt = o.CancelledAt,
                                orderLineItems = (o.Lines ?? []).Select(l => new
                                {
                                    status = l.Status,
                                    quantity = l.Quantity,
                                }),
                                invoices = Array.Empty<object>(),
                            }),
                        },
                    },
                }
            );
            Between?.Invoke(Asked.Count);
            return Json(json);
        }

        private static JsonElement? Filter(JsonElement asked, string name) =>
            asked.TryGetProperty(name, out var filter) && filter.ValueKind == JsonValueKind.Object ? filter : null;
    }

    /// <summary><paramref name="count"/> paid orders, <c>o-0</c> on, each changed a second after the one before.</summary>
    private static Store StoreOf(int count)
    {
        var store = new Store();
        store.All.AddRange(Enumerable.Range(0, count).Select(i => new StoredOrder($"o-{i}", T0 + i * 1000L)));
        return store;
    }

    /// <summary>The ids one of the two reads returns — the automatic run's (paid) or the closure sweep's.</summary>
    private static async Task<List<string>> ReadIds(Store store, bool paid)
    {
        var client = Build(store.Wire());
        return paid
            ?
            [
                .. (await client.ListPaidOrdersChangedSinceAsync(Shop, Since, CancellationToken.None)).Value.Select(o =>
                    o.Id
                ),
            ]
            :
            [
                .. (await client.ListOrdersChangedSinceAsync(Shop, Since, CancellationToken.None)).Value.Select(o =>
                    o.Id
                ),
            ];
    }

    [Fact]
    public void TheAutomaticRunsRead_AsksForNobodysName()
    {
        // Asked every few minutes for every shop invoicing by itself: the buyer is read from the one order invoiced,
        // never from the page of orders the run only sorts through.
        Assert.DoesNotContain("customer", IkasGraphQlDocuments.ListPaidOrdersChangedSince, StringComparison.Ordinal);
        Assert.DoesNotContain("Address", IkasGraphQlDocuments.ListPaidOrdersChangedSince, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheChangedOrdersRead_AsksByUpdatedAt_AndNeverByPayment()
    {
        var store = new Store();

        var result = await Build(store.Wire()).ListOrdersChangedSinceAsync(Shop, Since, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var asked = Assert.Single(store.Asked);
        Assert.Equal(T0, asked.GetProperty("updatedAt").GetProperty("gte").GetInt64());
        // A refund leaves the payment OVER_PAID, so a paid-only filter would never see one.
        Assert.False(asked.TryGetProperty("orderPaymentStatus", out _));
        Assert.DoesNotContain(
            "orderPaymentStatus",
            IkasGraphQlDocuments.ListOrdersChangedSince,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("customer", IkasGraphQlDocuments.ListOrdersChangedSince, StringComparison.Ordinal);
        Assert.DoesNotContain("Address", IkasGraphQlDocuments.ListOrdersChangedSince, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheChangedOrdersRead_ReadsEveryPage_AndMapsTheLineStatuses()
    {
        var cancelledAt = new DateTimeOffset(2026, 10, 20, 9, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var store = StoreOf(IkasVariables.PageLimit);
        store.All.Add(
            new StoredOrder(
                "o-refunded",
                T0 + 900_000,
                "OVER_PAID",
                "PARTIALLY_REFUNDED",
                Lines: [("REFUNDED", 1), ("DELIVERED", 2)]
            )
        );
        store.All.Add(new StoredOrder("o-cancelled", T0 + 900_001, "OVER_PAID", "CANCELLED", cancelledAt));

        var result = await Build(store.Wire()).ListOrdersChangedSinceAsync(Shop, Since, CancellationToken.None);

        Assert.Equal(2, store.Asked.Count);
        Assert.Equal(IkasVariables.PageLimit + 2, result.Value.Count);

        var refunded = result.Value.Single(o => o.Id == "o-refunded");
        Assert.Equal("PARTIALLY_REFUNDED", refunded.Status);
        Assert.Equal("UNFULFILLED", refunded.PackageStatus);
        Assert.Equal([("REFUNDED", 1m), ("DELIVERED", 2m)], refunded.Lines.Select(l => (l.Status, l.Quantity)));

        var cancelled = result.Value.Single(o => o.Id == "o-cancelled");
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(cancelledAt), cancelled.CancelledAt);
        Assert.Empty(cancelled.Lines);
    }

    // ─── reading a "changed since" by key, never by page number ───────────────

    /// <summary>
    /// A refund between two pages takes an order out of the paid list. Paged by number, every order behind it moves up by
    /// one and the first of the next page slips onto the page already read: never read, and lost for good once the
    /// checkpoint moves past it — never invoiced by itself.
    /// </summary>
    [Fact]
    public async Task TheAutomaticRunsRead_AnOrderLeavingThePaidListMidRead_PushesNoOtherOrderPastTheRead()
    {
        var store = StoreOf(2 * IkasVariables.PageLimit + 10);
        store.Between = call =>
        {
            if (call == 1)
                store.Change(store.Answered[0][0], o => o with { Payment = "REFUNDED", UpdatedAt = T0 + 10_000_000 });
        };

        var ids = await ReadIds(store, paid: true);

        var stillPaid = store.All.Where(o => o.Payment != "REFUNDED").Select(o => o.Id);
        Assert.Empty(stillPaid.Except(ids));
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    /// <summary>
    /// An order changed during the read moves to the end of a list sorted by last change. One not read yet is read
    /// there; one already read is read again — and comes back once, as it stands now.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOrderChangedMidRead_IsStillRead_Once_AsItStandsNow(bool paid)
    {
        var store = StoreOf(2 * IkasVariables.PageLimit + 10);
        string alreadyRead = null!,
            notYetRead = null!;
        store.Between = call =>
        {
            if (call != 1)
                return;
            alreadyRead = store.Answered[0][3];
            notYetRead = store.All.First(o => !store.Answered[0].Contains(o.Id)).Id;
            store.Change(alreadyRead, o => o with { Status = "CANCELLED", UpdatedAt = T0 + 10_000_000 });
            store.Change(notYetRead, o => o with { Status = "CANCELLED", UpdatedAt = T0 + 10_000_001 });
        };

        var client = Build(store.Wire());
        var statuses = paid
            ? (await client.ListPaidOrdersChangedSinceAsync(Shop, Since, CancellationToken.None))
                .Value.Select(o => (o.Id, o.Status))
                .ToList()
            : (await client.ListOrdersChangedSinceAsync(Shop, Since, CancellationToken.None))
                .Value.Select(o => (o.Id, o.Status))
                .ToList();

        Assert.Equal(store.All.Select(o => o.Id).Order(), statuses.Select(o => o.Id).Order());
        Assert.Equal("CANCELLED", statuses.Single(o => o.Id == alreadyRead).Status);
        Assert.Equal("CANCELLED", statuses.Single(o => o.Id == notYetRead).Status);
    }

    /// <summary>
    /// The first call asks from the moment given; each next one from the last change the page before ended on, and —
    /// several orders may share that millisecond — leaves out the ones of it already read. Oldest change first, always
    /// the first page.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheNextCall_AsksFromTheLastChangeRead_LeavingOutWhatItAlreadyRead(bool paid)
    {
        var limit = IkasVariables.PageLimit;
        var store = StoreOf(limit + 5);
        var shared = T0 + (limit - 1) * 1000L;
        foreach (var id in new[] { $"o-{limit - 2}", $"o-{limit - 1}", $"o-{limit}" })
            store.Change(id, o => o with { UpdatedAt = shared });

        var ids = await ReadIds(store, paid);

        Assert.Equal(store.All.Select(o => o.Id).Order(), ids.Order());
        Assert.Equal(2, store.Asked.Count);

        var (first, next) = (store.Asked[0], store.Asked[1]);
        Assert.Equal(T0, first.GetProperty("updatedAt").GetProperty("gte").GetInt64());
        Assert.False(first.TryGetProperty("id", out var noId) && noId.ValueKind != JsonValueKind.Null);
        Assert.Equal(shared, next.GetProperty("updatedAt").GetProperty("gte").GetInt64());
        Assert.Equal(
            [$"o-{limit - 2}", $"o-{limit - 1}"],
            next.GetProperty("id").GetProperty("nin").EnumerateArray().Select(e => e.GetString()!).Order()
        );
        foreach (var asked in store.Asked)
        {
            Assert.Equal("updatedAt", asked.GetProperty("sort").GetString());
            Assert.Equal(1, asked.GetProperty("pagination").GetProperty("page").GetInt32());
            Assert.Equal(limit, asked.GetProperty("pagination").GetProperty("limit").GetInt32());
            Assert.Equal(
                paid,
                asked.TryGetProperty("orderPaymentStatus", out var payment) && payment.ValueKind != JsonValueKind.Null
            );
            if (paid)
                Assert.Equal(
                    ["OVER_PAID", "PAID", "PARTIALLY_PAID"],
                    payment.GetProperty("in").EnumerateArray().Select(e => e.GetString()!).Order()
                );
        }
    }

    /// <summary>
    /// More orders than a page changed in one millisecond — a bulk change in ikas. The cursor cannot pass that
    /// millisecond, so what it holds is read by leaving out what was read of it, a page at a time, and nothing loops.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MoreOrdersInOneMillisecondThanAPage_AreReadByLeavingOutWhatWasRead(bool paid)
    {
        var limit = IkasVariables.PageLimit;
        var store = new Store();
        store.All.AddRange(Enumerable.Range(0, 2 * limit + 5).Select(i => new StoredOrder($"o-{i}", T0 + 5)));

        var ids = await ReadIds(store, paid);

        Assert.Equal(store.All.Select(o => o.Id).Order(), ids.Order());
        Assert.Equal(3, store.Asked.Count);
        Assert.Equal(
            [T0, T0 + 5, T0 + 5],
            store.Asked.Select(asked => asked.GetProperty("updatedAt").GetProperty("gte").GetInt64())
        );
        Assert.Equal(limit, store.Asked[1].GetProperty("id").GetProperty("nin").GetArrayLength());
        Assert.Equal(2 * limit, store.Asked[2].GetProperty("id").GetProperty("nin").GetArrayLength());
    }

    /// <summary>
    /// A full page that brings nothing new — ikas ignoring the ids left out — fails the read instead of asking forever.
    /// </summary>
    [Fact]
    public async Task AFullPageThatBringsNothingNew_FailsTheRead()
    {
        var page = JsonSerializer.Serialize(
            new
            {
                data = new
                {
                    listOrder = new
                    {
                        count = IkasVariables.PageLimit,
                        data = Enumerable
                            .Range(0, IkasVariables.PageLimit)
                            .Select(i => new
                            {
                                id = $"o-{i}",
                                updatedAt = T0,
                                status = "CREATED",
                            }),
                    },
                },
            }
        );
        // Past ten calls the wire runs dry, so a read that does loop ends — and is caught by the assertions, not a hang.
        var calls = 0;
        var bounded = Answering(_ =>
            ++calls > 10 ? Json("""{"data":{"listOrder":{"count":0,"data":[]}}}""") : Json(page)
        );

        var result = await Build(bounded).ListOrdersChangedSinceAsync(Shop, Since, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.RequestRejected, result.Error);
        Assert.Equal(2, bounded.GraphQlCalls);
    }

    /// <summary>A full page whose last order says nothing of when it changed gives the cursor nowhere to go on from.</summary>
    [Fact]
    public async Task AFullPageWithoutWhenItsLastOrderChanged_FailsTheRead()
    {
        var page = JsonSerializer.Serialize(
            new
            {
                data = new
                {
                    listOrder = new
                    {
                        count = IkasVariables.PageLimit,
                        data = Enumerable
                            .Range(0, IkasVariables.PageLimit)
                            .Select(i => new { id = $"o-{i}", status = "CREATED" }),
                    },
                },
            }
        );
        var calls = 0;
        var wire = Answering(_ => ++calls > 10 ? Json("""{"data":{"listOrder":{"count":0,"data":[]}}}""") : Json(page));

        var result = await Build(wire).ListPaidOrdersChangedSinceAsync(Shop, Since, CancellationToken.None);

        Assert.Equal(MarketplaceErrors.RequestRejected, result.Error);
        Assert.Equal(1, wire.GraphQlCalls);
    }
}
