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

        // Scoped so that VaultPosting and the fiş handler share one instance: both read the rate for
        // the same unit of work, and two instances would mean two answers.
        services.AddScoped<Vaults.Common.PureGoldRates>();

        // The drawer's single writer. Scoped, because it holds the DbContext it queues into and the
        // positions it has already advanced on this unit of work.
        services.AddScoped<Vaults.Common.VaultPosting>();

        // This shop's milyem and çarpan rows, scoped to its tenant explicitly — see the type for why
        // the global filter cannot answer that question. Shared by the board builder and the POS
        // quote path so the two cannot scope it differently, and read once per request.
        services.AddScoped<Valuables.Common.TenantRateSheet>();

        // The shop's multipliers and the day's rates, read once and frozen into a board. Scoped for
        // the same reason PureGoldRates is: every leg of one document has to be measured against one
        // reading, or the difference between its two sides is a profit nobody made.
        services.AddScoped<Valuables.Common.Valuer>();

        // The mirror of the writer: turns the ledger back into what it cost. Scoped for the DbContext
        // it reads through, and shared so the position report and the command that resets a cost can
        // never disagree about the number one of them is overwriting.
        services.AddScoped<Vaults.Common.VaultPositionReader>();

        // Gives a tenant that traded before the position table existed the rows it would have.
        // One-off, from a Hangfire startup job — see HangfireExtensions.
        services.AddScoped<Vaults.Common.IVaultPositionSeeder, Vaults.Common.VaultPositionSeeder>();
        services.AddScoped<TenantProvisioningService>();
        services.AddScoped<SubscriptionStatusChangeNotifier>();
        services.AddScoped<AiStudioAssetEventNotifier>();

        return services;
    }
}
