using KuyumSmart.RateAgent.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using System.Data;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

namespace KuyumSmart.RateAgent.Services;

public class AltinKaynakService
{
    private readonly ILogger<AltinKaynakService> _logger;
    private readonly IConfiguration _configuration;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IHttpClientFactory _httpClientFactory;
    private Timer? _pollTimer;
    private bool _isFirstSave = true;

    public AltinKaynakService(
        ILogger<AltinKaynakService> logger,
        IConfiguration configuration,
        IServiceScopeFactory serviceScopeFactory,
        IHttpClientFactory httpClientFactory)
    {
        _logger = logger;
        _configuration = configuration;
        _serviceScopeFactory = serviceScopeFactory;
        _httpClientFactory = httpClientFactory;
    }

    private static DateTimeOffset GetTurkeyTime()
    {
        try
        {
            // Windows'ta "Turkey Standard Time", Linux'ta "Europe/Istanbul"
            var timeZoneId = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? "Turkey Standard Time"
                : "Europe/Istanbul";

            var turkeyTimeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, turkeyTimeZone);
        }
        catch
        {
            // Fallback: UTC + 3 saat
            return DateTimeOffset.UtcNow.AddHours(3);
        }
    }

    public void StartPeriodicPolling(CancellationToken cancellationToken)
    {
        var pollInterval = _configuration.GetValue<int>("AltinKaynak:PollIntervalSeconds", 60);

        _pollTimer = new Timer(async _ =>
        {
            try
            {
                await FetchAndSaveRatesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Altın Kaynak verisi alınırken hata oluştu");
            }
        },
            null,
            TimeSpan.Zero, // İlk çalıştırmada bekleme
            TimeSpan.FromSeconds(pollInterval));

        _logger.LogInformation("Altın Kaynak periyodik sorgulama başlatıldı: {Interval} saniye aralıklarla sorgulanacak", pollInterval);
    }

    public void Stop()
    {
        _pollTimer?.Dispose();
        _logger.LogInformation("Altın Kaynak servisi durduruldu");
    }

    private async Task FetchAndSaveRatesAsync()
    {
        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var rateDataService = scope.ServiceProvider.GetRequiredService<RateDataService>();
            var httpClient = _httpClientFactory.CreateClient();

            var rates = await FetchRatesAsync(httpClient);

            if (rates.Count > 0)
            {
                if (_isFirstSave)
                {
                    await rateDataService.SaveRatesAsync(rates);
                    _isFirstSave = false;
                    _logger.LogInformation("Altın Kaynak - İlk kur bilgileri kaydedildi: {Currencies}",
                        string.Join(", ", rates.Select(r => $"{r.CurrencyName}({r.CurrencyCode})")));
                }
                else
                {
                    await rateDataService.SaveRatesAsync(rates);
                    _logger.LogDebug("Altın Kaynak - {Count} adet kur bilgisi kontrol edildi", rates.Count);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Altın Kaynak verisi kaydedilirken hata oluştu");
        }
    }

    private async Task<List<Rate>> FetchRatesAsync(HttpClient httpClient)
    {
        var rates = new List<Rate>();
        var queryDate = GetTurkeyTime();

        try
        {
            // SOAP isteği oluştur (Altın Kaynak SOAP 1.1 formatı - GetMain)
            var soapRequest = CreateSoapRequest();
            var content = new StringContent(soapRequest, Encoding.UTF8, "text/xml");
            content.Headers.Add("SOAPAction", "\"http://data.altinkaynak.com/GetMain\"");

            // SOAP servisine istek gönder
            var response = await httpClient.PostAsync("http://data.altinkaynak.com/DataService.asmx", content);

            var xmlResponse = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Altın Kaynak SOAP servisi hata döndü: StatusCode={StatusCode}, Response={Response}",
                    response.StatusCode, xmlResponse);
                throw new HttpRequestException($"Altın Kaynak servisi hata döndü: {response.StatusCode}");
            }

            // GetMain metodunun döndürdüğü XML'i parse et
            // GetMainResult içindeki XML'i çıkar (yeni format: <Kurlar> root elementi)
            string xml = ExtractXmlFromSoapResponse(xmlResponse);

            _logger.LogDebug("Altın Kaynak - GetMainResult içindeki XML (escaped): {Xml}", xml);

            if (string.IsNullOrWhiteSpace(xml))
            {
                _logger.LogWarning("Altın Kaynak SOAP response'dan XML çıkarılamadı veya boş");
                return rates;
            }

            // XML escape edilmiş string'i decode et (&lt; -> <, &gt; -> >, &amp; -> &)
            xml = System.Net.WebUtility.HtmlDecode(xml);

            _logger.LogDebug("Altın Kaynak - GetMainResult içindeki XML (decoded): {Xml}", xml);

            // Yeni XML formatını parse et: <Kurlar><Kur>...</Kur></Kurlar>
            var xmlDoc = new XmlDocument();
            xmlDoc.LoadXml(xml);

            // Kurlar root elementini bul
            var kurlarNode = xmlDoc.SelectSingleNode("//Kurlar");
            if (kurlarNode == null)
            {
                _logger.LogWarning("Altın Kaynak XML'de Kurlar elementi bulunamadı");
                return rates;
            }

            // Kur elementlerini bul
            var kurNodes = xmlDoc.SelectNodes("//Kur");
            if (kurNodes == null || kurNodes.Count == 0)
            {
                _logger.LogWarning("Altın Kaynak XML'de Kur elementi bulunamadı");
                return rates;
            }

            // AG_T, HH_T, EUR, USD kodlarını işle
            foreach (XmlNode kurNode in kurNodes)
            {
                var kodNode = kurNode.SelectSingleNode("Kod");
                var kod = kodNode?.InnerText;

                if (string.IsNullOrEmpty(kod))
                    continue;

                // Sadece istenen kodları işle
                if (kod == "HH_T" || kod == "AG_T" || kod == "EUR" || kod == "USD")
                {
                    var rate = CreateRateFromXmlNode(kurNode, kod, queryDate);
                    if (rate != null)
                    {
                        rates.Add(rate);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Altın Kaynak SOAP servisinden veri alınırken hata oluştu");
            throw;
        }

        return rates;
    }

    private string CreateSoapRequest()
    {
        // Altın Kaynak SOAP 1.1 formatı (dokümantasyona göre)
        var username = _configuration["AltinKaynak:Username"] ?? "AltinkaynakWebServis";
        var password = _configuration["AltinKaynak:Password"] ?? "AltinkaynakWebServis";

        return $@"<?xml version=""1.0"" encoding=""utf-8""?>
                    <soap:Envelope xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"" xmlns:xsd=""http://www.w3.org/2001/XMLSchema"" xmlns:soap=""http://schemas.xmlsoap.org/soap/envelope/"">
                    <soap:Header>
                        <AuthHeader xmlns=""http://data.altinkaynak.com/"">
                        <Username>{username}</Username>
                        <Password>{password}</Password>
                        </AuthHeader>
                    </soap:Header>
  <soap:Body>
    <GetMain xmlns=""http://data.altinkaynak.com/"" />
  </soap:Body>
                    </soap:Envelope>";
    }

    private string ExtractXmlFromSoapResponse(string xmlResponse)
    {
        if (string.IsNullOrWhiteSpace(xmlResponse))
        {
            _logger.LogWarning("SOAP response boş");
            return string.Empty;
        }

        try
        {
            // SOAP response'dan GetGoldResult içindeki XML'i çıkar
            // WCF proxy'nin GetGold(header) metodunun döndürdüğü XML formatı
            var xmlDoc = new XmlDocument();
            xmlDoc.LoadXml(xmlResponse);

            var namespaceManager = new XmlNamespaceManager(xmlDoc.NameTable);
            namespaceManager.AddNamespace("soap", "http://schemas.xmlsoap.org/soap/envelope/");
            namespaceManager.AddNamespace("altinkaynak", "http://data.altinkaynak.com/");

            var resultNode = xmlDoc.SelectSingleNode("//altinkaynak:GetMainResult", namespaceManager);

            if (resultNode != null && !string.IsNullOrWhiteSpace(resultNode.InnerXml))
            {
                return resultNode.InnerXml;
            }

            // Alternatif namespace denemesi (tempuri.org)
            var altNamespaceManager = new XmlNamespaceManager(xmlDoc.NameTable);
            altNamespaceManager.AddNamespace("soap", "http://schemas.xmlsoap.org/soap/envelope/");
            altNamespaceManager.AddNamespace("temp", "http://tempuri.org/");
            resultNode = xmlDoc.SelectSingleNode("//temp:GetMainResult", altNamespaceManager);

            if (resultNode != null && !string.IsNullOrWhiteSpace(resultNode.InnerXml))
            {
                _logger.LogDebug("GetMainResult tempuri.org namespace'i ile bulundu");
                return resultNode.InnerXml;
            }

            _logger.LogWarning("SOAP response'da GetMainResult bulunamadı. Response: {Response}", xmlResponse);
            return string.Empty;
        }
        catch (XmlException ex)
        {
            _logger.LogError(ex, "SOAP response XML parse edilemedi. Response: {Response}", xmlResponse);
            return string.Empty;
        }
    }

    private Rate? CreateRateFromRow(DataRow row, string currencyCode, string currencyName, DateTimeOffset queryDate)
    {
        try
        {
            var alis = row["Alis"]?.ToString();
            var satis = row["Satis"]?.ToString();
            var guncellenmeZamani = row["GuncellenmeZamani"]?.ToString();

            if (string.IsNullOrEmpty(alis) || string.IsNullOrEmpty(satis))
            {
                return null;
            }

            var buyingPrice = decimal.Parse(alis, new CultureInfo("en-GB"));
            var sellingPrice = decimal.Parse(satis, new CultureInfo("en-GB"));
            var rateDate = !string.IsNullOrEmpty(guncellenmeZamani)
                ? DateTimeOffset.Parse(guncellenmeZamani, new CultureInfo("tr-TR"))
                : queryDate;

            return new Rate
            {
                Source = "Altın Kaynak",
                CurrencyCode = currencyCode,
                CurrencyName = currencyName,
                BuyingPrice = buyingPrice,
                SellingPrice = sellingPrice,
                RateDate = rateDate,
                QueryDate = queryDate
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "{CurrencyName} verisi parse edilemedi", currencyName);
            return null;
        }
    }

    private Rate? CreateRateFromXmlNode(XmlNode kurNode, string kod, DateTimeOffset queryDate)
    {
        try
        {
            var alisNode = kurNode.SelectSingleNode("Alis");
            var satisNode = kurNode.SelectSingleNode("Satis");
            var aciklamaNode = kurNode.SelectSingleNode("Aciklama");
            var guncellenmeZamaniNode = kurNode.SelectSingleNode("GuncellenmeZamani");

            var alis = alisNode?.InnerText;
            var satis = satisNode?.InnerText;
            var aciklama = aciklamaNode?.InnerText;
            var guncellenmeZamani = guncellenmeZamaniNode?.InnerText;

            if (string.IsNullOrEmpty(alis) || string.IsNullOrEmpty(satis))
            {
                return null;
            }

            var buyingPrice = decimal.Parse(alis, new CultureInfo("en-GB"));
            var sellingPrice = decimal.Parse(satis, new CultureInfo("en-GB"));
            var rateDate = !string.IsNullOrEmpty(guncellenmeZamani)
                ? DateTimeOffset.Parse(guncellenmeZamani, new CultureInfo("tr-TR"))
                : queryDate;

            // Kod'a göre currency code ve name belirle (Harem'in standart isimlerini kullan)
            string currencyCode;
            string currencyName;

            switch (kod)
            {
                case "HH_T":
                    currencyCode = "XAU";
                    currencyName = "Altın"; // Harem standartı
                    break;
                case "AG_T":
                    currencyCode = "XAG";
                    currencyName = "Gümüş"; // Harem standartı
                    break;
                case "EUR":
                    currencyCode = "EUR";
                    currencyName = "Euro"; // Harem standartı
                    break;
                case "USD":
                    currencyCode = "USD";
                    currencyName = "Dolar"; // Harem standartı
                    break;
                default:
                    return null;
            }

            return new Rate
            {
                Source = "Altın Kaynak",
                CurrencyCode = currencyCode,
                CurrencyName = currencyName,
                BuyingPrice = buyingPrice,
                SellingPrice = sellingPrice,
                RateDate = rateDate,
                QueryDate = queryDate
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "{Kod} verisi parse edilemedi", kod);
            return null;
        }
    }
}

