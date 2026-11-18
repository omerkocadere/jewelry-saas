using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Tenancy;

/// <inheritdoc />
/// <remarks>
/// A singleton: it holds nothing but the root's scope factory, so a job, a hosted service or a request can each take
/// it. Every child scope it opens is a sibling of the caller's, never a view of it — the caller's <c>DbContext</c> and
/// data scope are untouched by the work.
/// </remarks>
internal sealed class DataScopeRunner(IServiceScopeFactory scopes) : IDataScopeRunner
{
    public Task InTenantAsync(int tenantId, Func<IServiceProvider, Task> work) =>
        RunAsync(DataScope.Tenant(tenantId), work);

    public Task<T> InTenantAsync<T>(int tenantId, Func<IServiceProvider, Task<T>> work) =>
        RunAsync(DataScope.Tenant(tenantId), work);

    public Task InPlatformAsync(Func<IServiceProvider, Task> work) => RunAsync(DataScope.Platform, work);

    public Task<T> InPlatformAsync<T>(Func<IServiceProvider, Task<T>> work) => RunAsync(DataScope.Platform, work);

    private async Task RunAsync(DataScope scope, Func<IServiceProvider, Task> work)
    {
        await using var child = Open(scope);
        await work(child.ServiceProvider);
    }

    private async Task<T> RunAsync<T>(DataScope scope, Func<IServiceProvider, Task<T>> work)
    {
        await using var child = Open(scope);
        return await work(child.ServiceProvider);
    }

    private AsyncServiceScope Open(DataScope scope)
    {
        var child = scopes.CreateAsyncScope();
        child.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(scope);
        return child;
    }
}
