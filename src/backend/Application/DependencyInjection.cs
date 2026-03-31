using System.Reflection;
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
            cfg.AddOpenBehavior(typeof(UnhandledExceptionBehaviour<,>));
            cfg.AddOpenBehavior(typeof(LoggingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(ValidationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(TenantValidationBehaviour<,>));
            cfg.AddOpenBehavior(typeof(PerformanceBehaviour<,>));
            cfg.AddOpenBehavior(typeof(CachingBehaviour<,>));
            cfg.AddOpenBehavior(typeof(CacheInvalidationBehaviour<,>));
        });

        // Options validation - Will fail at startup if configuration is invalid
        services.AddSingleton<IValidateOptions<SubscriptionOptions>, SubscriptionOptionsValidator>();

        // Application services (business logic only, no infrastructure dependencies)
        services.AddScoped<ISubscriptionLimitService, SubscriptionLimitService>();
        services.AddScoped<ISubscriptionStatusChangeNotifier, SubscriptionStatusChangeNotifier>();
        services.AddScoped<ImageCleanupOrchestrator>();

        return services;
    }
}
