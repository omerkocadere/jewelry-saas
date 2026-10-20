using System.Text.Json.Nodes;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.CurrentAccounts.Export;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Application.Sales.Invoicing.Common;
using KuyumSmart.Application.TenantInvoicing.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// What the OpenAPI document says of the shapes the browser used to work out for itself — the document the TypeScript
/// client is generated from, so what is pinned here is what the client's types will be.
/// </summary>
/// <remarks>
/// <para>Each of these answers a rule the server owns that a screen was re-deriving: who may decide a kasa transfer,
/// whether the automatic run is running, which invoicing modes are on offer, what a notification carries, that a piece
/// has no price. Saying the fact on the DTO only helps if the generated type can hold it — a boolean the document calls
/// optional, or a payload it calls a string, puts the guessing straight back.</para>
///
/// <para><b>The app's own document pipeline, over a handful of endpoints mapped here.</b> The schema transformers and the
/// JSON options are the real ones (<see cref="OpenApiExtensions.AddOpenApiWithSecurity"/>,
/// <see cref="JsonExtensions.AddJsonDefaults"/>); the endpoints are stand-ins that return the real types, because
/// mapping the real groups needs every service they inject. So this pins schemas, not routes.</para>
///
/// <para>No port is opened: the host starts on a server that listens to nothing, which is all the document provider
/// needs to see the endpoints.</para>
/// </remarks>
public class OpenApiContractTests
{
    /// <summary>A server that listens to nothing — the host starts, the endpoints are wired, no socket is bound.</summary>
    private sealed class NoServer : IServer
    {
        public IFeatureCollection Features { get; } = new FeatureCollection();

        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
            where TContext : notnull => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Dispose() { }
    }

    private static readonly Lazy<Task<JsonNode>> Document = new(BuildAsync);

    private static async Task<JsonNode> BuildAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IServer, NoServer>();
        builder.Services.AddAuthentication();
        builder.Services.AddJsonDefaults();
        builder.Services.AddOpenApiWithSecurity();

        await using var app = builder.Build();
        app.MapGet("/notifications", () => TypedResults.Ok(new List<NotificationDto>()));
        app.MapGet("/notifications/stream", () => Results.Ok()).Produces<NotificationSseEvent>();
        app.MapGet("/vault-transfer", () => Results.Ok()).Produces<VaultTransferDto>();
        app.MapGet("/invoicing-settings", () => Results.Ok()).Produces<InvoicingSettingsDto>();
        app.MapGet("/tenant-invoicing", () => Results.Ok()).Produces<TenantInvoicingDto>();
        app.MapGet("/sale-invoice", () => Results.Ok()).Produces<SaleInvoiceDto>();
        app.MapGet("/product", () => Results.Ok()).Produces<ProductSummaryDto>();
        app.MapGet(
            "/statement/{counterpartyId:int}/export",
            ([AsParameters] GetCurrentAccountStatementExportQuery query) => Results.Ok()
        );

        await app.StartAsync();

        var document = await app
            .Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1")
            .GetOpenApiDocumentAsync();

