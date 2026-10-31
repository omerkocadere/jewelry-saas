using KuyumSmart.Application;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Application.Common.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The Application layer as the app registers it — MediatR, every validator and every behaviour, in the app's order —
/// so a test sends a command through <c>ISender</c> and meets what a request meets: the validator, the tenant gate, the
/// handler. The services the behaviours ask for and the test has no use for are stand-ins.
/// </summary>
internal static class CommandPipeline
{
    public static IServiceCollection AddCommandPipeline(this IServiceCollection services) =>
        services
            .AddApplication()
            .AddSingleton<ILocalizer>(new FakeLocalizer())
            .AddSingleton<ICacheService>(new RecordingCache())
            .AddSingleton<IExchangeRateService>(new StubExchangeRateService(gramRate: null))
            .AddSingleton(TimeProvider.System);
}
