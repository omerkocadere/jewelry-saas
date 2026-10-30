using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// The platform key that encrypts secrets a tenant hands us — today an ikas client secret — before they are
/// stored. Lives only in the server environment (<c>SecretProtection__Key</c>), never in committed config
/// and never in the database next to what it protects.
/// </summary>
/// <remarks>
/// <para>Each environment gets its own key. The test database is restored from production, and with a
/// different key the copied connections simply fail to open there: the test site cannot act on a real
/// tenant's integration. That is the intended outcome, and the screens report it as "reconnect".</para>
/// <para>Losing the key loses every stored integration secret — the tenants reconnect, nothing else is lost.
/// Back it up with the other <c>.env</c> secrets.</para>
/// </remarks>
public sealed class SecretProtectionOptions : IValidatableObject
{
    public const string SectionName = "SecretProtection";

    /// <summary>A 256-bit AES key, base64. Generate one with <c>openssl rand -base64 32</c>.</summary>
    [Required]
    public string Key { get; init; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Key))
            yield break; // [Required] already reported it

        Span<byte> buffer = stackalloc byte[64];
        if (!Convert.TryFromBase64String(Key, buffer, out var written) || written != 32)
        {
            yield return new ValidationResult(
                $"{SectionName}:{nameof(Key)} must be a base64-encoded 32-byte (256-bit) key.",
                [nameof(Key)]
            );
        }
    }

    /// <summary>The key bytes. Only valid once <see cref="Validate"/> has passed.</summary>
    public byte[] KeyBytes() => Convert.FromBase64String(Key);
}
