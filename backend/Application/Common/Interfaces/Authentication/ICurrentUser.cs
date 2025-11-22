namespace KuyumSmart.Application.Common.Interfaces.Authentication;

public interface ICurrentUser
{
    int? UserId { get; }
    string? UserName { get; }
    string? Email { get; }
    string? FirstName { get; }
    string? LastName { get; }
}
