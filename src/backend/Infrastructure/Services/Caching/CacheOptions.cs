namespace KuyumSmart.Infrastructure.Services.Caching;

public static class CacheProviders
{
    public const string Memory = "Memory";
}

public sealed class CacheOptions
{
    public const string SectionName = "Cache";

    public string Provider { get; set; } = CacheProviders.Memory;
    public int DefaultTimeoutMinutes { get; set; } = 30;
    public TimeSpan DefaultTimeout => TimeSpan.FromMinutes(DefaultTimeoutMinutes);
}
