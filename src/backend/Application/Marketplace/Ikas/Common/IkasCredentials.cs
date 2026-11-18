namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>A tenant's opened ikas credentials, on their way to one call.</summary>
/// <param name="CacheScope">
/// Keys the tenant's cached access token. Changes whenever the credentials do, so a reconnect never reuses
/// a token issued to the old ones.
/// </param>
public sealed record IkasCredentials(string ClientId, string ClientSecret, string CacheScope)
{
    /// <summary>Never the secret: a record prints every member, and one of these in a log line would leak it.</summary>
    public override string ToString() => $"IkasCredentials {{ ClientId = {ClientId}, CacheScope = {CacheScope} }}";
}
