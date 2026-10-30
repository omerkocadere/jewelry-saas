using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The three milyem figures a tenant saves for one hallmark — alış, satış and hasa dönüşüm çarpanı — on its
/// gold sheet and on its silver bar alike.
/// </summary>
/// <remarks>
/// Two tables because gold is held at seven karats and the silver bar at one, and a bar may be counted over
/// its hallmark where gold may not; one shape because the figures are the same three. The interface is what
/// lets the price and the çarpan be read by one routine instead of one copy per table
/// (<see cref="ValuationRates.PayableFineness"/>, <see cref="ValuationRates.PureFineness"/>).
/// </remarks>
public interface IFinenessRate
{
    Karat Purity { get; set; }

    decimal BuyFineness { get; set; }

    decimal SellFineness { get; set; }

    decimal PureFineness { get; set; }
}
