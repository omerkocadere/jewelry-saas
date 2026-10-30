namespace KuyumSmart.Domain.Marketplace;

/// <summary>An online sales channel a tenant can connect. One row per tenant per channel.</summary>
public enum MarketplaceChannel
{
    Ikas = 1,
}

public static class MarketplaceChannelExtensions
{
    /// <summary>
    /// The channel as an invoice names it before an order's number. Stated, not read off the member's name: renaming
    /// the member must not change what a legal document says.
    /// </summary>
    public static string InvoiceToken(this MarketplaceChannel channel) =>
        channel switch
        {
            MarketplaceChannel.Ikas => "ikas",
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };
}

/// <summary>
/// A tenant's credentials for one online channel — the only thing about that channel we keep. Its orders are
/// read live from the channel and never copied here: they carry customers' names, addresses and TCKN, and a
/// copy would be one more place to guard them.
/// </summary>
/// <remarks>
/// <para><b>The secret is stored encrypted</b> (<c>ISecretProtector</c>), bound to this tenant and channel, and is
/// never read back to any screen. <see cref="ClientId"/> is not a secret — the screens show a hint of it so an
/// owner can tell which app is connected.</para>
/// <para><b>Hard-deleted.</b> Disconnecting forgets the credentials; nothing else hangs off the row.</para>
/// </remarks>
public class MarketplaceConnection : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public MarketplaceChannel Channel { get; private set; }

    public string ClientId { get; private set; } = string.Empty;

    /// <summary>The client secret, encrypted. Opened only to call the channel.</summary>
    public string ProtectedClientSecret { get; private set; } = string.Empty;

    /// <summary>When the channel last accepted these credentials — set only by a successful connect.</summary>
    public DateTimeOffset VerifiedAt { get; private set; }

    private MarketplaceConnection() { }

    public static MarketplaceConnection Create(
        MarketplaceChannel channel,
        string clientId,
        string protectedClientSecret,
        DateTimeOffset verifiedAt
    ) =>
        new()
        {
            Channel = channel,
            ClientId = clientId,
            ProtectedClientSecret = protectedClientSecret,
            VerifiedAt = verifiedAt,
        };

    /// <summary>New credentials for the same channel, already verified against it.</summary>
    public void Replace(string clientId, string protectedClientSecret, DateTimeOffset verifiedAt)
    {
        ClientId = clientId;
        ProtectedClientSecret = protectedClientSecret;
        VerifiedAt = verifiedAt;
    }

    /// <summary>
    /// Where the encrypted secret belongs — its associated data. The same ciphertext copied into another
    /// tenant's row, or another channel's, will not open there.
    /// </summary>
    public static string SecretPurpose(int tenantId, MarketplaceChannel channel) =>
        $"marketplace-connection:{tenantId}:{channel}";
}
