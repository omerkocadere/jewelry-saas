using System.Text.Json;
using System.Text.Json.Serialization;

namespace KuyumSmart.Api.Extensions;

public static class JsonExtensions
{
    /// <summary>
    /// HTTP JSON serialization defaults for the whole API.
    /// </summary>
    public static IServiceCollection AddJsonDefaults(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options =>
        {
            // Without this, enums serialize as ordinals and the generated client types 35 of them as
            // bare numbers — measured, not assumed.
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());

            // No DictionaryKeyPolicy here on purpose: the field-validation dictionary is the only one
            // that needs renaming, and `CustomResults` does it per segment when it builds the
            // response. A policy here would rewrite every other dictionary the API returns.

            // `JsonSerializerDefaults.Web` accepts a number written as a string (`{"id": "5"}`), and the
            // OpenAPI generator reports that faithfully: every integer becomes `["integer", "string"]`,
            // which a client generator turns into `number | string` for all 236 of them. Nothing here
            // sends numbers as strings — the generated clients are typed — so the tolerance buys us
            // nothing and costs an awkward type everywhere. Form posts are unaffected: `[FromForm]`
            // binds through the model binder, not this serializer.
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });

        return services;
    }
}
