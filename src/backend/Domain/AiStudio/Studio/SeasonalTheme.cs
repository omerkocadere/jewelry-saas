namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// Sub-theme of the "Kampanya / Özel Gün" preset. Kullanıcı bu preseti seçtiğinde küçük bir listeden seçer;
/// hiçbir zaman tarihe göre OTOMATİK seçilmez (tarih yalnızca UI sıralamasını etkiler). Seçilmezse
/// <see cref="GeneralGift"/> kullanılır (nötr: din/tarih iddiası yok). Hicri-takvim bağımlılığı yoktur —
/// <see cref="Religious"/> görselini isteyen kuyumcu bunu zaten bilip seçer.
/// </summary>
public enum SeasonalTheme
{
    /// <summary>Genel Hediye / Premium Kampanya — nötr varsayılan.</summary>
    GeneralGift = 0,

    /// <summary>Bayram / dini-resmi özel gün hediyesi.</summary>
    Religious = 1,

    /// <summary>Bridal / düğün.</summary>
    Bridal = 2,

    /// <summary>Yılbaşı / kış.</summary>
    Winter = 3,

    /// <summary>Sevgililer Günü.</summary>
    Valentines = 4,

    /// <summary>Anneler Günü.</summary>
    MothersDay = 5,

    /// <summary>Sonbahar.</summary>
    Autumn = 6,
}
