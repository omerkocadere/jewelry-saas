using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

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

            // Add 401/403 responses to all endpoints that require authorization.
            options.AddOperationTransformer(static (operation, context, _) => AddAuthResponses(operation, context));

            // Mark non-nullable C# properties as OpenAPI `required`.
            // .NET 10's OpenAPI generator does not do this by default, which causes
            // NSwag's markOptionalProperties:true to add `?` to every TypeScript property.
            options.AddSchemaTransformer(static (schema, context, _) => MarkRequiredProperties(schema, context));
        });
        return services;
    }

    private static Task AddAuthResponses(OpenApiOperation operation, OpenApiOperationTransformerContext context)
    {
        var requiresAuth = context.Description.ActionDescriptor.EndpointMetadata.Any(static m => m is IAuthorizeData);

        if (!requiresAuth)
            return Task.CompletedTask;

        operation.Responses ??= [];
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

    private static bool IsNonNullable(NullabilityInfo nullInfo) =>
        nullInfo.WriteState is not NullabilityState.Nullable && nullInfo.ReadState is not NullabilityState.Nullable;

    public static WebApplication UseOpenApiWithSecurity(this WebApplication app)
    {
        app.MapOpenApi();
        app.UseSwaggerUi(settings =>
        {
            settings.Path = "/swagger";
            settings.DocumentPath = "/openapi/v1.json";
        });
        return app;
    }
}
