using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Services.Security;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>The real secret protector under an all-zero key: what it seals opens, and no deploy's key opens it.</summary>
internal static class TestSecretProtector
{
    public static readonly AesGcmSecretProtector Instance = new(
        Microsoft.Extensions.Options.Options.Create(new SecretProtectionOptions { Key = Convert.ToBase64String(new byte[32]) })
    );
}
