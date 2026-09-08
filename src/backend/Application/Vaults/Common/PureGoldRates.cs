using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>Bir yazının mühürleneceği has gram kuru, ve nereden geldiği.</summary>
public readonly record struct ResolvedPureGoldRate(decimal Price, PureGoldRateSource Source);

/// <summary>
/// Bir yazının mühürleneceği kurun <b>tek</b> sahibi.
/// </summary>
/// <remarks>
/// <para><b>Neden tek.</b> Fiş kendi okumasını yapıyordu, kasa kendi okumasını. Pratikte aynı anlık
/// görüntüye düşüyorlardı ama garanti yoktu — ve "bir soruya iki cevap" bu modülün tekrar tekrar
/// ürettiği hata. Tek okuma varsa iki rakam ayrışamaz.</para>
///
/// <para><b>Besleme konuşabildiği sürece tek yetkili odur.</b> Bildirilen rakam yalnızca onun
/// sessizliğinde kullanılır. Tersi, tezgâhtaki birinin kendi kurunu canlı beslemenin üstüne
/// yazabilmesi olurdu — ve kâr bu rakamdan hesaplanıyor.</para>
///
/// <para>İstek başına yaşar (scoped): bildirim de, önbellek de bir işleme aittir.</para>
/// </remarks>
internal sealed class PureGoldRates(IExchangeRateService exchangeRates)
{
    private readonly Dictionary<DisplayCurrency, decimal> _declared = [];
    private readonly Dictionary<DisplayCurrency, decimal?> _feed = [];

    /// <summary>
    /// Beslemenin sessizliğinde kullanılacak rakamı bildirir. İşlemin sahibi handler, yazmaya
    /// başlamadan önce çağırır.
    /// </summary>
    /// <remarks>
    /// Para birimi başına, çünkü kur para birimine bağlıdır: ₺ fiş içindeki dolar tahsilatı doların
    /// has kurunu ister ve o başka bir rakamdır.
    /// </remarks>
    public void Declare(DisplayCurrency currency, decimal rate) => _declared[currency] = rate;

    /// <summary>
    /// Bu yazının mühürleneceği kur, ya da <c>null</c> — ne besleme ne insan cevap verebiliyorsa.
    /// </summary>
    public async Task<ResolvedPureGoldRate?> ForAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        if (!_feed.TryGetValue(currency, out var fed))
        {
            fed = (
                await exchangeRates.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, currency, cancellationToken)
            )?.Price;

            // Null de önbelleklenir: bir an önce cevap veremeyen besleme, aynı işlem içinde fikir
            // değiştirmiş olmaz.
            _feed[currency] = fed;
        }

        if (fed is { } price and > 0m)
            return new ResolvedPureGoldRate(price, PureGoldRateSource.Feed);

        return _declared.TryGetValue(currency, out var declared) && declared > 0m
            ? new ResolvedPureGoldRate(declared, PureGoldRateSource.Entered)
            : null;
    }
}
