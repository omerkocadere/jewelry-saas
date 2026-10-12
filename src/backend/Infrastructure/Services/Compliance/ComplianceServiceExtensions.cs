using System.Net;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Infrastructure.Services.Background;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Compliance;

internal static class ComplianceServiceExtensions
{
    internal static IServiceCollection AddComplianceInfrastructure(this IServiceCollection services)
    {
        // The refresher cancels after FreezeListOptions.Timeout; this is only the ceiling for a hung socket.
        services
            .AddHttpClient<IFreezeListSource, MasakFreezeListSource>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("KuyumSmart/1.0 (+https://kuyumsmart.com.tr)");
            })
            .ConfigurePrimaryHttpMessageHandler(CreateMasakHandler);
        services.AddScoped<FreezeListRefreshJob>();
        return services;
    }

    /// <summary>The handler MASAK is asked through.</summary>
    /// <remarks>
    /// <para><b>It takes gzip</b>: the difference between 146 KB in a third of a second and 1,2 MB in ten — and ten
    /// seconds is longer than a sale waits.</para>
    /// <para><b>It keeps no cookies</b>: MASAK's firewall sets <c>TS01…</c> cookies and answers a request that returns
    /// them with an "İstek Engellendi" HTML page. Without them every request is answered.</para>
    /// </remarks>
    internal static SocketsHttpHandler CreateMasakHandler() =>
        new() { AutomaticDecompression = DecompressionMethods.All, UseCookies = false };
}
