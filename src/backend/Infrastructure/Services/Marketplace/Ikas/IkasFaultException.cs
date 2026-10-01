namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// A failure inside a cache factory — <see cref="IkasAdminApi"/>'s token, <see cref="IkasSearchReader"/>'s ranked rows.
/// Thrown, not returned, so HybridCache never stores a failed login as the token or a failed reading as the search; the
/// caller catches it at the cache call and turns it back into the result it carries.
/// </summary>
public sealed class IkasFaultException(Error error) : Exception(error.Code)
{
    public Error Error { get; } = error;
}
