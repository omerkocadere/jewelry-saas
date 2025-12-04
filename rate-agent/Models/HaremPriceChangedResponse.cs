using Newtonsoft.Json;

namespace KuyumSmart.RateAgent.Models;

public class PriceChangedResponse
{
    [JsonProperty("meta")]
    public Meta? Meta { get; set; }

    [JsonProperty("data")]
    public PriceData? Data { get; set; }
}

public class Meta
{
    [JsonProperty("time")]
    public long Time { get; set; }

    [JsonProperty("tarih")]
    public string? Tarih { get; set; }
}

public class PriceData
{
    [JsonProperty("ALTIN")]
    public CurrencyData? Altin { get; set; }

    [JsonProperty("GUMUSTRY")]
    public CurrencyData? GumusTry { get; set; }

    [JsonProperty("USDTRY")]
    public CurrencyData? UsdTry { get; set; }

    [JsonProperty("EURTRY")]
    public CurrencyData? EurTry { get; set; }
}

public class CurrencyData
{
    [JsonProperty("code")]
    public string? Code { get; set; }

    [JsonProperty("alis")]
    public string? Alis { get; set; }

    [JsonProperty("satis")]
    public string? Satis { get; set; }

    [JsonProperty("tarih")]
    public string? Tarih { get; set; }

    [JsonProperty("dir")]
    public Direction? Dir { get; set; }

    [JsonProperty("dusuk")]
    public decimal? Dusuk { get; set; }

    [JsonProperty("yuksek")]
    public decimal? Yuksek { get; set; }

    [JsonProperty("kapanis")]
    public decimal? Kapanis { get; set; }
}

public class Direction
{
    [JsonProperty("alis_dir")]
    public string? AlisDir { get; set; }

    [JsonProperty("satis_dir")]
    public string? SatisDir { get; set; }
}

