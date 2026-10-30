using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.Common.Interfaces.OrderTracking;

/// <summary>
/// What the order-tracking panel reads from a tenant's ikas store: its products and its orders. Reads only — the panel
/// never writes to ikas. Shares the connection, token, call budget and retry rule of <see cref="Marketplace.IIkasClient"/>.
/// </summary>
public interface IIkasShopReader
{
    /// <summary>The store's merchant id — part of every product picture's address.</summary>
    Task<Result<string>> GetMerchantIdAsync(IkasCredentials credentials, CancellationToken cancellationToken);

    /// <summary>Every product of the store, all pages, with the personalization prompt of its option set.</summary>
    Task<Result<IReadOnlyList<IkasCatalogProduct>>> ListProductsAsync(
        IkasCredentials credentials,
        CancellationToken cancellationToken
    );

    /// <summary>Every order changed in ikas at or after <paramref name="since"/>, all pages of it.</summary>
    Task<Result<IReadOnlyList<IkasTrackedOrder>>> ListOrdersChangedSinceAsync(
        IkasCredentials credentials,
        DateTimeOffset since,
        CancellationToken cancellationToken
    );
}
