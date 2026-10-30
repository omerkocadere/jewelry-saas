using System.Security.Claims;
using KuyumSmart.Api.Middleware;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Authentication;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// A request's data scope comes from the principal authentication produced: the tenant its tenant claim names, the
/// platform for a SuperAdmin with none, nothing for anyone else.
/// </summary>
public class DataScopeMiddlewareTests
{
    [Fact]
    public async Task A_tenant_user_gets_their_tenant() =>
        Assert.Equal(
            DataScope.Tenant(5),
            await ScopeOfAsync(SignedIn(Roles.TenantAdmin, new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, "5")))
        );

    /// <summary>The claims are the target's: the tenant, the target's role, and only a note of who is acting.</summary>
    [Fact]
    public async Task An_impersonated_session_gets_the_target_tenant() =>
        Assert.Equal(
            DataScope.Tenant(9),
            await ScopeOfAsync(
                SignedIn(
                    Roles.StoreStaff,
                    new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, "9"),
                    new Claim(ClaimsPrincipalExtensions.ImpersonatorIdClaimType, "1")
                )
            )
        );

    [Fact]
    public async Task A_SuperAdmin_without_a_tenant_gets_platform() =>
        Assert.Equal(DataScope.Platform, await ScopeOfAsync(SignedIn(Roles.SuperAdmin)));

    [Fact]
    public async Task An_anonymous_request_gets_none()
    {
        Assert.Equal(DataScope.None, await ScopeOfAsync(new ClaimsPrincipal(new ClaimsIdentity())));

        // A claim on an identity nobody authenticated names no tenant.
        var unauthenticated = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, "5")])
        );
        Assert.Equal(DataScope.None, await ScopeOfAsync(unauthenticated));
    }

    /// <summary>
    /// A signed-in account with no tenant that is no SuperAdmin is neither a tenant's nor the platform's: no one's
    /// rows. The cookie's re-check answers it the same way (<c>SessionVersionStampValidatorTests</c>).
    /// </summary>
    [Fact]
    public async Task An_account_with_no_tenant_that_is_no_SuperAdmin_gets_none() =>
        Assert.Equal(DataScope.None, await ScopeOfAsync(SignedIn(Roles.TenantAdmin)));

    /// <summary>
    /// The real pipeline, as <c>Program.cs</c> builds it, sets the scope straight after authentication: every
    /// middleware and endpoint after it reads in it.
    /// </summary>
    /// <remarks>
    /// <para>The order is read off <c>Program.cs</c> as a syntax tree, every <c>app.Use…</c> and <c>app.Map…</c> in
    /// the order it is written, so moving <c>UseDataScope()</c> anywhere else fails here. The test project has no HTTP
    /// host to run the pipeline through.</para>
    /// <para>Nothing before authentication can read in the scope: there is no principal to set it from yet, and a read
    /// of the unset scope throws, so such a middleware would fail every request rather than read as no one.</para>
    /// </remarks>
    [Fact]
    public void Pipeline_sets_the_scope_before_any_reader()
    {
        var steps = PipelineSteps();

        var authentication = steps.IndexOf("UseAuthentication");
        Assert.True(authentication >= 0, "Program.cs never calls UseAuthentication().");
        Assert.Single(steps, step => step == "UseDataScope");
        Assert.Equal("UseDataScope", steps.ElementAtOrDefault(authentication + 1));
    }

    /// <summary>
    /// What <c>Program.cs</c> adds to the pipeline, in the order it adds it: the name of every <c>app.Use…</c> and
    /// <c>app.Map…</c> call.
    /// </summary>
    private static List<string> PipelineSteps()
    {
        var program = Path.Combine(RepositoryRoot.Path, "src", "backend", "Api", "Program.cs");
        return
        [
            .. CSharpSyntaxTree
                .ParseText(File.ReadAllText(program))
                .GetRoot()
                .DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Select(call => call.Expression)
                .OfType<MemberAccessExpressionSyntax>()
                .Where(access =>
                    access.Expression is IdentifierNameSyntax { Identifier.Text: "app" }
                    && (
                        access.Name.Identifier.Text.StartsWith("Use", StringComparison.Ordinal)
                        || access.Name.Identifier.Text.StartsWith("Map", StringComparison.Ordinal)
                    )
                )
                .Select(access => access.Name.Identifier.Text),
        ];
    }

    private static async Task<DataScope> ScopeOfAsync(ClaimsPrincipal user)
    {
        await using var services = new ServiceCollection().AddDataScope().BuildServiceProvider(validateScopes: true);
        await using var request = services.CreateAsyncScope();

        DataScope? seen = null;
        var middleware = new DataScopeMiddleware(context =>
        {
            seen = context.RequestServices.GetRequiredService<IDataScope>().Current;
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(
            Request(request.ServiceProvider, user),
            request.ServiceProvider.GetRequiredService<DataScopeHolder>()
        );

        return seen ?? throw new InvalidOperationException("The middleware never called the rest of the pipeline.");
    }

    private static DefaultHttpContext Request(IServiceProvider services, ClaimsPrincipal user) =>
        new() { RequestServices = services, User = user };

    private static ClaimsPrincipal SignedIn(string role, params Claim[] claims) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role), .. claims], "Identity.Application"));
}
