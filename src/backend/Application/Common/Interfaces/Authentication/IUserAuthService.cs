namespace KuyumSmart.Application.Common.Interfaces.Authentication;

/// <summary>
/// Abstracts session-based authentication operations: login, impersonation, and session restore.
/// Separated from <see cref="IUserManager"/> so handlers that only need user data never depend
/// on sign-in infrastructure (ISP compliance).
/// </summary>
public interface IUserAuthService
{
    /// <summary>
    /// Validates credentials, atomically increments the user's <c>SessionVersion</c>
    /// (invalidating any other active sessions), then signs the user in with a persistent cookie.
    /// Returns failure on invalid credentials or account lockout.
    /// </summary>
    Task<Result> LoginAsync(string email, string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds the impersonation ClaimsPrincipal (with impersonator_id claim) and sets the session cookie.
    /// Combines principal creation and sign-in into a single operation.
    /// </summary>
    /// <param name="userId">Target user to impersonate.</param>
    /// <param name="impersonatorId">SuperAdmin performing the impersonation — stored as a claim for exit flow.</param>
    Task<Result> SignInAsImpersonatedUserAsync(
        int userId,
        int impersonatorId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Signs a platform account (one with no tenant) back in by id: the SuperAdmin an impersonation ends with.
    /// Any other id fails as <c>ImpersonationErrors.UserNotFound</c>.
    /// </summary>
    Task<Result> SignInWithIdAsync(int userId, bool isPersistent, CancellationToken cancellationToken = default);
}