        return JsonNode.Parse(await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1))!;
    }

    private static async Task<JsonNode> SchemaAsync(string name) =>
        (await Document.Value)["components"]!["schemas"]![name]
        ?? throw new Xunit.Sdk.XunitException($"The document has no schema named {name}.");

    private static string[] Required(JsonNode schema) =>
        [.. schema["required"]!.AsArray().Select(name => name!.GetValue<string>())];

    private static string Ref(string schema) => $"#/components/schemas/{schema}";

    /// <summary>Asserts that <paramref name="property"/> is one the client can count on: there, and exactly <paramref name="type"/>.</summary>
    private static void AssertAlways(JsonNode schema, string property, string type)
    {
        Assert.Contains(property, Required(schema));
        Assert.Equal(type, schema["properties"]![property]!["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task AStatementsPeriod_MayBeLeftOut_AndItsUnitMayNot()
    {
        var parameters = (await Document.Value)["paths"]!["/statement/{counterpartyId}/export"]!["get"]!["parameters"]!
            .AsArray()
            .ToDictionary(p => p!["name"]!.GetValue<string>(), p => p!["required"]?.GetValue<bool>() ?? false);

        // The client used to have to send both ends, and made one up. Optional here is what lets it send neither.
        Assert.False(parameters["From"]);
        Assert.False(parameters["To"]);
        Assert.True(parameters["Unit"]);
        Assert.True(parameters["counterpartyId"]);
    }

    [Fact]
    public async Task AKasaTransfer_SaysWhatItsReaderMayDo()
    {
        var transfer = await SchemaAsync("VaultTransferDto");

        AssertAlways(transfer, "canReview", "boolean");
        AssertAlways(transfer, "canCancel", "boolean");
    }

    [Fact]
    public async Task TheInvoicingSettings_SayWhetherTheRunIsRunning()
    {
        var settings = await SchemaAsync("InvoicingSettingsDto");

        AssertAlways(settings, "autoIssueStalled", "boolean");
        // The moment the screen prints beside that verdict is still sent.
        Assert.Contains("autoIssueCheckedUntil", Required(settings));
    }

    [Fact]
    public async Task ATenantsInvoicing_ListsTheModesOnOffer()
    {
        var invoicing = await SchemaAsync("TenantInvoicingDto");

        AssertAlways(invoicing, "selectableModes", "array");
        Assert.Equal(
            Ref("InvoicingMode"),
            invoicing["properties"]!["selectableModes"]!["items"]!["$ref"]!.GetValue<string>()
        );
    }

    [Fact]
    public async Task AFissInvoice_IsAnsweredWithTheBadgeBesideIt()
    {
        var answer = await SchemaAsync("SaleInvoiceDto");

        Assert.Equal(["invoice", "badge"], Required(answer));
        Assert.Equal(Ref("InvoiceStateDto"), answer["properties"]!["invoice"]!["$ref"]!.GetValue<string>());
        Assert.Equal(Ref("SaleInvoiceBadgeDto"), answer["properties"]!["badge"]!["$ref"]!.GetValue<string>());
    }

    [Fact]
    public async Task APiecesPrice_MayBeNone()
    {
        var price = (await SchemaAsync("ProductSummaryDto"))["properties"]!["price"]!;

        // "No price" is null, not the number 0 a reader had to know not to believe.
        Assert.Equal(["null", "number"], price["type"]!.AsArray().Select(type => type!.GetValue<string>()).Order());
    }

    [Theory]
    [InlineData("NotificationDto")]
    [InlineData("NotificationSseEvent")]
    public async Task ANotificationsPayload_IsATypedObject_OnTheListAndOnTheLivePush(string carrier)
    {
        var payload = (await SchemaAsync(carrier))["properties"]!["payload"]!;

        // A reference to the union — not "type: string", which is all a string of JSON could ever be called.
        Assert.Contains("payload", Required(await SchemaAsync(carrier)));
        Assert.Equal(Ref("NotificationPayload"), payload["$ref"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheNotificationPayload_IsAUnionOfItsShapes_ToldApartByKind()
    {
        var union = await SchemaAsync("NotificationPayload");
        var discriminator = union["discriminator"]!;

        Assert.Equal("kind", discriminator["propertyName"]!.GetValue<string>());
        Assert.Equal(["kind"], Required(union));

        var shapes = discriminator["mapping"]!
            .AsObject()
            .ToDictionary(kind => kind.Key, kind => kind.Value!.GetValue<string>());
        // Ordinal on every side: a culture's order is the machine's, and this one runs on Turkish ones too.
        Assert.Equal(
            [
                "AutoInvoicingHalted",
                "ComplianceListUnavailable",
                "ComplianceReview",
                "InvoiceNotIssued",
                "InvoicedOrderClosed",
                "Transfer",
                "VaultTransfer",
            ],
            shapes.Keys.Order(StringComparer.Ordinal)
        );
        Assert.Equal(
            shapes.Values.Order(StringComparer.Ordinal),
            union["anyOf"]!.AsArray().Select(shape => shape!["$ref"]!.GetValue<string>()).Order(StringComparer.Ordinal)
        );

        // Each shape says its own kind as the one value it can have, which is what lets the client narrow on it.
        foreach (var (kind, reference) in shapes)
        {
            var shape = await SchemaAsync(reference[Ref(string.Empty).Length..]);
            Assert.Equal(
                [kind],
                shape["properties"]!["kind"]!["enum"]!.AsArray().Select(value => value!.GetValue<string>())
            );
        }
    }

    [Fact]
    public async Task AnEnum_NeverListsNullAmongItsValues()
    {
        // Whether a value may be missing is the property's to say, not the enum's: an enum carrying null makes every
        // field that names it nullable to the client — `Karat | null` on a field the server always fills.
        var schemas = (await Document.Value)["components"]!["schemas"]!.AsObject();

        var nullable = schemas
            .Where(schema => schema.Value!["enum"] is JsonArray values && values.Any(value => value is null))
            .Select(schema => schema.Key)
            .Order();

        Assert.Empty(nullable);
    }

    [Fact]
    public async Task AFieldThatMayBeMissing_StillSaysSoOnItsOwn_WhenItsEnumNoLongerDoes()
    {
        // A coin line has no purity: `Karat?`. Keeping null out of the enum must not make the field look filled.
        var purity = (await SchemaAsync("ValuableRefDto"))["properties"]!["purity"]!["oneOf"]!.AsArray();

        Assert.Contains(purity, branch => branch!["type"]?.GetValue<string>() == "null");
        Assert.Contains(purity, branch => branch!["$ref"]?.GetValue<string>() == Ref("Karat"));
    }

    [Fact]
    public async Task EachNotificationShape_DescribesItsOwnMembers()
    {
        var kasaTransfer = await SchemaAsync("NotificationPayloadVaultTransferNotificationPayload");
        Assert.Equal(
            ["sourceVaultId", "targetVaultId", "sourceVaultName", "targetVaultName", "itemCount", "actorName"],
            Required(kasaTransfer)
        );

        // A halt's reason is the enum by name — the bell looks its words up by it.
        var halted = await SchemaAsync("NotificationPayloadAutoInvoicingHaltedPayload");
        Assert.Equal(Ref("AutoIssueHalt"), halted["properties"]!["reason"]!["$ref"]!.GetValue<string>());

        // A sale left without an invoice names the order or the fiş, never both: each may be null.
        var notInvoiced = await SchemaAsync("NotificationPayloadInvoiceNotIssuedPayload");
        Assert.Contains(
            "null",
            notInvoiced["properties"]!["orderId"]!["type"]!.AsArray().Select(type => type!.GetValue<string>())
        );
        Assert.Contains(
            "null",
            notInvoiced["properties"]!["saleDocumentId"]!["type"]!.AsArray().Select(type => type!.GetValue<string>())
        );

        // A review names the one to open and nothing else: no name, no number, no word for why.
        var review = await SchemaAsync("NotificationPayloadComplianceReviewPayload");
        Assert.Equal(["matchId"], Required(review));
    }
}
