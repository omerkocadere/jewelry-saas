using System.Security.Cryptography;
using System.Text;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Devices;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Api.Filters;

/// <summary>
/// Requires a matching <c>X-Device-Key</c> header on the endpoint it is attached to, so a device
/// endpoint is not reachable by anyone who merely knows the URL. The expected value comes from
/// <see cref="DeviceAuthOptions"/>.
/// </summary>
/// <remarks>
/// An endpoint filter rather than middleware on purpose: middleware sees every request and would need
/// path-matching to scope itself, which silently stops matching the day a route is renamed. Attached to
/// the endpoint, the check travels with it and cannot drift.
/// </remarks>
internal sealed class DeviceKeyEndpointFilter : IEndpointFilter
{
    /// <summary>Header the device sends the shared secret in.</summary>
    public const string HeaderName = "X-Device-Key";

    private readonly byte[] _expectedKey;

    // Filters registered by type are instantiated once when the endpoint pipeline is built, so the
    // key is encoded here rather than on every request.
    public DeviceKeyEndpointFilter(IOptions<DeviceAuthOptions> options) =>
        _expectedKey = Encoding.UTF8.GetBytes(options.Value.Key);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var supplied = context.HttpContext.Request.Headers[HeaderName].ToString();

        // FixedTimeEquals, not ==: a comparison whose duration depends on the supplied value lets a
        // caller recover the key byte by byte. It returns false on a length mismatch, so a missing
        // header is covered too.
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), _expectedKey))
            return CustomResults.Problem(Result.Failure(DeviceErrors.InvalidKey));

        return await next(context);
    }
}
