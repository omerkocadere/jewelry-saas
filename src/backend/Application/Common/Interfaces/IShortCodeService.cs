namespace KuyumSmart.Application.Common.Interfaces;

/// <summary>
/// Service for encoding and decoding product short codes using Hashids algorithm.
/// Provides bi-directional conversion between (TenantId, ProductId) tuples and compact string codes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Purpose:</b>
/// Short codes enable human-friendly product identification for:
/// <list type="bullet">
///   <item><description>QR code URLs: https://kuyumsmart.com/p/AB12CD</description></item>
///   <item><description>Thermal label printing with minimal space</description></item>
///   <item><description>Manual product lookup by staff</description></item>
///   <item><description>Social media sharing with short URLs</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Implementation Technology:</b>
/// Uses HashidsNet library (https://github.com/ullmark/hashids.net) which implements Hashids algorithm.
/// NOT a cryptographic hash - designed for short, non-sequential IDs to prevent enumeration.
/// </para>
///
/// <para>
/// <b>Security Considerations:</b>
/// <list type="bullet">
///   <item><description>NOT reversible by third parties without salt (configured in appsettings.json)</description></item>
///   <item><description>Does NOT encrypt data - obfuscates numeric IDs only</description></item>
///   <item><description>Salt must be kept secret (use user-secrets or environment variables)</description></item>
///   <item><description>Changing salt invalidates ALL existing short codes (data migration required)</description></item>
///   <item><description>MinLength parameter adds entropy to prevent brute-force decoding</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Configuration (appsettings.json):</b>
/// <code>
/// {
///   "ShortCode": {
///     "Salt": "YourSecretSaltHere",        // Required: Secret string (min 16 chars recommended)
///     "MinLength": 6,                       // Optional: Minimum code length (default 6)
///     "Alphabet": null                      // Optional: Custom alphabet (default HashidsNet alphabet)
///   }
/// }
/// </code>
/// </para>
///
/// <para>
/// <b>Performance:</b>
/// Encoding/decoding are O(1) operations, extremely fast (microseconds).
/// No database lookups - purely mathematical conversion.
/// Safe to call millions of times per second.
/// </para>
/// </remarks>
/// <example>
/// Encoding product IDs to short codes:
/// <code>
/// var shortCode = shortCodeService.Encode(tenantId: 5, productId: 1234);
/// // Result: "AB12CD" (6 characters)
///
/// var (decodedTenantId, decodedProductId) = shortCodeService.Decode(shortCode);
/// // decodedTenantId = 5, decodedProductId = 1234
/// </code>
///
/// Using in QR code generation:
/// <code>
/// var product = await context.Products.FindAsync(productId);
/// var shortCode = shortCodeService.Encode(product.TenantId, product.Id);
/// var qrUrl = $"https://kuyumsmart.com/p/{shortCode}";
/// // QR code points to: https://kuyumsmart.com/p/AB12CD
/// </code>
///
/// Handling decode failures (invalid/tampered codes):
/// <code>
/// try
/// {
///     var (tenantId, productId) = shortCodeService.Decode("INVALID");
/// }
/// catch (ArgumentException ex)
/// {
///     // Invalid short code format or checksum failed
///     return Results.NotFound("Product not found");
/// }
/// </code>
/// </example>
public interface IShortCodeService
{
    /// <summary>
    /// Encodes a tenant ID and product ID pair into a short string code.
    /// </summary>
    /// <param name="tenantId">Tenant identifier (multi-tenancy isolation).</param>
    /// <param name="productId">Product identifier within tenant.</param>
    /// <returns>
    /// Short code string (default 6 characters, configurable via MinLength).
    /// Example: "AB12CD"
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Encoding Logic:</b>
    /// Combines tenantId and productId into a single integer array, then applies Hashids encoding.
    /// Output length depends on MinLength configuration and input values.
    /// </para>
    ///
    /// <para>
    /// <b>Collision Safety:</b>
    /// Hashids algorithm guarantees uniqueness for distinct (tenantId, productId) pairs.
    /// No two products will ever generate the same short code.
    /// </para>
    ///
    /// <para>
    /// <b>Case Sensitivity:</b>
    /// Output codes are CASE-SENSITIVE. "AB12CD" ≠ "ab12cd".
    /// Store and compare as-is without case normalization.
    /// </para>
    ///
    /// <para>
    /// <b>Performance:</b>
    /// O(1) constant time operation, ~1 microsecond.
    /// Safe to call in hot paths (request handling, batch processing).
    /// </para>
    ///
    /// <b>Thread Safety:</b>
    /// Implementation MUST be thread-safe. Hashids library is immutable and thread-safe.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown if tenantId or productId are negative or zero.
    /// </exception>
    string Encode(int tenantId, int productId);

    /// <summary>
    /// Decodes a short code string back to the original tenant ID and product ID pair.
    /// </summary>
    /// <param name="shortCode">Short code string to decode (e.g., "AB12CD").</param>
    /// <returns>
    /// Tuple containing (TenantId, ProductId).
    /// Example: (5, 1234)
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Decoding Logic:</b>
    /// Applies Hashids decoding to extract original integer array, then splits into tenantId and productId.
    /// Validates that exactly 2 integers were encoded.
    /// </para>
    ///
    /// <para>
    /// <b>Security Note:</b>
    /// Decoding does NOT verify that product exists or user has access.
    /// ALWAYS validate returned IDs against database and authorization rules.
    /// </para>
    ///
    /// <para>
    /// <b>Tamper Detection:</b>
    /// Hashids includes internal checksum - modified codes will fail decoding.
    /// Safe to expose short codes publicly without encryption.
    /// </para>
    ///
    /// <b>Error Handling:</b>
    /// <list type="bullet">
    ///   <item><description>Invalid format → ArgumentException</description></item>
    ///   <item><description>Tampered code → ArgumentException</description></item>
    ///   <item><description>Empty/null → ArgumentNullException</description></item>
    /// </list>
    ///
    /// <b>Performance:</b>
    /// O(1) constant time operation, ~1 microsecond.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown if shortCode is null or whitespace.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown if shortCode format is invalid, tampered, or doesn't decode to exactly 2 integers.
    /// Error message: "Invalid short code format" or "Short code must decode to tenantId and productId"
    /// </exception>
    (int TenantId, int ProductId) Decode(string shortCode);
}
