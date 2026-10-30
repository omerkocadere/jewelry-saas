using System.Reflection;
using System.Text;
using KuyumSmart.Api.Endpoints;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// The one endpoint group whose gate is split: every plan reads its stores — a user cannot be created without choosing
/// one — but only the counter adds, renames or closes one (a branch holds stock and opens a kasa). The group test cannot
/// see this, since the gate on the writes sits on a sub-group, so these call the real endpoints.
/// </summary>
public class StoresModuleGateTests
{
    /// <summary>Stands in for every handler: the only way to this is to have got past the gate.</summary>
    public sealed class ReachedTheHandlerException : Exception;

    /// <summary>What Kestrel tells the binder; a bare <see cref="DefaultHttpContext"/> says nothing, so the body is "not provided".</summary>
    private sealed class ABodyIsComing : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    public class SenderThatMarksTheHandler : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new ReachedTheHandlerException();
    }

    private static async Task<(int Status, bool ReachedTheHandler, string Said)> Send(
        string method,
        string route,
        string? body,
        TenantModules plan
    )
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Services.AddSingleton<ICurrentUser>(new FakeCurrentUser { TenantId = 1 });
        builder.Services.AddSingleton<ISubscriptionStatusService>(
            new FixedSubscription(AccessLevel.Full, modules: plan)
        );
        builder.Services.AddSingleton(DispatchProxy.Create<ISender, SenderThatMarksTheHandler>());
        await using var app = builder.Build();
        Stores.Map(app.MapGroup("/api/Stores"));

        var endpoint = ((IEndpointRouteBuilder)app)
            .DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(e =>
                e.RoutePattern.RawText?.TrimEnd('/') == route
                && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(method)
            );

        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Method = method;
        http.Request.RouteValues = new RouteValueDictionary { ["id"] = "1" };
        http.Response.Body = new MemoryStream();
        if (body is not null)
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            http.Request.ContentType = "application/json";
            http.Request.ContentLength = bytes.Length;
            http.Request.Body = new MemoryStream(bytes);
            http.Features.Set<IHttpRequestBodyDetectionFeature>(new ABodyIsComing());
        }
        http.SetEndpoint(endpoint);

        try
        {
            await endpoint.RequestDelegate!(http);
            http.Response.Body.Position = 0;
            var said = await new StreamReader(http.Response.Body).ReadToEndAsync();
            return (http.Response.StatusCode, false, said);
        }
        catch (ReachedTheHandlerException)
        {
            return (0, true, string.Empty);
        }
    }

    [Theory]
    [InlineData("GET", "/api/Stores", null, true)]
    [InlineData("GET", "/api/Stores/{id:int}", null, true)]
    [InlineData("POST", "/api/Stores", """{"name":"Şube"}""", false)]
    [InlineData("PUT", "/api/Stores/{id:int}", """{"id":1,"name":"Şube"}""", false)]
    [InlineData("DELETE", "/api/Stores/{id:int}", null, false)]
    public async Task ReadingTheStores_IsEveryPlans_ManagingThem_IsTheCounters(
        string method,
        string route,
        string? body,
        bool anOnlineOnlyTenantMayCall
    )
    {
        var counter = await Send(method, route, body, TenantModules.Core);
        Assert.True(
            counter.ReachedTheHandler,
            $"{method} {route} is refused to a tenant with the counter (status {counter.Status}: {counter.Said})."
        );

        var onlineOnly = await Send(method, route, body, TenantModules.Marketplace);
        if (anOnlineOnlyTenantMayCall)
        {
            Assert.True(onlineOnly.ReachedTheHandler, $"{method} {route} is refused to an online-orders-only tenant.");
        }
        else
        {
            Assert.False(
                onlineOnly.ReachedTheHandler,
                $"{method} {route} reached its handler on an online-orders-only plan."
            );
            Assert.Equal(StatusCodes.Status403Forbidden, onlineOnly.Status);
        }
    }
}
