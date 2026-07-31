using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Shared secret for the endpoints the RFID handheld terminal calls (today: the product-image
/// redirect). The device sends it in an <c>X-Device-Key</c> header; the value lives only in the server
/// environment (<c>DeviceAuth__Key</c>), never in committed config.
/// </summary>
/// <remarks>
/// The same secret is compiled into a single APK shared by every tenant, so anyone who decompiles it can
/// read it — this authenticates neither a user nor a tenant. What it does buy: the endpoint stops being
/// reachable by anyone who merely knows the URL, and the secret is revocable server-side. Real
/// per-operator authentication is the proper fix and is out of scope here.
/// </remarks>
public sealed class DeviceAuthOptions
{
    public const string SectionName = "DeviceAuth";

    /// <summary>
    /// Expected <c>X-Device-Key</c> value. Required: without it every device request would 401, so the
    /// app fails at startup instead of failing the whole fleet at runtime.
    /// Rotating it needs an app release — fleet APKs carry the old value — so pick a long random value once.
    /// </summary>
    [Required]
    public string Key { get; init; } = string.Empty;
}
