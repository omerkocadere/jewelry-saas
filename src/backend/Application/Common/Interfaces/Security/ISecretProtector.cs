using System.Diagnostics.CodeAnalysis;

namespace KuyumSmart.Application.Common.Interfaces.Security;

/// <summary>
/// Encrypts a secret a tenant hands us before it is stored, and opens it again when it is needed.
/// </summary>
/// <remarks>
/// <paramref name="purpose"/> binds a value to where it lives (<c>marketplace-connection:{tenantId}:{channel}</c>):
/// the same ciphertext copied into another row, another tenant's, will not open there.
/// </remarks>
public interface ISecretProtector
{
    string Protect(string plaintext, string purpose);

    /// <summary>
    /// False when the value was not written by this key for this purpose — tampered, copied, or written under
    /// another environment's key. Never throws for a bad value: an unreadable secret is a state the screens
    /// report ("reconnect"), not an error.
    /// </summary>
    bool TryUnprotect(string protectedValue, string purpose, [NotNullWhen(true)] out string? plaintext);
}
