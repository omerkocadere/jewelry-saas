using KuyumSmart.Api.Middleware;

namespace KuyumSmart.Api.Extensions;

/// <summary>
/// Pipeline extension for the request's data scope.
/// </summary>
public static class DataScopeExtensions
{
    /// <summary>
    /// Registers <see cref="DataScopeMiddleware"/>, which says whose rows the request reads and writes.
    /// <para>Must be registered <b>straight after</b> <c>UseAuthentication()</c>, before anything that reads the
    /// database, so none of it reads before the scope is set.</para>
    /// </summary>
    public static WebApplication UseDataScope(this WebApplication app)
    {
        app.UseMiddleware<DataScopeMiddleware>();
        return app;
    }
}
