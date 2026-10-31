using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;

namespace KuyumSmart.Infrastructure.Tenancy;

/// <summary>The <see cref="IDataScope"/> of one DI scope: set once, then fixed.</summary>
/// <remarks>
/// <para>Scoped. <c>DataScopeMiddleware</c> sets a request's from its principal; <see cref="DataScopeRunner"/> sets a
/// child scope's before its work runs. Nothing else sets one.</para>
///
/// <para><b>Why it is fixed.</b> A query filtered by one scope and the next by another would be a unit of work that
/// read two tenants' rows. So a second, different value throws. Setting the same value again changes nothing and is
/// allowed.</para>
///
/// <para><b>Read while unset, it throws.</b> Work that reaches the database before anything said whose rows it may touch
/// is a path that skipped the pipeline or the runner; it fails there, rather than reading as no one, or as everyone.
/// The context reads it for every query (the tenant filter), for every tenant row it adds (the stamp) and at every
/// save, so such work neither reads, adds nor saves.</para>
/// </remarks>
public sealed class DataScopeHolder : IDataScope
{
    private DataScope? _scope;

    /// <exception cref="InvalidOperationException">No scope is set yet.</exception>
    public DataScope Current =>
        _scope
        ?? throw new InvalidOperationException(
            "No data scope: set it in the request pipeline or run the work through IDataScopeRunner"
        );

    /// <exception cref="InvalidOperationException">A different scope is already set.</exception>
    /// <remarks>
    /// Named for what it does, and for no other member to share: every caller is listed with where its scope comes from
    /// (<c>TenancyArchitectureTests.TenantScopeOpeners</c>), found by this name.
    /// </remarks>
    public void SetOnce(DataScope scope)
    {
        if (_scope is { } current && current != scope)
            throw new InvalidOperationException($"The data scope is already {current}; it cannot become {scope}.");

        _scope = scope;
    }
}
