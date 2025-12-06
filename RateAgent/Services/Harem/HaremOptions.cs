namespace RateAgent.Services.Harem;

/// <summary>
/// Configuration options for Harem rate fetcher.
/// </summary>
public sealed class HaremOptions
{
    public const string SectionName = "Harem";

    public string Url { get; set; } = "https://api.haremaltin.com";
    public int ReconnectionDelayMs { get; set; } = 2000;
    public int MaxReconnectionDelayMs { get; set; } = 10000;
    public int ConnectionTimeoutSeconds { get; set; } = 20;
    public int MaxReconnectionAttempts { get; set; } = 100;
}
