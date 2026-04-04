namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Encodes/decodes (TenantId, ProductId) pairs into short alphanumeric Sqids codes.
/// </summary>
public interface IShortCodeService
{
    /// <summary>Encodes (tenantId, productId) into a short alphanumeric code.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if tenantId or productId ≤ 0.</exception>
    string Encode(int tenantId, int productId);

    /// <summary>Decodes a short code back to (TenantId, ProductId).</summary>
    /// <exception cref="ArgumentException">Thrown if the code is null, empty, invalid, or tampered.</exception>
    (int TenantId, int ProductId) Decode(string shortCode);
}
