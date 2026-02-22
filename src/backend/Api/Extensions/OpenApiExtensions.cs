using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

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
                (document, context, cancellationToken) =>
                {
                    document.Info.Title = "KuyumSmart API";
                    document.Info.Version = "v1";
                    document.Info.Description =
                        "KuyumSmart Jewelry Management System API - Comprehensive endpoints for product management, inventory tracking, and business operations";
                    return Task.CompletedTask;
                }
            );

            // Mark non-nullable C# properties as OpenAPI `required`.
            // .NET 10's OpenAPI generator does not do this by default, which causes
            // NSwag's markOptionalProperties:true to add `?` to every TypeScript property.
            options.AddSchemaTransformer(
                (schema, context, cancellationToken) =>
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
                        if (
                            nullInfo.WriteState is not NullabilityState.Nullable
                            && nullInfo.ReadState is not NullabilityState.Nullable
                        )
                            schema.Required.Add(prop.Name);
                    }

                    return Task.CompletedTask;
                }
            );
        });
        return services;
    }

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
