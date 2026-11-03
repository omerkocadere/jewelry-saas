using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Infrastructure.Services.Background;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.OrderTracking;

internal static class OrderTrackingServiceExtensions
{
    /// <summary>The order-tracking panel: its web-shop sync and the ring of a new order on the open pages.</summary>
    /// <remarks>The ikas reader it uses is the online orders' wire (<c>AddMarketplaceInfrastructure</c>).</remarks>
    internal static IServiceCollection AddOrderTrackingInfrastructure(this IServiceCollection services)
    {
        // One bus for the process: an order saved on one request rings on every page the tenant has open.
        services.AddSingleton<IOrderArrivalBus, OrderArrivalBus>();
        // And one for changes to the orders already there, which the save itself publishes (OrderChangeInterceptor).
        services.AddSingleton<IOrderChangeBus, OrderChangeBus>();

        // One DHL write per tenant at a time (an upload, a tie, an untie).
        services.AddScoped<IDhlWriteLock, SqlDhlWriteLock>();

        services.AddScoped<OrderTrackingSyncJob>();
        services.AddScoped<IOrderTrackingSyncScheduler>(provider =>
            provider.GetRequiredService<OrderTrackingSyncJob>()
        );
        return services;
    }
}
