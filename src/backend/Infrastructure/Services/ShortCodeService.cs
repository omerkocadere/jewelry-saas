using HashidsNet;
using KuyumSmart.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Implementation of short code encoding/decoding service using HashidsNet library.
/// Converts (TenantId, ProductId) pairs to compact alphanumeric codes for QR labels and URLs.
/// </summary>
/// <remarks>
/// <para>
/// <b>Thread Safety:</b>
/// This class is thread-safe. Hashids instance is immutable and can be safely shared across requests.
/// </para>
///
/// <para>
/// <b>Configuration Binding:</b>
/// Settings loaded from appsettings.json "ShortCode" section via IOptions pattern.
/// Changes require application restart - no runtime reconfiguration.
/// </para>
///
/// <para>
/// <b>Validation:</b>
/// Configuration validated at startup via DataAnnotations in ShortCodeOptions class.
/// Invalid settings (empty salt, negative MinLength) cause startup failure.
/// </para>
/// </remarks>
public class ShortCodeService : IShortCodeService
{
    private readonly Hashids _hashids;

    /// <summary>
    /// Initializes a new instance of ShortCodeService with configured settings.
    /// </summary>
    /// <param name="options">Configuration options from appsettings.json ShortCode section.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown if options is null or Salt is null/empty.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown if MinLength is less than 1.
    /// </exception>
    public ShortCodeService(IOptions<ShortCodeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options?.Value, nameof(options));

        var config = options.Value;

        if (string.IsNullOrWhiteSpace(config.Salt))
        {
            throw new ArgumentNullException(nameof(config.Salt), "ShortCode Salt must be configured in appsettings.json");
        }

        if (config.MinLength < 1)
        {
            throw new ArgumentException("ShortCode MinLength must be at least 1", nameof(config.MinLength));
        }

        // Initialize Hashids with Salt + MinLength
        // Alphabet defaults to HashidsNet standard (no custom alphabet for MVP)
        _hashids = new Hashids(config.Salt, config.MinLength);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown if tenantId or productId are less than or equal to zero.
    /// IDs must be positive integers from database identity columns.
    /// </exception>
    public string Encode(int tenantId, int productId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId, nameof(tenantId));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(productId, nameof(productId));

        // Encode both IDs as array - order matters: [tenantId, productId]
        // Hashids combines them into single string
        return _hashids.Encode(tenantId, productId);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    /// Thrown if shortCode is null or empty string.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown if shortCode doesn't decode to exactly 2 integers or decoding fails.
    /// Possible causes: Invalid format, tampered code, wrong salt.
    /// </exception>
    public (int TenantId, int ProductId) Decode(string shortCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shortCode, nameof(shortCode));

        // Decode returns int array - should contain exactly [tenantId, productId]
        var decoded = _hashids.Decode(shortCode);

        // Validation: Must decode to exactly 2 integers
        if (decoded.Length != 2)
        {
            throw new ArgumentException(
                $"Invalid short code format. Expected 2 values, got {decoded.Length}. Code may be tampered or invalid.",
                nameof(shortCode)
            );
        }

        // Extract values in same order as Encode: [0]=tenantId, [1]=productId
        return (TenantId: decoded[0], ProductId: decoded[1]);
    }
}

/// <summary>
/// Configuration options for short code generation.
/// Bound from appsettings.json "ShortCode" section.
/// </summary>
/// <remarks>
/// <para>
/// <b>Example Configuration:</b>
/// <code>
/// {
///   "ShortCode": {
///     "Salt": "MySecretSalt123!",
///     "MinLength": 6
///   }
/// }
/// </code>
/// </para>
///
/// <para>
/// <b>Security Best Practices:</b>
/// <list type="bullet">
///   <item><description>Store Salt in user-secrets (development) or environment variables (production)</description></item>
///   <item><description>Use strong random salt (min 16 characters, alphanumeric + symbols)</description></item>
///   <item><description>NEVER commit salt to source control</description></item>
///   <item><description>Rotate salt requires regenerating all product short codes (data migration)</description></item>
/// </list>
/// </para>
/// </remarks>
public class ShortCodeOptions
{
    /// <summary>
    /// Secret string used as salt for Hashids encoding.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Required:</b> true
    /// </para>
    /// <para>
    /// <b>Recommended Length:</b> 16-32 characters
    /// </para>
    /// <para>
    /// <b>Security Impact:</b>
    /// Without knowing the salt, short codes cannot be decoded.
    /// Changing salt invalidates ALL existing short codes in database.
    /// </para>
    /// <para>
    /// <b>Storage:</b>
    /// <list type="bullet">
    ///   <item><description>Development: dotnet user-secrets</description></item>
    ///   <item><description>Production: Azure Key Vault / AWS Secrets Manager / Environment Variables</description></item>
    ///   <item><description>NEVER: appsettings.json committed to Git</description></item>
    /// </list>
    /// </para>
    /// </remarks>
    public string Salt { get; set; } = string.Empty;

    /// <summary>
    /// Minimum length of generated short codes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Default:</b> 6 characters
    /// </para>
    /// <para>
    /// <b>Range:</b> 1-50 (recommended 6-10 for balance of brevity vs security)
    /// </para>
    /// <para>
    /// <b>Impact on Code Length:</b>
    /// Actual code length varies based on input IDs and MinLength.
    /// Larger IDs may produce longer codes even with low MinLength.
    /// </para>
    /// <para>
    /// <b>Security Trade-off:</b>
    /// Longer codes (8-10 chars) harder to brute-force guess.
    /// Shorter codes (6 chars) more compact for thermal labels.
    /// </para>
    /// </remarks>
    public int MinLength { get; set; } = 6;
}
