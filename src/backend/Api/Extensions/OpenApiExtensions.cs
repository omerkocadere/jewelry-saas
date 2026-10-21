using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace KuyumSmart.Api.Extensions;

public static class OpenApiExtensions
{
    private const string ProblemJson = "application/problem+json";
    private const string ProblemSchemaId = nameof(HttpValidationProblemDetails);

    public static IServiceCollection AddOpenApiWithSecurity(this IServiceCollection services)
    {
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer(
                static (document, context, _) =>
                {
                    document.Info.Title = "KuyumSmart API";
                    document.Info.Version = "v1";
                    document.Info.Description =
                        "KuyumSmart Jewelry Management System API - Comprehensive endpoints for product management, inventory tracking, and business operations";
                    return Task.CompletedTask;
                }
            );

            // Add Bearer security scheme definition to OpenAPI components.
            // This enables the Scalar UI "Authorize" button so developers can set their token.
            options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();

            // Describes the failure shapes no endpoint spells out for itself. Documentation only — the
            // generated TypeScript client is byte-identical without it, since Angular's HttpClient parses
            // an error body regardless of what the document declares. Kept because Scalar renders it and
            // it is what the contract actually returns.
            options.AddOperationTransformer(AddCommonResponsesAsync);

            // .NET 10 marks nothing as `required`, so every property reaches the client optional.
            // Measured: without this, 55 generated files differ and optional properties jump from
            // 13% to 31%.
            options.AddSchemaTransformer(static (schema, context, _) => MarkRequiredProperties(schema, context));

            // Puts the `code`/`traceId` extensions on the error schemas so the client gets them typed.
            options.AddSchemaTransformer(static (schema, context, _) => DescribeProblemExtensions(schema, context));

            options.AddSchemaTransformer(static (schema, context, _) => DescribeParsableAsText(schema, context));

            options.AddSchemaTransformer(static (schema, context, _) => KeepNullOutOfEnums(schema, context));

            options.AddDocumentTransformer(
                static (document, context, ct) => NameStreamPayloadsAsync(document, context, ct)
            );
        });
        return services;
    }

    /// <summary>
    /// Payloads a stream carries that no endpoint returns, so the document would otherwise not name them: the
    /// notification stream's 'order-arrived' events carry an <see cref="OrderArrival"/>, and the client types its handler
    /// with the generated model.
    /// </summary>
    private static readonly Type[] StreamPayloads = [typeof(OrderArrival)];

    private static async Task NameStreamPayloadsAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken ct
    )
    {
        foreach (var type in StreamPayloads)
        {
            var schema = await context.GetOrCreateSchemaAsync(type, cancellationToken: ct);

            // An enum the payload shares with the rest of the contract comes out drawn inline here. Point it at the
            // component the endpoints already name, or the client grows a second copy of it (`OrderArrivalChannel`
            // beside `OrderChannel`).
            foreach (var property in type.GetProperties())
            {
                var enumType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                var key = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                if (
                    enumType.IsEnum
                    && schema.Properties?.ContainsKey(key) == true
                    && document.Components?.Schemas?.ContainsKey(enumType.Name) == true
                )
                    schema.Properties[key] = new OpenApiSchemaReference(enumType.Name, document);
            }

            document.AddComponent(type.Name, schema);
        }
    }

    /// <summary>
    /// An enum is the list of its values, and "may be missing" is the property's to say — <c>oneOf</c> null | the enum —
    /// not the list's. The generator leaves <c>null</c> among the values of some enums that are nullable somewhere
    /// (<c>Karat?</c>), and Orval 8.42 reads it: every field naming that enum becomes <c>Karat | null</c> in the client,
    /// on a <c>purity</c> the server always fills, and a <c>Record&lt;InvoiceStatus, string&gt;</c> stops compiling.
    /// The fields that really may be null already say so on the property.
    /// </summary>
    private static Task KeepNullOutOfEnums(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        var type = context.JsonTypeInfo.Type;
        if (!(Nullable.GetUnderlyingType(type) ?? type).IsEnum || schema.Enum is not { } values)
            return Task.CompletedTask;

        schema.Enum = [.. values.Where(static value => value is not null)];
        return Task.CompletedTask;
    }

    /// <summary>
    /// A value the API binds through <see cref="IParsable{TSelf}"/> — <c>DayRange</c>'s <c>2026-09-29/2026-10-01</c> —
    /// travels as text, but the generator draws it from its properties as an object. The client would then send
    /// <c>Periods[0][from]=…</c>, which binds to nothing. Restricted to schemas drawn as objects, so the framework's own
    /// parsable types (<c>DateOnly</c>, <c>Guid</c>, numbers), already strings and numbers with formats, are untouched.
    /// </summary>
    private static Task DescribeParsableAsText(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        var type = context.JsonTypeInfo.Type;
        var parsable = type.GetInterfaces()
            .Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IParsable<>));
        if (!parsable || schema.Type != JsonSchemaType.Object)
            return Task.CompletedTask;

        schema.Type = JsonSchemaType.String;
        schema.Properties = null;
        schema.Required = null;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Declares the responses no endpoint spells out for itself.
    /// <para>
    /// Every request passes through <c>ValidationBehaviour</c>, so any operation can answer 400 with an
    /// RFC 9457 payload whose <c>errors</c> dictionary names the offending fields. Declaring the
    /// <em>schema</em> — not merely the status code — is what makes the generated client parse that body
    /// into a typed object; a bare status leaves the caller holding an unparsed string.
    /// </para>
    /// <para>
    /// 401/403 follow the endpoint's own authorization metadata. Operations that already declare any of
    /// these keep their own declaration: <c>TryAdd</c> never overwrites.
    /// </para>
    /// </summary>
    private static async Task AddCommonResponsesAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        operation.Responses ??= [];

        operation.Responses.TryAdd(
            StatusCodes.Status400BadRequest.ToString(),
            new OpenApiResponse
            {
                Description = "Bad Request",
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    [ProblemJson] = new() { Schema = await ProblemSchemaRefAsync(context, cancellationToken) },
                },
            }
        );

        var requiresAuth = context.Description.ActionDescriptor.EndpointMetadata.Any(static m => m is IAuthorizeData);

        if (!requiresAuth)
            return;

        operation.Responses.TryAdd(
            StatusCodes.Status401Unauthorized.ToString(),
            new OpenApiResponse { Description = "Unauthorized" }
        );
        operation.Responses.TryAdd(
            StatusCodes.Status403Forbidden.ToString(),
            new OpenApiResponse { Description = "Forbidden" }
        );
    }

    /// <summary>
    /// Registers <c>HttpValidationProblemDetails</c> as a document component once and returns a
    /// reference to it, so all 131 operations share the one schema.
    /// <para>
    /// <c>GetOrCreateSchemaAsync</c> returns an <see cref="OpenApiSchema"/>, never a reference, so
    /// assigning its result inlines the whole shape into every operation — measured: 125 inline copies
    /// made the generated client emit 250 anonymous model files instead of reusing the one named type.
    /// The <c>AddComponent</c> + <see cref="OpenApiSchemaReference"/> pair below is the shape
    /// Microsoft's own "Support for generating OpenApiSchemas in transformers" sample uses.
    /// </para>
    /// </summary>
    private static async Task<IOpenApiSchema> ProblemSchemaRefAsync(
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        var schema = await context.GetOrCreateSchemaAsync(
            typeof(HttpValidationProblemDetails),
            cancellationToken: cancellationToken
        );

        // Returns false once the component is registered, so every operation after the first only
        // takes the reference. It also registers the schema with the document's workspace, which a
        // hand-written `Components.Schemas[id] = ...` does not.
        context.Document?.AddComponent(ProblemSchemaId, schema);

        return new OpenApiSchemaReference(ProblemSchemaId, context.Document);
    }

    /// <summary>
    /// Describes the members every error body carries beyond RFC 9457: <c>code</c> from
    /// <c>CustomResults</c> and <c>traceId</c> from ASP.NET's problem-details writer.
    /// <para>
    /// Both travel in <c>ProblemDetails.Extensions</c>, a dictionary that .NET renders as no schema
    /// property at all — so the field the client branches on (<c>Subscription.SuspendedWriteAttempt</c>
    /// and friends) would otherwise be invisible to the generator and have to be hand-declared
    /// downstream. A new extension member stays invisible until it is named here.
    /// </para>
    /// </summary>
    private static Task DescribeProblemExtensions(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        var type = context.JsonTypeInfo.Type;
        if (type != typeof(ProblemDetails) && type != typeof(HttpValidationProblemDetails))
            return Task.CompletedTask;

        schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
        schema.Properties["code"] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = "Machine-readable error code, e.g. AiStudio.Asset.NotFound.",
        };
        schema.Properties["traceId"] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = "Correlates the failure with the server-side trace.",
        };
        schema.Properties["losses"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Array,
            Description =
                "Present only on Sale.Price.BelowCostNeedsConfirmation: the lines the shop would lose "
                + "on, so the screen can lay them out itself. `index` points back at the line the client "
                + "sent, in the order it sent them. Only an owner ever receives this — see "
                + "`SaleErrors.LineLoss`.",
            Items = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["side"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Description = "Which basket the line sits in: `Item` went out, `Tender` came in.",
                    },
                    ["index"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
                    ["agreed"] = new OpenApiSchema { Type = JsonSchemaType.Number, Format = "double" },
                    ["crossed"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Number,
                        Format = "double",
                        Description = "The line it crossed: a piece's cost, or the metal inside a purchase.",
                    },
                },
                Required = new HashSet<string>(StringComparer.Ordinal) { "side", "index", "agreed", "crossed" },
            },
        };
        schema.Properties["identification"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description =
                "Present on Identification.Required, Identification.LinkedQuestion and "
                + "Identification.VerificationUnusable: what the counter must do next and why. No name, no number "
                + "and no address — only amounts, dates and the fiş numbers of the earlier transactions counted.",
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["thresholdTry"] = new OpenApiSchema { Type = JsonSchemaType.Number, Format = "double" },
                ["amountTry"] = new OpenApiSchema { Type = JsonSchemaType.Number, Format = "double" },
                ["reason"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Description =
                        "`Amount`: this transaction alone reaches the threshold. `Linked`: with the earlier ones.",
                    Enum = [JsonValue.Create("Amount"), JsonValue.Create("Linked")],
                },
                ["linked"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    Description =
                        "The earlier transactions of the customer that count toward the threshold, oldest first.",
                    Items = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Properties = new Dictionary<string, IOpenApiSchema>
                        {
                            ["source"] = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Enum = [JsonValue.Create("Fis"), JsonValue.Create("CurrentAccountEntry")],
                            },
                            ["id"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
                            ["number"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null },
                            ["occurredAt"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "date-time" },
                            ["amountTry"] = new OpenApiSchema { Type = JsonSchemaType.Number, Format = "double" },
                        },
                        Required = new HashSet<string>(StringComparer.Ordinal)
                        {
                            "source",
                            "id",
                            "occurredAt",
                            "amountTry",
                        },
                    },
                },
            },
            Required = new HashSet<string>(StringComparer.Ordinal) { "thresholdTry", "amountTry", "reason", "linked" },
        };

        return Task.CompletedTask;
    }

    private static Task MarkRequiredProperties(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        if (context.JsonTypeInfo is not { Kind: JsonTypeInfoKind.Object } typeInfo)
            return Task.CompletedTask;

        schema.Required ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nullCtx = new NullabilityInfoContext();

        foreach (var prop in typeInfo.Properties)
        {
            if (prop.AttributeProvider is not PropertyInfo pi)
                continue;

            // A non-nullable CLR property is not automatically a schema property: route-bound ids and
            // dictionary bags like `ProblemDetails.Extensions` are serialized but never emitted as one.
            // Naming them in `required` produces a schema that requires a field it does not define.
            if (schema.Properties?.ContainsKey(prop.Name) != true)
                continue;

            // `HttpValidationProblemDetails.Errors` is non-nullable in C# but absent from most 400s:
            // those come from `CustomResults.BuildProblem` and carry no field dictionary. Required, it
            // would be a promise the API does not keep and every client would correct it downstream.
            // Compared case-insensitively: `prop.Name` is the JSON name (`errors`), not the CLR one.
            if (
                typeInfo.Type == typeof(HttpValidationProblemDetails)
                && string.Equals(
                    prop.Name,
                    nameof(HttpValidationProblemDetails.Errors),
                    StringComparison.OrdinalIgnoreCase
                )
            )
                continue;

            var nullInfo = nullCtx.Create(pi);
            if (IsNonNullable(nullInfo))
                schema.Required.Add(prop.Name);
        }

        return Task.CompletedTask;
    }

    private static bool IsNonNullable(NullabilityInfo nullInfo) =>
        nullInfo.WriteState is not NullabilityState.Nullable && nullInfo.ReadState is not NullabilityState.Nullable;

    public static WebApplication UseOpenApiWithSecurity(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
            return app;

        app.MapOpenApi();
        app.MapScalarApiReference();
        return app;
    }
}

/// <summary>
/// Adds the Bearer security scheme definition to the OpenAPI document components.
/// This enables the Scalar/Swagger UI "Authorize" button so API consumers can supply
/// their access token when testing protected endpoints.
///
/// How it works: AddIdentityApiEndpoints registers both cookie and Bearer schemes.
/// At runtime we confirm "Bearer" is actually registered before patching the document,
/// so this transformer is a no-op when Bearer auth is absent.
/// </summary>
internal sealed class BearerSecuritySchemeTransformer(IAuthenticationSchemeProvider authenticationSchemeProvider)
    : IOpenApiDocumentTransformer
{
    public async Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        var schemes = await authenticationSchemeProvider.GetAllSchemesAsync();
        if (!schemes.Any(s => s.Name == IdentityConstants.BearerScheme))
            return;

        document.Components ??= new();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[IdentityConstants.BearerScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            In = ParameterLocation.Header,
            BearerFormat = "JWT",
        };
    }
}
