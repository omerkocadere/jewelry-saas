using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Infrastructure.Services.Background;
using KuyumSmart.Infrastructure.Services.Invoicing.PayFlex;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.Invoicing;

internal static class InvoicingServiceExtensions
{
    internal static IServiceCollection AddInvoicingInfrastructure(this IServiceCollection services)
    {
        // Live invoicing is refused at startup outside Production, before any tenant could ask for it.
        services.AddSingleton<IValidateOptions<InvoicingOptions>, InvoicingEnvironmentValidator>();

        // One channel factory per PayFlex environment for the process; a channel per call.
        services.AddSingleton<PayFlexChannels>();
        services.AddTransient<IPayFlexClient, PayFlexClient>();
        services.AddSingleton<IDemoInvoiceRenderer, DemoInvoiceRenderer>();
        services.AddScoped<IInvoiceLock, SqlInvoiceLock>();

        services.AddScoped<InvoiceAutoIssueJob>();

        return services;
    }
}

/// <summary>Refuses <see cref="InvoicingOptions.AllowLive"/> anywhere but Production — a test site never issues a real invoice.</summary>
internal sealed class InvoicingEnvironmentValidator(IHostEnvironment environment) : IValidateOptions<InvoicingOptions>
{
    public ValidateOptionsResult Validate(string? name, InvoicingOptions options) =>
        options.AllowLive && !environment.IsProduction()
            ? ValidateOptionsResult.Fail(
                $"{InvoicingOptions.SectionName}:{nameof(InvoicingOptions.AllowLive)} is for Production only; "
                    + $"this is {environment.EnvironmentName}."
            )
            : ValidateOptionsResult.Success;
}
