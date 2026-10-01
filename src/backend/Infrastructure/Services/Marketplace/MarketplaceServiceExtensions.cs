using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Infrastructure.Services.Marketplace.Ikas;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Marketplace;

internal static class MarketplaceServiceExtensions
{
    /// <summary>The shop's online channels — ikas today. Their orders are read live; nothing here runs in the background.</summary>
    internal static IServiceCollection AddMarketplaceInfrastructure(this IServiceCollection services)
    {
        // No resilience handler: an auth refusal gets one token refresh inside IkasClient and nothing else is retried,
        // because ikas locks an app out once a quarter of its calls in an hour fail.
        // No automatic redirects either: an invoice URL is checked against ikas's hosts, and a handler following
        // a 302 on its own would carry the request past that check. IkasClient follows them itself, host by host.
        services
            .AddHttpClient<IIkasClient, IkasClient>(
                (provider, client) => client.Timeout = provider.GetRequiredService<IOptions<IkasOptions>>().Value.Timeout
            )
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

        return services;
    }
}
