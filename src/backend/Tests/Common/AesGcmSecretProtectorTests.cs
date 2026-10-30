using System.ComponentModel.DataAnnotations;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Services.Security;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A tenant's integration secret at rest. What has to hold: it comes back only under the key and the purpose
/// it went in with, a flipped byte is caught rather than decrypted into garbage, and the stored value never
/// carries the plaintext.
/// </summary>
public class AesGcmSecretProtectorTests
{
    private const string Purpose = "marketplace-connection:1:Ikas";

    private static readonly string KeyA = Convert.ToBase64String(
        Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()
    );
    private static readonly string KeyB = Convert.ToBase64String(
        Enumerable.Range(2, 32).Select(i => (byte)i).ToArray()
    );

    private static AesGcmSecretProtector Protector(string key) =>
        new(Options.Create(new SecretProtectionOptions { Key = key }));

    [Fact]
    public void AProtectedSecret_ComesBack_UnderTheSameKeyAndPurpose()
    {
        var protector = Protector(KeyA);

        var stored = protector.Protect("s_topsecret", Purpose);

        Assert.True(protector.TryUnprotect(stored, Purpose, out var plaintext));
        Assert.Equal("s_topsecret", plaintext);
    }

    [Fact]
    public void TheStoredValue_IsVersioned_AndNeverCarriesThePlaintext()
    {
        var stored = Protector(KeyA).Protect("s_topsecret", Purpose);

        Assert.StartsWith("v1.", stored);
        Assert.DoesNotContain("s_topsecret", stored);
    }

    [Fact]
    public void ProtectingTwice_DrawsAFreshNonceEachTime()
    {
        var protector = Protector(KeyA);

        Assert.NotEqual(protector.Protect("same", Purpose), protector.Protect("same", Purpose));
    }

    [Fact]
    public void AFlippedByte_IsRefused()
    {
        var protector = Protector(KeyA);
        var stored = protector.Protect("s_topsecret", Purpose);
        var bytes = Convert.FromBase64String(ToStandardBase64(stored["v1.".Length..]));
        bytes[^1] ^= 0x01;
        var tampered = "v1." + Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        Assert.False(protector.TryUnprotect(tampered, Purpose, out _));
    }

    [Fact]
    public void AnotherPurpose_CannotOpenIt()
    {
        var protector = Protector(KeyA);
        var stored = protector.Protect("s_topsecret", Purpose);

        // Another tenant's row: the ciphertext copied across tenants must not decrypt there.
        Assert.False(protector.TryUnprotect(stored, "marketplace-connection:2:Ikas", out _));
    }

    [Fact]
    public void AnotherKey_CannotOpenIt()
    {
        var stored = Protector(KeyA).Protect("s_topsecret", Purpose);

        // A test site restored from production data, running on its own key.
        Assert.False(Protector(KeyB).TryUnprotect(stored, Purpose, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("v2.AAAA")]
    [InlineData("plain-text-secret")]
    [InlineData("v1.***")]
    [InlineData("v1.AAAA")]
    public void AValueItDidNotWrite_IsRefused_NotThrown(string stored)
    {
        Assert.False(Protector(KeyA).TryUnprotect(stored, Purpose, out _));
    }

    private static string ToStandardBase64(string base64Url)
    {
        var s = base64Url.Replace('-', '+').Replace('_', '/');
        return s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
    }
}

/// <summary>The startup guard: a missing or malformed key must stop the app, not every connection at runtime.</summary>
public class SecretProtectionOptionsTests
{
    private static List<ValidationResult> Validate(SecretProtectionOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void AnUnsetKey_FailsStartup()
    {
        Assert.Contains(
            Validate(new SecretProtectionOptions()),
            r => r.MemberNames.Contains(nameof(SecretProtectionOptions.Key))
        );
    }

    [Theory]
    [InlineData("not base64 at all!")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==")] // 16 bytes: AES-128, not the 256 the format promises
    public void AKeyThatIsNot32Bytes_FailsStartup(string key)
    {
        Assert.Contains(
            Validate(new SecretProtectionOptions { Key = key }),
            r => r.MemberNames.Contains(nameof(SecretProtectionOptions.Key))
        );
    }

    [Fact]
    public void A32ByteKey_Passes()
    {
        var key = Convert.ToBase64String(new byte[32]);

        Assert.Empty(Validate(new SecretProtectionOptions { Key = key }));
    }
}
