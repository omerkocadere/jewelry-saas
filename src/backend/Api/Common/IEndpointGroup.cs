using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Common;

/// <summary>
/// Defines a group of related Minimal API endpoints.
/// Implementations are automatically discovered and registered as a route group with a matching
/// OpenAPI tag. By default the route prefix is <c>/api/{ClassName}</c>; override
/// <see cref="RoutePrefix"/> to use a custom path, including nested resource paths such as
/// <c>/api/TodoLists/{todoListId}/TodoItems</c>.
/// </summary>
public interface IEndpointGroup
{
    /// <summary>
    /// The route prefix for this endpoint group.
    /// Defaults to <c>/api/{ClassName}</c>. Override to specify a custom or nested path.
    /// </summary>
    static virtual string? RoutePrefix => null;

    /// <summary>
    /// The plan module this group belongs to — every endpoint in it refuses a tenant whose plan lacks it
    /// (<see cref="ModuleGateEndpointFilter"/>). Defaults to <see cref="TenantModules.Core"/>, the counter, so a new
    /// group is closed to an online-orders-only plan until someone decides otherwise. Override with
    /// <see cref="TenantModules.None"/> for what every plan needs: the account, the subscription, the platform.
    /// </summary>
    static virtual TenantModules RequiredModule => TenantModules.Core;

    static abstract void Map(RouteGroupBuilder groupBuilder);
}
