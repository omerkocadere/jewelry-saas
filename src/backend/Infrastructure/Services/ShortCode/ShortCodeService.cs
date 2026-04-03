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
    public (int TenantId, int ProductId) Decode(string shortCode)
    {
        if (string.IsNullOrWhiteSpace(shortCode))
        {
            throw new ArgumentException("Short code cannot be empty.", nameof(shortCode));
        }

        // Convert to lowercase for case-insensitive comparison
        var normalizedCode = shortCode.ToLowerInvariant();

        var decoded = _sqids.Decode(normalizedCode);

        if (decoded.Count != 2 || decoded[0] <= 0 || decoded[1] <= 0)
        {
            throw new ArgumentException(
                $"Invalid short code format. Expected 2 positive integers, got {decoded.Count} value(s)."
            );
        }

        return (TenantId: decoded[0], ProductId: decoded[1]);
    }
}
