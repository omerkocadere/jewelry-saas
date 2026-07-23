using System.Reflection;
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Products.Export;
using KuyumSmart.Application.Tenants.Common;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        // Mapster - Register all IRegister implementations
        TypeAdapterConfig.GlobalSettings.Scan(assembly);

        services.AddValidatorsFromAssembly(assembly);

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(LoggingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(TenantValidationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(ModuleGateBehaviour<,>));
            cfg.AddOpenBehavior(typeof(PerformanceBehaviour<,>));
            cfg.AddOpenBehavior(typeof(CachingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(CacheInvalidationBehaviour<,>));
        });

        // Export builders — keyed by ExportFormat so the handler can inject each by its
        // format key and select at runtime without coupling to concrete types.
        services.AddKeyedSingleton<IExportBuilder, ExcelBuilder>(ExportFormat.Excel);
        services.AddKeyedSingleton<IExportBuilder, CsvBuilder>(ExportFormat.Csv);

        // Application services (business logic only, no infrastructure dependencies)
        services.AddScoped<ISubscriptionLimitService, SubscriptionLimitService>();
        services.AddScoped<TenantProvisioningService>();
        services.AddScoped<SubscriptionStatusChangeNotifier>();
        services.AddScoped<AiStudioAssetEventNotifier>();

        return services;
    }
}
