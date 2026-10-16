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
            cfg.AddOpenBehavior(typeof(SortValidationBehaviour<,>));
            // After the two refusals that need no rates, and before anything that could read one: the
            // pin has to land ahead of the first read of the rate copy, or it throws.
            cfg.AddOpenBehavior(typeof(RateLockBehaviour<,>));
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

        // Scoped so that the fiş handler's declaration and the Valuer's board read one instance: a rate
        // typed at the counter has to reach the board it was typed for, and two instances would mean
        // two answers.
        services.AddScoped<Valuables.Common.FineGramRates>();

        // The drawer's single writer. Scoped, because it holds the DbContext it queues into and the
        // vaults it has already looked up on this unit of work.
        services.AddScoped<Vaults.Common.VaultPosting>();

        // Each shop's margin version — the key of the margin cache. Singleton: it outlives every request.
        services.AddSingleton<Valuables.Common.TenantRatesVersion>();

        // This shop's milyem and çarpan rows, scoped to its tenant explicitly — see the type for why
        // the global filter cannot answer that question. Shared by the board builder and the POS
        // quote path so the two cannot scope it differently, and cached until the shop saves.
        services.AddScoped<Valuables.Common.TenantRateSheet>();

        // The shop's multipliers and the day's rates, read once and frozen into a board. Scoped for
        // the same reason FineGramRates is: every leg of one document has to be measured against one
        // reading, or the difference between its two sides is a profit nobody made.
        services.AddScoped<Valuables.Common.Valuer>();

        // Counter valuation: the live rate and the shop's own milyem spread and coin premiums, through
        // the rate sheet above. Scoped with it.
        services.AddScoped<IValuationService, Valuables.Common.ValuationService>();
        services.AddScoped<Valuables.Common.PriceBoardCatalog>();
        services.AddScoped<PriceScreens.Common.PriceScreenCatalog>();
        services.AddScoped<PriceScreens.Common.PriceScreenSheet>();
        services.AddScoped<PriceScreens.Common.PriceScreenQuotes>();

        services.AddSingleton<Compliance.FreezeList.FreezeListIndexCache>();
        services.AddScoped<Compliance.FreezeList.FreezeListRefresher>();
        services.AddScoped<Compliance.FreezeList.OpenRelationshipRescan>();
        services.AddScoped<Compliance.Identification.LiraValuation>();
        services.AddScoped<Compliance.Identification.IdentificationGate>();
        services.AddScoped<Notifications.Common.TenantOwnerNotifier>();
        services.AddScoped<Compliance.Common.ComplianceNotifier>();
        services.AddScoped<Compliance.Common.IComplianceScreening, Compliance.FreezeList.FreezeListScreener>();

        services.AddScoped<TenantProvisioningService>();
        services.AddScoped<SubscriptionStatusChangeNotifier>();
        services.AddScoped<AiStudioAssetEventNotifier>();

        // Opens a shop's ikas secret for one call — scoped, over the request's (or the run's) DbContext.
        services.AddScoped<Marketplace.Ikas.Common.IkasCredentialsReader>();

        // Invoicing: one issuer for every sale — an online order's or a fiş's, by a button or by the automatic run.
        services.AddScoped<Invoicing.Common.InvoiceIssuer>();
        services.AddScoped<Invoicing.Common.InvoiceFiles>();
        services.AddScoped<Invoicing.Common.InvoicingSettingsService>();

        // The platform's side of a shop's invoicing: the mode and the PayFlex account, set by an admin for another shop.
        services.AddScoped<TenantInvoicing.Common.TenantInvoicingService>();

        // The online orders' side of it: an order read from ikas and figured, and its invoice written back there.
        services.AddScoped<
            Invoicing.Common.IChannelInvoiceRecorder,
            Marketplace.Invoicing.Common.IkasInvoiceRecorder
        >();
        services.AddScoped<Sales.Invoicing.Common.SaleInvoiceReader>();
        services.AddScoped<Sales.Invoicing.Common.SaleInvoiceBadges>();
        services.AddScoped<Marketplace.Invoicing.Common.OrderInvoiceIssuer>();
        services.AddScoped<Marketplace.Invoicing.Common.OrderInvoiceStates>();
        services.AddScoped<Marketplace.Invoicing.AutoIssue.InvoiceAutoIssueRun>();
        services.AddScoped<Marketplace.Invoicing.Closures.OrderClosureCheck>();
        services.AddScoped<Marketplace.Invoicing.AutoIssue.InvoicingNotifier>();

        // The order-tracking panel's web-shop sync, run by its Hangfire job.
        services.AddScoped<OrderTracking.Sync.OrderTrackingSync>();

        return services;
    }
}
