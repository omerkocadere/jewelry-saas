using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace KuyumSmart.Api.Extensions;

public static class OpenApiExtensions
{
    public static IServiceCollection AddOpenApiWithSecurity(this IServiceCollection services)
    {
        // Configure JSON options for enum serialization
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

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

            // Add 401/403 responses to all endpoints that require authorization.
            options.AddOperationTransformer(static (operation, context, _) => AddAuthResponses(operation, context));

            // Mark non-nullable C# properties as OpenAPI `required`.
            // .NET 10's OpenAPI generator does not do this by default, which causes
            // NSwag's markOptionalProperties:true to add `?` to every TypeScript property.
            options.AddSchemaTransformer(static (schema, context, _) => MarkRequiredProperties(schema, context));

            // .NET 10's OpenAPI generator emits IFormFile as an empty object component schema instead of a
            // binary string. NSwag then references an undefined `FileParameter` TypeScript type (compile error)
            // for single-file uploads. Rewriting the IFormFile schema to `{ type: string, format: binary }`
            // makes NSwag emit and use a proper FileParameter. Applies to every file-upload endpoint.
            options.AddSchemaTransformer(static (schema, context, _) => MapFormFileToBinary(schema, context));

            // ...and inline that binary schema into multipart request bodies. NSwag only emits the
            // FileParameter type for an *inline* binary form property — a `$ref` to a binary component is
            // not recognized as a file, so the reference must be replaced with an inline binary schema.
            options.AddDocumentTransformer(static (document, _, _) => InlineBinaryFormProperties(document));

            // Fix: .NET 10 bug (dotnet/aspnetcore#65017) — when an enum type is used as both
            // nullable and non-nullable in the same API surface, the shared component schema
            // gets a spurious `null` appended to its `enum` values array.
            // NSwag interprets any enum schema containing `null` as unresolvable and emits an
            // anonymous TypeScript interface (e.g. `FixedCostCurrency`, `SoldCurrencyCode`)
            // instead of the actual named enum type (`DisplayCurrency`, etc.).
            // Workaround: strip `null` from all enum component schemas after generation.
            // Nullability at usage sites is already expressed via `oneOf: [{type: null}, {$ref}]`
            // so removing it from the component schema is correct and safe.
            // Remove this transformer once aspnetcore#65251 is merged and shipped.
            options.AddDocumentTransformer(static (document, _, _) => PruneNullFromEnumSchemas(document));
        });
        return services;
    }

    private static Task AddAuthResponses(OpenApiOperation operation, OpenApiOperationTransformerContext context)
    {
        operation.Responses ??= [];
        operation.Responses.TryAdd(
            StatusCodes.Status400BadRequest.ToString(),
            new OpenApiResponse { Description = "Bad Request" }
        );

        var requiresAuth = context.Description.ActionDescriptor.EndpointMetadata.Any(static m => m is IAuthorizeData);

        if (!requiresAuth)
            return Task.CompletedTask;

        operation.Responses.TryAdd(
            StatusCodes.Status401Unauthorized.ToString(),
            new OpenApiResponse { Description = "Unauthorized" }
        );
        operation.Responses.TryAdd(
            StatusCodes.Status403Forbidden.ToString(),
            new OpenApiResponse { Description = "Forbidden" }
        );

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

            var nullInfo = nullCtx.Create(pi);
            if (IsNonNullable(nullInfo))
                schema.Required.Add(prop.Name);
        }

        return Task.CompletedTask;
    }

    private static Task MapFormFileToBinary(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        if (context.JsonTypeInfo.Type != typeof(IFormFile))
            return Task.CompletedTask;

        schema.Type = JsonSchemaType.String;
        schema.Format = "binary";
        schema.Properties?.Clear();
        schema.Required?.Clear(); // string schema must not carry an object `required` list (set by MarkRequiredProperties)
        return Task.CompletedTask;
    }

    private static Task InlineBinaryFormProperties(OpenApiDocument document)
    {
        var requestSchemas =
            from pathItem in document.Paths.Values
            from operation in pathItem.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>()
            from mediaType in operation.RequestBody?.Content?.Values ?? Enumerable.Empty<OpenApiMediaType>()
            let properties = mediaType.Schema?.Properties
            where properties is not null
            select properties;

        foreach (var properties in requestSchemas)
            InlineBinaryProperties(properties);

        return Task.CompletedTask;
    }

    private static void InlineBinaryProperties(IDictionary<string, IOpenApiSchema> properties)
    {
        foreach (var key in properties.Keys.ToList())
        {
            // The IFormFile component was already rewritten to binary; a reference proxies its Format, so any
            // binary-format property (ref or inline) is replaced with a fresh inline binary schema that NSwag
            // recognizes as a file.
            if (properties[key].Format == "binary")
                properties[key] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" };
        }
    }

    private static bool IsNonNullable(NullabilityInfo nullInfo) =>
        nullInfo.WriteState is not NullabilityState.Nullable && nullInfo.ReadState is not NullabilityState.Nullable;

    private static Task PruneNullFromEnumSchemas(OpenApiDocument document)
    {
        if (document.Components?.Schemas is null)
            return Task.CompletedTask;

        foreach (var entry in document.Components.Schemas.Values)
        {
            if (entry is OpenApiSchema { Enum.Count: > 0 } schema)
                schema.Enum.Remove(null!);
        }

        return Task.CompletedTask;
    }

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
