using System.Text;
using System.Xml.Linq;
using RateAgent.Models;
using RateAgent.Services.Common;

namespace RateAgent.Services.Altinkaynak;

public sealed class AltinkaynakFetcher(
    ILogger<AltinkaynakFetcher> logger,
    AltinkaynakOptions options,
    IHttpClientFactory httpClientFactory
) : IAsyncDisposable
{
    private bool _disposed;

    public DateTimeOffset? LastDataReceived { get; private set; }

    public async Task<IReadOnlyList<RateData>> FetchRatesAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        try
        {
            using var httpClient = httpClientFactory.CreateClient("Altinkaynak");

            using var content = new StringContent(BuildSoapRequest(), Encoding.UTF8, "text/xml");
            content.Headers.Add("SOAPAction", options.SoapAction);

            var response = await httpClient.PostAsync(options.Url, content, cancellationToken);
            response.EnsureSuccessStatusCode();

            var xml = await response.Content.ReadAsStringAsync(cancellationToken);
            var rates = ParseResponse(xml);

            if (rates.Count > 0)
            {
                LastDataReceived = DateTimeOffset.Now;
            }

            return rates;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error fetching Altinkaynak rates");
            return [];
        }
    }

    private string BuildSoapRequest() =>
        $"""
            <?xml version="1.0" encoding="utf-8"?>
            <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/" xmlns:dat="{options.ServiceNamespace}">
                <soap:Header>
                    <dat:AuthHeader>
                    <dat:Username>{options.Username}</dat:Username>
                    <dat:Password>{options.Password}</dat:Password>
                    </dat:AuthHeader>
                </soap:Header>
                <soap:Body>
                    <dat:GetGold/>
                </soap:Body>
            </soap:Envelope>
            """;

    private List<RateData> ParseResponse(string xml)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            var resultElement = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "GetGoldResult");

            if (resultElement is null || string.IsNullOrWhiteSpace(resultElement.Value))
            {
                logger.LogWarning("Altinkaynak response missing or empty GetGoldResult");
                return [];
            }

            var dataDoc = XDocument.Parse(resultElement.Value);
            var rows = dataDoc.Root?.Elements() ?? [];

            var currencyMappings = new[]
            {
                (Code: "HH_T", Currency: CurrencyCode.XAU_TRY, Name: "XAU_TRY"), // Has Toptan (Gold wholesale)
                (Code: "AG_T", Currency: CurrencyCode.XAG_TRY, Name: "XAG_TRY"), // Gümüş Toptan (Silver wholesale)
            };

            var rates = new List<RateData>();
            foreach (var row in rows)
            {
                var kod = row.Element("Kod")?.Value;
                var mapping = currencyMappings.FirstOrDefault(m => m.Code == kod);

                if (mapping == default)
                    continue;

                var alis = row.Element("Alis")?.Value;
                var satis = row.Element("Satis")?.Value;
                var tarih = row.Element("GuncellenmeZamani")?.Value;

                if (TryParseRate(alis, satis, tarih, mapping.Currency, logger, out var rate))
                {
                    rates.Add(rate);
                    logger.LogInformation(
                        "Altinkaynak {Currency} - Buy: {Buy:F4}, Sell: {Sell:F4}",
                        mapping.Name,
                        rate.BuyingPrice,
                        rate.SellingPrice
                    );
                }
                else
                {
                    logger.LogWarning("Failed to parse {Currency} rate", mapping.Name);
                }
            }

            return rates;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error parsing Altinkaynak XML response");
            return [];
        }
    }

    private static bool TryParseRate(
        string? alis,
        string? satis,
        string? tarih,
        CurrencyCode currencyCode,
        ILogger<AltinkaynakFetcher> logger,
        out RateData rate
    )
    {
        rate = default!;

        if (!RateParsingHelpers.TryParseDecimal(alis, out var buyPrice))
            return false;

        if (!RateParsingHelpers.TryParseDecimal(satis, out var sellPrice))
            return false;

        if (!RateParsingHelpers.TryParseTurkishDate(tarih, out var rateDate))
        {
            logger.LogWarning(
                "Failed to parse date '{Date}' for {Currency}, using current time as fallback",
                tarih,
                currencyCode
            );
        }

        rate = RateParsingHelpers.CreateRateData(Provider.Altinkaynak, currencyCode, buyPrice, sellPrice, rateDate);

        return true;
    }

    public ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
        }
        return ValueTask.CompletedTask;
    }
}
