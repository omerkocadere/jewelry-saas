using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// Has gram kurunu söyleyen, geri kalanına dokunulduğunda patlayan çift.
/// </summary>
/// <remarks>
/// Repoda mock kütüphanesi yok ve olmasın: elle yazılmış bir çift, hangi metodun gerçekten
/// çağrıldığını sessizce gizlemez. Kullanılmayanlar <see cref="NotSupportedException"/> atar, çünkü
/// bir gün biri onlardan birine dayanırsa test kırılarak söylemelidir.
/// </remarks>
internal class StubExchangeRateService(decimal? gramRate) : IExchangeRateService
{
    public virtual Task<MetalRate?> GetMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(gramRate is { } price ? new MetalRate(price, Provider.Harem) : null);

    public Task<PairSnapshot> GetPairSnapshotAsync(
        CurrencyCode symbol,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<MetalRatesResult> GetMetalRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetConversionRatesAsync(
        DisplayCurrency target,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException();

    public Task<Quote?> GetQuoteAsync(CurrencyCode symbol, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
