using KuyumSmart.Application.Common.Interfaces.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Authentication;

public static class AuthenticationServiceExtensions
{
    public static IServiceCollection AddAuthenticationServices(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IUserManager, UserManagerService>();
        services.AddScoped<IUserAuthService, UserAuthService>();
        services.AddScoped<IUserStatisticsService, UserStatisticsService>();

        return services;
    }
}
