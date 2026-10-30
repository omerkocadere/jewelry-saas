using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Infrastructure.Services.Marketplace.Ikas;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Marketplace;

internal static class MarketplaceServiceExtensions
{
    /// <summary>
    /// The tenant's online channels — ikas today. The online orders read them live; the tracking panel's sync reads
    /// them every few minutes (<c>OrderTrackingSyncJob</c>). Nothing here writes to a channel but an invoice.
    /// </summary>
    internal static IServiceCollection AddMarketplaceInfrastructure(this IServiceCollection services)
    {
        // One budget per process: it counts every tenant's calls to ikas, whichever request makes them.
        services.AddSingleton<IkasCallBudget>();

        // No resilience handler: an auth refusal gets one token refresh inside IkasAdminApi and nothing else is retried,
        // because ikas locks an app out once a quarter of its calls in an hour fail.
        // No automatic redirects either: an invoice URL is checked against ikas's hosts, and a handler following a 302
        // on its own would carry the request past that check — IkasInvoiceFiles follows them itself, host by host. The
        // API's client follows none for the same reason: a redirect would carry the tenant's bearer token with it.
        ConfigureIkasHttp(services.AddHttpClient<IkasAdminApi>());
        ConfigureIkasHttp(services.AddHttpClient<IkasInvoiceFiles>());

        services.AddTransient<IkasSearchReader>();
        services.AddTransient<IIkasClient, IkasClient>();
        services.AddTransient<IIkasShopReader, IkasShopReader>();

        return services;
    }

    private static void ConfigureIkasHttp(IHttpClientBuilder builder) =>
        builder
            .ConfigureHttpClient(
                (provider, client) =>
                    client.Timeout = provider.GetRequiredService<IOptions<IkasOptions>>().Value.Timeout
            )
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
}
