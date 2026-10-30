using System.Reflection;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Extensions;

public static class WebApplicationExtensions
{
    /// <summary>
    /// Discovers all <see cref="IEndpointGroup"/> implementations in <paramref name="assembly"/>
    /// and registers each as a route group with a matching OpenAPI tag. The route prefix defaults
    /// to <c>/api/{ClassName}</c> but can be overridden via <see cref="IEndpointGroup.RoutePrefix"/>;
    /// the plan module the group belongs to, via <see cref="IEndpointGroup.RequiredModule"/>.
    /// </summary>
    public static WebApplication MapEndpoints(this WebApplication app, Assembly assembly)
    {
        var endpointGroupTypes = assembly
            .GetExportedTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && t.IsAssignableTo(typeof(IEndpointGroup)));

        foreach (var type in endpointGroupTypes)
        {
            var groupName = type.Name;
            var routePrefix =
                type.GetProperty(nameof(IEndpointGroup.RoutePrefix))?.GetValue(null) as string ?? $"/api/{groupName}";
            var group = app.MapGroup(routePrefix).WithTags(groupName);

            // Every group belongs to a plan module — the counter (Core) unless it says otherwise — and refuses a
            // tenant whose plan lacks it. Added to the group, so it reaches every endpoint and sub-group Map builds.
            var module = EndpointGroupModules.Of(type);
            if (module != TenantModules.None)
                group.AddEndpointFilter(new ModuleGateEndpointFilter(module));

            type.GetMethod(nameof(IEndpointGroup.Map))!.Invoke(null, [group]);
        }

        return app;
    }
}
