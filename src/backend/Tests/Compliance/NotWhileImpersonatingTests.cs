using System.Reflection;
using System.Text;
using KuyumSmart.Api.Endpoints;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Compliance;

/// <summary>
/// Compliance material — a review, an identification record with its signed form and ID photos — is the shop's owner's
/// to read in their own session, never a SuperAdmin's wearing the owner's account. The rule sits on the two owner
/// endpoint groups, so these call the real endpoints: an impersonated session is refused before any handler runs, and
/// the counter's own endpoints, which a support session must be able to use, are not.
/// </summary>
public class NotWhileImpersonatingTests
{
    /// <summary>Stands in for every handler: the only way to this is to have got past the group's filters.</summary>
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
        int? impersonatorId
    )
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Services.AddSingleton<ICurrentUser>(
            new FakeCurrentUser
            {
                TenantId = 1,
                UserId = 11,
                ImpersonatorId = impersonatorId,
            }
        );
        builder.Services.AddSingleton(DispatchProxy.Create<ISender, SenderThatMarksTheHandler>());
        await using var app = builder.Build();
        KuyumSmart.Api.Endpoints.Compliance.Map(app.MapGroup("/api/Compliance"));
        Identification.Map(app.MapGroup("/api/Identification"));

        var endpoint = ((IEndpointRouteBuilder)app)
            .DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(e =>
                e.RoutePattern.RawText == route
                && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains(method)
            );

        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Method = method;
        http.Request.RouteValues = new RouteValueDictionary
        {
            ["id"] = "1",
            ["counterpartyId"] = "1",
            ["file"] = "Evidence",
        };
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
            return (http.Response.StatusCode, false, await new StreamReader(http.Response.Body).ReadToEndAsync());
        }
        catch (ReachedTheHandlerException)
        {
            return (0, true, string.Empty);
        }
    }

    [Theory]
    [InlineData("GET", "/api/Compliance/matches", null)]
    [InlineData("GET", "/api/Compliance/matches/{id:int}", null)]
    [InlineData("POST", "/api/Compliance/matches/{id:int}/decision", """{"id":1,"decision":2,"reason":null}""")]
    [InlineData("GET", "/api/Compliance/freeze-list", null)]
    [InlineData("POST", "/api/Compliance/freeze-list/refresh", null)]
    [InlineData("GET", "/api/Identification/counterparties/{counterpartyId:int}/verifications", null)]
    [InlineData("GET", "/api/Identification/verifications/{id:int}", null)]
    [InlineData("GET", "/api/Identification/verifications/{id:int}/files/{file}", null)]
    public async Task TheOwnersCompliancePages_AreRefusedToAnImpersonatedSession_AndOpenToTheOwner(
        string method,
        string route,
        string? body
    )
    {
        var owner = await Send(method, route, body, impersonatorId: null);
        Assert.True(
            owner.ReachedTheHandler,
            $"{method} {route} is refused to the owner ({owner.Status}: {owner.Said})."
        );

        var impersonated = await Send(method, route, body, impersonatorId: 99);
        Assert.False(
            impersonated.ReachedTheHandler,
            $"{method} {route} reached its handler in an impersonated session."
        );
        Assert.Equal(StatusCodes.Status403Forbidden, impersonated.Status);
        Assert.Contains("Compliance.Review.Impersonating", impersonated.Said);
    }

    /// <summary>Taking an identification at the counter is not the owner's page: support can walk a shop through it.</summary>
    [Theory]
    [InlineData("GET", "/api/Identification/privacy-notice")]
    [InlineData("GET", "/api/Identification/counterparties/{counterpartyId:int}")]
    public async Task TheCountersIdentification_StaysOpenToAnImpersonatedSession(string method, string route)
    {
        var impersonated = await Send(method, route, null, impersonatorId: 99);

        Assert.True(impersonated.ReachedTheHandler, $"{method} {route} was refused ({impersonated.Status}).");
    }
}
