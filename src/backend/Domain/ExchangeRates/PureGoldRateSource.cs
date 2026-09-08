namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>Bir kaydın mühürlendiği has gram kurunun nereden geldiği.</summary>
/// <remarks>
/// <para><b>Sonradan hesaplanamaz.</b> Besleme geri gelir, satırlar birikir, ve "o an tazesi var
/// mıydı" sorusu geriye dönük cevapsız kalır. Yazılmazsa kaybolur.</para>
///
/// <para><c>bool</c> değil enum: iptal kaydı orijinalin mührünü taşır, kaynağını da taşımak
/// zorundadır — ve üçüncü bir kaynak çıktığı gün iki değerli bir alan yalan söylemeye başlar.</para>
/// </remarks>
public enum PureGoldRateSource
{
    /// <summary>Besleme verdi, tazelik penceresi içinde.</summary>
    Feed = 1,

    /// <summary>Besleme susmuştu; tezgâhtaki insan yazdı. Kim yazdığı satırın kendi aktör alanında.</summary>
    Entered = 2,
}
