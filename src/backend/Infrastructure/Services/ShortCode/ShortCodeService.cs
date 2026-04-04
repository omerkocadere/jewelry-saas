using KuyumSmart.Application.Admin.ShortCodes;
using Microsoft.Extensions.Options;
using Sqids;

namespace KuyumSmart.Infrastructure.Services.ShortCode;

/// <summary>
/// Encodes/decodes (TenantId, ProductId) pairs into short alphanumeric codes via Sqids.
/// Registered as Singleton. NOT cryptographically secure — obfuscation only.
/// </summary>
public class ShortCodeService : IShortCodeService
{
    private readonly SqidsEncoder<int> _sqids;

    public ShortCodeService(IOptions<ShortCodeOptions> options)
    {
        var config = options.Value;

        // Custom lowercase alphabet for case-insensitive URLs
        // Excludes similar characters: 0/o, 1/l, i
        const string lowercaseAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";

        // Initialize Sqids with lowercase alphabet + MinLength
        _sqids = new SqidsEncoder<int>(new SqidsOptions { Alphabet = lowercaseAlphabet, MinLength = config.MinLength });
    }

    /// <inheritdoc />
    public string Encode(int tenantId, int productId)
    {
        if (tenantId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tenantId), "TenantId must be greater than zero.");
        }

        if (productId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(productId), "ProductId must be greater than zero.");
        }

        return _sqids.Encode(tenantId, productId);
    }

    /// <inheritdoc />
    public bool TryDecode(string code, out int tenantId, out int productId)
    {
        tenantId = 0;
        productId = 0;

        if (string.IsNullOrWhiteSpace(code))
            return false;

        var normalized = code.ToLowerInvariant();

        var decoded = _sqids.Decode(normalized);

        if (decoded is not [> 0, > 0])
            return false;

        // Round-trip validation: re-encode and compare to input.
        // This ensures the code was genuinely produced by Sqids, not a random string
        // that happens to decode to two positive integers.
        var reEncoded = _sqids.Encode(decoded[0], decoded[1]);
        if (!string.Equals(reEncoded, normalized, StringComparison.Ordinal))
            return false;

        tenantId = decoded[0];
        productId = decoded[1];
        return true;
    }
}
