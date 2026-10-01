namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// A failure inside <see cref="IkasClient"/>'s token-cache factory. Thrown, not returned, so HybridCache never stores a
/// failed login as the token; the client catches it at the cache call and turns it back into the result it carries.
/// </summary>
public sealed class IkasFaultException(Error error) : Exception(error.Code)
{
    public Error Error { get; } = error;
}
