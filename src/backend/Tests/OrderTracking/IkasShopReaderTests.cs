using System.Net;
using System.Text;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Infrastructure.Services.Marketplace.Ikas;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The tracking panel's reads of ikas, against answers shaped as a live store gave them on 2026-10-15: the parcel's
/// tracking number on its package, the customer's text as a TEXT option, epoch milliseconds, money as floats.
/// </summary>
public class IkasShopReaderTests
{
    private const string TokenUrl = "https://api.myikas.com/api/admin/oauth/token";
    private const string GraphQlUrl = "https://api.myikas.com/api/v2/admin/graphql";

    private static readonly IkasCredentials Tenant = new("client-1", "s_secret", "1:1:100");

    private sealed class Wire(Func<string?, string> graphQl) : HttpMessageHandler
    {
        public List<string?> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (request.RequestUri!.AbsoluteUri == TokenUrl)
                return Json("""{"access_token":"tok-1","token_type":"Bearer","expires_in":14400}""");

            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Bodies.Add(body);
            return Json(graphQl(body));
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private static IkasShopReader Build(Wire wire)
    {
        var options = Microsoft.Extensions.Options.Options.Create(
            new IkasOptions { TokenUrl = TokenUrl, GraphQlUrl = GraphQlUrl }
        );
        var services = new ServiceCollection();
        services.AddHybridCache();
        var cache = services.BuildServiceProvider().GetRequiredService<HybridCache>();
        return new IkasShopReader(
            new IkasAdminApi(
                new HttpClient(wire),
                cache,
                new IkasCallBudget(options),
                options,
                NullLogger<IkasAdminApi>.Instance
            )
        );
    }

    private const string OneOrder = """
        {"data":{"listOrder":{"count":1,"data":[{
          "id":"o-1","orderNumber":"1001","orderedAt":1759864680000,"status":"CREATED","orderPackageStatus":"FULFILLED",
          "cancelledAt":null,"deliveredAt":null,"customerOrderCount":2,"note":null,"giftPackageNote":"İyi ki varsın",
          "totalFinalPrice":1359.0,
          "customer":{"fullName":"Pınar Deniz","phone":"+905530130182"},
          "shippingAddress":{"firstName":"Pınar","lastName":"Deniz","phone":"+905530130182","addressLine1":"Gül sk. 3",
            "addressLine2":"D:4","city":{"name":"İstanbul"},"district":{"name":"Silivri"}},
          "paymentMethods":[{"type":"CASH_ON_DELIVERY"}],
          "shippingLines":[{"finalPrice":60.0}],
          "orderPackages":[{"createdAt":1759951080000,"trackingInfo":{"cargoCompany":"DHL eCommerce",
            "trackingNumber":"815962074690","trackingLink":"https://kargotakip.dhlecommerce.com.tr/?takipNo=815962074690"}}],
          "orderLineItems":[{"id":"l-1","quantity":1,"finalUnitPrice":1299.0,"discountPrice":null,"price":1299.0,"status":"FULFILLED",
            "variant":{"name":"Baş Harf Eş Kolyesi","productId":"p-1","mainImageId":"img-1",
              "variantValues":[{"variantTypeName":"Zincir Uzunluğu","variantValueName":"70 cm"}]},
            "options":[{"name":"harflerinizi yazınız","type":"TEXT","values":[{"value":"Büyük harf K küçük harf İ"}]}]}]
        }]}}}
        """;

    [Fact]
    public async Task AnOrder_IsReadWithItsParcelAndTheCustomersText()
    {
        var reader = Build(new Wire(_ => OneOrder));

        var read = await reader.ListOrdersChangedSinceAsync(Tenant, DateTimeOffset.UnixEpoch, CancellationToken.None);

        var order = Assert.Single(read.Value);
        Assert.Equal("Pınar Deniz", order.RecipientName);
        Assert.Equal("Gül sk. 3 D:4", order.AddressLine);
        Assert.Equal(("İstanbul", "Silivri"), (order.City, order.District));
        Assert.Equal("815962074690", order.TrackingNumber);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1759951080000), order.ShippedAt);
        Assert.Equal(60m, order.ShippingFee);
        Assert.Equal(2, order.CustomerOrderCount);
        var line = Assert.Single(order.Lines);
        Assert.Equal("Büyük harf K küçük harf İ", Assert.Single(line.TextOptions).Value);
        Assert.Equal("70 cm", Assert.Single(line.VariantValues).ValueName);
        Assert.Equal(1299m, line.UnitPrice);
    }

    /// <summary>Changed-since is a variable, in epoch milliseconds, never spliced into the query.</summary>
    [Fact]
    public async Task TheCheckpoint_TravelsAsAVariable()
    {
        var wire = new Wire(_ => """{"data":{"listOrder":{"count":0,"data":[]}}}""");
        var since = new DateTimeOffset(2026, 10, 15, 6, 0, 0, TimeSpan.Zero);

        await Build(wire).ListOrdersChangedSinceAsync(Tenant, since, CancellationToken.None);

        var body = Assert.Single(wire.Bodies)!;
        Assert.Contains($"\"gte\":{since.ToUnixTimeMilliseconds()}", body);
        Assert.DoesNotContain(
            since.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
            body.Split("\"variables\"")[0]
        );
    }

    [Fact]
    public async Task AProduct_CarriesEveryValueOfItsTypes_AndItsPrompt()
    {
        var reader = Build(
            new Wire(body =>
                body!.Contains("ListOptionSets")
                    ? """{"data":{"listProductOptionSet":[{"id":"set-1","options":[{"name":"Harflerinizi yazınız","type":"TEXT","order":0}]}]}}"""
                    : """
                        {"data":{"listProduct":{"count":1,"hasNext":false,"data":[{"id":"p-1","name":"Aile Kolyesi","deleted":false,
                          "productOptionSetId":"set-1","variants":[
                            {"isActive":true,"deleted":false,"variantValues":[{"variantTypeName":"Zincir Uzunluğu","variantValueName":"50 cm"}],
                              "images":[{"imageId":"img-2","isMain":false,"order":1},{"imageId":"img-1","isMain":true,"order":0}],
                              "prices":[{"sellPrice":1859.0,"discountPrice":null}]},
                            {"isActive":true,"deleted":false,"variantValues":[{"variantTypeName":"Zincir Uzunluğu","variantValueName":"60 cm"}],
                              "images":[],"prices":[{"sellPrice":1859.0,"discountPrice":null}]}]}]}}}
                        """
            )
        );

        var product = Assert.Single((await reader.ListProductsAsync(Tenant, CancellationToken.None)).Value);

        Assert.Equal("img-1", product.MainImageId);
        Assert.Equal(1859m, product.Price);
        Assert.Equal("Harflerinizi yazınız", product.PersonalizationPrompt);
        var type = Assert.Single(product.Variants);
        Assert.Equal(["50 cm", "60 cm"], type.Values);
        Assert.True(product.IsActive);
    }
}
