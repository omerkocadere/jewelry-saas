using System.Security.Claims;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.Users;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Authentication;

/// <summary>
/// Service for generating authentication tokens using ASP.NET Core Identity's bearer token infrastructure.
/// Uses IOptions instead of IOptionsMonitor because token settings don't change at runtime.
/// </summary>
internal sealed class TokenService(
    IUserClaimsPrincipalFactory<ApplicationUser> claimsPrincipalFactory,
    IOptions<BearerTokenOptions> bearerTokenOptions,
    TimeProvider timeProvider,
    ILogger<TokenService> logger
) : ITokenService
{
    public async Task<Result<(string AccessToken, string RefreshToken, int ExpiresIn)>> GenerateBearerTokensAsync(
        IUser user,
        int? impersonatorId = null
    )
    {
        if (user is not ApplicationUser appUser)
        {
            return Result.Failure<(string, string, int)>(UserErrors.InvalidUserType);
        }

        // Generate claims principal for the user
        var claimsPrincipal = await claimsPrincipalFactory.CreateAsync(appUser);

        // Add impersonator claim if this is an impersonation (for audit trail)
        if (impersonatorId.HasValue)
        {
            var identity = claimsPrincipal.Identity as ClaimsIdentity;
            identity?.AddClaim(
                new Claim(ClaimsPrincipalExtensions.ImpersonatorIdClaimType, impersonatorId.Value.ToString())
            );
        }

        // Get bearer token options (IOptions.Value is cached and efficient)
        var options = bearerTokenOptions.Value;
        var utcNow = timeProvider.GetUtcNow();

        // Generate access token (same approach as Identity API endpoints)
        var accessTokenExpiration = utcNow + options.BearerTokenExpiration;
        var accessToken = options.BearerTokenProtector.Protect(
            new AuthenticationTicket(claimsPrincipal, IdentityConstants.BearerScheme)
            {
                Properties = { ExpiresUtc = accessTokenExpiration },
            }
        );

        // Generate refresh token
        var refreshTokenExpiration = utcNow + options.RefreshTokenExpiration;
        var refreshToken = options.RefreshTokenProtector.Protect(
            new AuthenticationTicket(claimsPrincipal, IdentityConstants.BearerScheme)
            {
                Properties = { ExpiresUtc = refreshTokenExpiration },
            }
        );

        var expiresInSeconds = (int)options.BearerTokenExpiration.TotalSeconds;

        logger.LogInformation(
            "Generated bearer tokens for user {UserId}{ImpersonationInfo}",
            appUser.Id,
            impersonatorId.HasValue ? $" (impersonated by SuperAdmin {impersonatorId})" : ""
        );

        return (accessToken, refreshToken, expiresInSeconds);
    }
}
