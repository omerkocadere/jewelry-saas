namespace KuyumSmart.Application.Common.Interfaces.Authentication;

/// <summary>
/// Service for generating authentication tokens.
/// Separated from IUserManager to maintain Single Responsibility Principle.
/// Token generation is an infrastructure concern, not user management.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Generate bearer tokens for a user (used for impersonation and programmatic login).
    /// Creates a new access token and refresh token for the specified user.
    /// Optionally includes impersonator claim for audit purposes.
    /// </summary>
    /// <param name="user">The user to generate tokens for (must be already loaded)</param>
    /// <param name="impersonatorId">Optional: The SuperAdmin user ID performing impersonation (for audit trail)</param>
    /// <returns>Access token, refresh token, and expiration time in seconds</returns>
    Task<Result<(string AccessToken, string RefreshToken, int ExpiresIn)>> GenerateBearerTokensAsync(
        IUser user,
        int? impersonatorId = null
    );
}
