using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using KuyumSmart.Application.Common.Interfaces.Security;

namespace KuyumSmart.Infrastructure.Services.Security;

/// <summary>
/// AES-256-GCM under the platform key from <see cref="SecretProtectionOptions"/>. Stored form:
/// <c>v1.</c> + base64url(12-byte nonce ‖ ciphertext ‖ 16-byte tag), with the purpose as associated data.
/// </summary>
/// <remarks>
/// <para><b>Why not ASP.NET Core Data Protection.</b> Its key ring here is the auth cookies' ring — machine-bound
/// on IIS, a file share on Azure — so a server move would silently lose every stored secret, and persisting the
/// ring to the database would leave the keys unencrypted beside the ciphertext they open. Its own guidance
/// also rules out indefinite persistence of confidential payloads. A dedicated key from the environment keeps
/// the two apart: a database leak alone opens nothing.</para>
/// <para>The <c>v1.</c> prefix leaves room to rotate: a later key gets <c>v2.</c> and reads both.</para>
/// </remarks>
internal sealed class AesGcmSecretProtector(IOptions<SecretProtectionOptions> options) : ISecretProtector
{
    private const string Version = "v1.";
    private const int NonceSize = 12; // AesGcm.NonceByteSizes.MaxSize — the only size GCM is specified for
    private const int TagSize = 16;

    private readonly byte[] _key = options.Value.KeyBytes();

    public string Protect(string plaintext, string purpose)
    {
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var payload = new byte[NonceSize + plain.Length + TagSize];
        var nonce = payload.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        // Per call, not a field: AesGcm is not documented as thread-safe, and construction is cheap.
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(
            nonce,
            plain,
            payload.AsSpan(NonceSize, plain.Length),
            payload.AsSpan(NonceSize + plain.Length, TagSize),
            Encoding.UTF8.GetBytes(purpose)
        );

        return Version + Base64Url.EncodeToString(payload);
    }

    public bool TryUnprotect(string protectedValue, string purpose, [NotNullWhen(true)] out string? plaintext)
    {
        plaintext = null;
        if (!protectedValue.StartsWith(Version, StringComparison.Ordinal))
            return false;

        byte[] payload;
        try
        {
            payload = Base64Url.DecodeFromChars(protectedValue.AsSpan(Version.Length));
        }
        catch (FormatException)
        {
            return false;
        }

        if (payload.Length < NonceSize + TagSize)
            return false;

        var cipherLength = payload.Length - NonceSize - TagSize;
        var plain = new byte[cipherLength];
        try
        {
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(
                payload.AsSpan(0, NonceSize),
                payload.AsSpan(NonceSize, cipherLength),
                payload.AsSpan(NonceSize + cipherLength, TagSize),
                plain,
                Encoding.UTF8.GetBytes(purpose)
            );
        }
        catch (AuthenticationTagMismatchException)
        {
            return false;
        }

        plaintext = Encoding.UTF8.GetString(plain);
        return true;
    }
}
