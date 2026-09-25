using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The three milyem figures a shop saves for one hallmark — alış, satış and hasa dönüşüm çarpanı — on
/// its scrap sheet and on its bullion sheet alike.
/// </summary>
/// <remarks>
/// Two tables because 22K hurda and a 22K bar are two valuables with a figure each (see
/// <see cref="ValuationRates.BarPureFineness"/>); one shape because the figures are the same three. The
/// interface is what lets the sheet be saved by one routine instead of one copy per table.
/// </remarks>
public interface IFinenessRate
{
    Karat Purity { get; set; }

    decimal BuyFineness { get; set; }

    decimal SellFineness { get; set; }

    decimal PureFineness { get; set; }
}
