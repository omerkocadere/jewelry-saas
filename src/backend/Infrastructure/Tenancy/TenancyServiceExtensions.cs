using KuyumSmart.Application.Common.Interfaces.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Tenancy;

public static class TenancyServiceExtensions
{
    /// <summary>
    /// The data scope: one <see cref="DataScopeHolder"/> per DI scope, read as <see cref="IDataScope"/>, and the
    /// <see cref="IDataScopeRunner"/> that opens child scopes with theirs named.
    /// </summary>
    public static IServiceCollection AddDataScope(this IServiceCollection services)
    {
        services.AddScoped<DataScopeHolder>();
        services.AddScoped<IDataScope>(provider => provider.GetRequiredService<DataScopeHolder>());
        services.AddSingleton<IDataScopeRunner, DataScopeRunner>();

        return services;
    }
}
