using System.Reflection;
using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Helpers;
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

        // The drawer's single writer. Scoped, because it holds the DbContext it queues into and the
        // has rates it has already resolved on this unit of work.
        services.AddScoped<Vaults.Common.VaultPosting>();

        // The mirror of the writer: turns the ledger back into what it cost. Scoped for the DbContext
        // it reads through, and shared so the position report and the command that resets a cost can
        // never disagree about the number one of them is overwriting.
        services.AddScoped<Vaults.Common.VaultPositionReader>();

        // The same mirror, narrowed to the valuables on one fiş — a sale asks it what the drawer paid
        // before it can say what a payout earned. Separate from the reader above because it is read on
        // the write path and must not drag the whole position in with it.
        services.AddScoped<Vaults.Common.VaultCarryingValues>();
        services.AddScoped<TenantProvisioningService>();
        services.AddScoped<SubscriptionStatusChangeNotifier>();
        services.AddScoped<AiStudioAssetEventNotifier>();

        return services;
    }
}
