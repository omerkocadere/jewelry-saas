using System.Text.Json.Serialization;

namespace RateAgent.Services.Harem;

internal sealed class HaremPriceChangedResponse
{
    [JsonPropertyName("meta")]
    public HaremMeta? Meta { get; set; }

    [JsonPropertyName("data")]
    public HaremPriceData? Data { get; set; }
}

internal sealed class HaremMeta
{
    [JsonPropertyName("time")]
    public long Time { get; set; }

    [JsonPropertyName("tarih")]
    public string? Date { get; set; }
}

internal sealed class HaremPriceData
{
    [JsonPropertyName("ALTIN")]
    public HaremCurrencyData? XAU_TRY { get; set; }

    [JsonPropertyName("GUMUSTRY")]
    public HaremCurrencyData? XAG_TRY { get; set; }

    [JsonPropertyName("USDTRY")]
    public HaremCurrencyData? USD_TRY { get; set; }

    [JsonPropertyName("EURTRY")]
    public HaremCurrencyData? EUR_TRY { get; set; }
}

internal sealed class HaremCurrencyData
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("alis")]
    [JsonConverter(typeof(StringOrNumberConverter))]
    public string? BuyingPrice { get; set; }

    [JsonPropertyName("satis")]
    [JsonConverter(typeof(StringOrNumberConverter))]
    public string? SellingPrice { get; set; }

    [JsonPropertyName("tarih")]
    public string? Date { get; set; }

    [JsonPropertyName("dir")]
    public HaremDirection? Direction { get; set; }

    [JsonPropertyName("dusuk")]
    public decimal? Low { get; set; }

    [JsonPropertyName("yuksek")]
    public decimal? High { get; set; }

    [JsonPropertyName("kapanis")]
    public decimal? Close { get; set; }
}

internal sealed class HaremDirection
{
    [JsonPropertyName("alis_dir")]
    public string? BuyingDirection { get; set; }

    [JsonPropertyName("satis_dir")]
    public string? SellingDirection { get; set; }
}
