namespace KuyumSmart.Application.Common.Interfaces.Messaging;

public interface ICacheableQuery
{
    string CacheKey { get; }

    TimeSpan? Expiration { get; }
}
