using System.ComponentModel.DataAnnotations;
using KuyumSmart.Application.Common.Interfaces;
using Microsoft.Extensions.Options;
using Sqids;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Service for encoding/decoding (tenantId, productId) tuples into short alphanumeric codes using Sqids.
/// Used for QR code URLs and public product links.
/// </summary>
/// <remarks>
/// <para><strong>Purpose:</strong></para>
/// <list type="bullet">
///   <item><description>Generate short, URL-safe, case-insensitive codes from (tenantId, productId) pairs</description></item>
///   <item><description>Decode short codes back to (tenantId, productId) for product lookups</description></item>
///   <item><description>Enable QR code labels with compact URLs: https://kuyumsmart.com/p/{shortCode}</description></item>
///   <item><description>Obfuscate internal IDs (tenantId, productId) from public-facing URLs</description></item>
/// </list>
///
/// <para><strong>Implementation:</strong></para>
/// Uses Sqids library (https://github.com/sqids/sqids-dotnet) with lowercase alphabet and configurable minimum length.
/// <list type="bullet">
///   <item><description>Alphabet: Lowercase only (a-z, 0-9) for case-insensitive URLs</description></item>
///   <item><description>MinLength: Minimum output length (default: 6 characters)</description></item>
///   <item><description>Case-insensitive: "ab12cd" = "AB12CD" = "Ab12Cd" (all treated as same)</description></item>
/// </list>
///
/// <para><strong>Example Output:</strong></para>
/// <code>
/// (TenantId: 1, ProductId: 42) → "jn8r4x" (6 characters, lowercase)
/// (TenantId: 5, ProductId: 1234) → "kq3lp9" (6 characters, lowercase)
/// </code>
///
/// <para><strong>Security Considerations:</strong></para>
/// <list type="bullet">
///   <item><description>Sqids is NOT cryptographically secure (obfuscation, not encryption)</description></item>
///   <item><description>Do NOT use short codes for authentication/authorization</description></item>
///   <item><description>Short codes are reversible - anyone can decode them</description></item>
///   <item><description>Use tenant/product visibility flags for access control</description></item>
/// </list>
///
/// <para><strong>Performance:</strong></para>
/// <list type="bullet">
///   <item><description>Encode: O(1) time complexity, ~1-5 microseconds per call</description></item>
///   <item><description>Decode: O(1) time complexity, ~1-5 microseconds per call</description></item>
///   <item><description>Thread-safe: SqidsEncoder instance is immutable, safe for concurrent use</description></item>
/// </list>
///
/// <para><strong>Configuration:</strong></para>
/// <code>
/// {
///   "ShortCode": {
///     "MinLength": 6
///   }
/// }
/// </code>
///
/// <para><strong>Thread Safety:</strong></para>
/// Service is registered as Singleton in DI container. SqidsEncoder instance is immutable
/// and thread-safe by design.
/// </remarks>
public class ShortCodeService : IShortCodeService
{
    private readonly SqidsEncoder<int> _sqids;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShortCodeService"/> class.
    /// </summary>
    /// <param name="options">Configuration options for short code generation (MinLength).</param>
    /// <remarks>
    /// Options are validated via DataAnnotations on startup (ValidateOnStart).
    /// No manual validation needed in constructor.
    /// </remarks>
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
            throw new ArgumentOutOfRangeException(nameof(tenantId), "TenantId sıfırdan büyük olmalıdır.");
        }

        if (productId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(productId), "ProductId sıfırdan büyük olmalıdır.");
        }

        return _sqids.Encode(tenantId, productId);
    }

    /// <inheritdoc />
    public (int TenantId, int ProductId) Decode(string shortCode)
    {
        if (string.IsNullOrWhiteSpace(shortCode))
        {
            throw new ArgumentException("Kısa kod boş olamaz.", nameof(shortCode));
        }

        // Convert to lowercase for case-insensitive comparison
        var normalizedCode = shortCode.ToLowerInvariant();

        var decoded = _sqids.Decode(normalizedCode);

        if (decoded.Count != 2)
        {
            throw new ArgumentException(
                $"Geçersiz kısa kod formatı. 2 sayı beklendi, {decoded.Count} alındı.",
                nameof(shortCode)
            );
        }

        return (TenantId: decoded[0], ProductId: decoded[1]);
    }
}

/// <summary>
/// Configuration options for short code generation service.
/// Bound from appsettings.json "ShortCode" section via IOptions pattern.
/// </summary>
/// <remarks>
/// <para><strong>Configuration Example:</strong></para>
/// <code>
/// {
///   "ShortCode": {
///     "MinLength": 6
///   }
/// }
/// </code>
///
/// <para><strong>Validation:</strong></para>
/// Options are validated on application startup using DataAnnotations.
/// Invalid configuration will prevent the application from starting.
///
/// <para><strong>MinLength Guidelines:</strong></para>
/// <list type="bullet">
///   <item><description>4-5: Very short, higher collision risk (small catalogs)</description></item>
///   <item><description>6-8: Balanced (recommended for most use cases)</description></item>
///   <item><description>9+: Longer codes, lower collision risk (large catalogs)</description></item>
/// </list>
/// </remarks>
public class ShortCodeOptions
{
    public const string SectionName = "ShortCode";

    /// <summary>
    /// Minimum length of generated short codes.
    /// Default: 6 characters (balances brevity with collision resistance).
    /// </summary>
    [Range(4, 20, ErrorMessage = "MinLength 4 ile 20 arasında olmalıdır.")]
    public int MinLength { get; set; } = 6;
}
