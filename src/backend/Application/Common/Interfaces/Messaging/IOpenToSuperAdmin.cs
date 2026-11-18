namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// A tenant-scoped command or query that also answers a platform admin, who stands in no tenant.
/// </summary>
/// <remarks>
/// <para><b>Closed unless a request says otherwise.</b> <see cref="ITenantScoped"/> on its own refuses every
/// caller without a <c>TenantId</c>, the SuperAdmin included, so a handler behind it may read
/// <c>ICurrentUser.TenantId!.Value</c> and lean on the global tenant filter. This marker is the exception a
/// request declares for itself, and <c>TenantValidationBehaviour</c> lets a SuperAdmin with no tenant through
/// only when it is there. An impersonating SuperAdmin carries the tenant they stand in and needs none of this.</para>
///
/// <para><b>The handler then owns what "no tenant" means.</b> With no <c>TenantId</c> the request runs in the
/// platform scope, and nothing stamps a new row's tenant. So the handler reads the tenant id only on the branch
/// a SuperAdmin does not take, reads another tenant's rows only through <c>AcrossTenants()</c>, and says for itself
/// how it stays inside one tenant or why it need not: the tenant named on the request (<c>EmptyTrashCommand</c>),
/// the row it was handed by id (<c>RestoreProductCommand</c>), or a read that is the whole platform's on purpose
/// (the reports, the product list). A write that would create a tenant's row does not belong behind this
/// marker.</para>
///
/// <para><b>On the request, never the handler</b>, and never without <see cref="ITenantScoped"/> — the
/// behaviour inspects the request type, and on a request that is not tenant-scoped there is nothing to
/// open. Every request that carries it is pinned by name in <c>TenantValidationBehaviourTests</c>: the list
/// grows only when someone decides it should.</para>
/// </remarks>
public interface IOpenToSuperAdmin { }
