namespace KuyumSmart.Application.Users.Login;

/// <summary>
/// Authenticates a user, atomically increments their <c>SessionVersion</c> (invalidating
/// all other active sessions), and signs them in with a persistent auth cookie.
/// </summary>
public sealed record LoginCommand(string Email, string Password) : ICommand;

public sealed class LoginCommandHandler(IUserManager userManager) : ICommandHandler<LoginCommand>
{
    public async Task<Result> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        return await userManager.LoginAsync(request.Email, request.Password, cancellationToken);
    }
}
