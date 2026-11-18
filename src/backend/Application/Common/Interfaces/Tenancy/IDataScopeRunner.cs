using KuyumSmart.Application.Common.Tenancy;

namespace KuyumSmart.Application.Common.Interfaces.Tenancy;

/// <summary>Runs work in a DI scope of its own, with its <see cref="DataScope"/> named up front.</summary>
/// <remarks>
/// <para>Each call opens a child async scope, sets its scope, runs <c>work</c> against the child's services and
/// disposes the scope. Everything <c>work</c> resolves from the provider it is handed — its <c>DbContext</c>, and so
/// its connections — reads and writes in that scope; the caller's own scope is left as it was.</para>
///
/// <para>The way background work says whose rows it touches: a job, a sweep, the seeder, the cookie re-check that runs
/// before the request has a scope of its own.</para>
/// </remarks>
public interface IDataScopeRunner
{
    Task InTenantAsync(int tenantId, Func<IServiceProvider, Task> work);

    Task<T> InTenantAsync<T>(int tenantId, Func<IServiceProvider, Task<T>> work);

    Task InPlatformAsync(Func<IServiceProvider, Task> work);

    Task<T> InPlatformAsync<T>(Func<IServiceProvider, Task<T>> work);
}
