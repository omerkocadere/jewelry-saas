namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Encodes/decodes (TenantId, ProductId) pairs into short alphanumeric Sqids codes.
/// </summary>
public interface IShortCodeService
{
    /// <summary>Encodes (tenantId, productId) into a short alphanumeric code.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if tenantId or productId ≤ 0.</exception>
    string Encode(int tenantId, int productId);

    /// <summary>
    /// Attempts to decode and validates via round-trip (Encode(Decode(x)) == x).
    /// Returns true only for genuine Sqids-encoded ShortCodes.
    /// </summary>
    bool TryDecode(string code, out int tenantId, out int productId);
}
