using KuyumSmart.RateAgent.Data;
using KuyumSmart.RateAgent.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using SocketIOClient;
using SocketIOClient.Transport;
using System.Globalization;
using System.Runtime.InteropServices;

namespace KuyumSmart.RateAgent.Services;

public class RateWebSocketService
{
    private readonly ILogger<RateWebSocketService> _logger;
    private readonly IConfiguration _configuration;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private SocketIOClient.SocketIO? _client;
    private CancellationTokenSource? _cancellationTokenSource;

    // Son gelen kur değerlerini tutmak için buffer
    private readonly Dictionary<string, Rate> _latestRates = new();
    private readonly object _ratesLock = new();
    private Timer? _saveTimer;
    private bool _isFirstSave = true;

    public RateWebSocketService(
        ILogger<RateWebSocketService> logger,
        IConfiguration configuration,
        IServiceScopeFactory serviceScopeFactory)
    {
        _logger = logger;
        _configuration = configuration;
        _serviceScopeFactory = serviceScopeFactory;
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

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var websocketUrl = _configuration["WebSocket:Url"]
            ?? throw new InvalidOperationException("WebSocket:Url configuration bulunamadı!");

        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogInformation("SocketIO bağlantısı kuruluyor: {Url}", websocketUrl);

                var reconnectionAttempts = _configuration.GetValue<int>("WebSocket:ReconnectionAttempts", 5);
                var reconnectionDelay = _configuration.GetValue<int>("WebSocket:ReconnectionDelay", 2000);
                var reconnectionDelayMax = _configuration.GetValue<int>("WebSocket:ReconnectionDelayMax", 10000);
                var connectionTimeout = _configuration.GetValue<int>("WebSocket:ConnectionTimeout", 20);

                _client = new SocketIOClient.SocketIO(websocketUrl, new SocketIOOptions
                {
                    Transport = TransportProtocol.WebSocket,
                    Reconnection = true,
                    ReconnectionAttempts = reconnectionAttempts,
                    ReconnectionDelay = reconnectionDelay,
                    ReconnectionDelayMax = reconnectionDelayMax,
                    ConnectionTimeout = TimeSpan.FromSeconds(connectionTimeout)
                });

                // Event handler'ları ayarla
                _client.OnConnected += (sender, e) =>
                {
                    _logger.LogInformation("SocketIO bağlantısı başarıyla kuruldu");
                };

                _client.OnDisconnected += (sender, e) =>
                {
                    _logger.LogWarning("SocketIO bağlantısı kapatıldı: {Reason}", e);
                };

                _client.OnError += (sender, e) =>
                {
                    _logger.LogError("SocketIO hatası: {Error}", e);
                };

                // price_changed event'ini dinle
                _client.On("price_changed", response =>
                {
                    OnPriceChanged(response);
                });

                await _client.ConnectAsync();

                // Periyodik kayıt kontrolü başlat
                StartPeriodicSaveCheck(cancellationToken);

                // Bağlantı açık kaldığı sürece bekle
                while (_client.Connected && !cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(1000, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SocketIO bağlantı hatası. Yeniden deneniyor...");
            }

            // Bağlantı koptuysa, yeniden bağlanmadan önce bekle
            if (!cancellationToken.IsCancellationRequested)
            {
                var retryDelay = _configuration.GetValue<int>("WebSocket:RetryDelaySeconds", 5);
                _logger.LogInformation("{Delay} saniye sonra yeniden bağlanılacak...", retryDelay);
                await Task.Delay(TimeSpan.FromSeconds(retryDelay), cancellationToken);
            }
        }
    }

    private async void OnPriceChanged(SocketIOResponse response)
    {
        try
        {
            var jsonString = response.ToString();
            _logger.LogDebug("Ham veri alındı: {Json}", jsonString);

            // JSON'u parse et
            var responses = JsonConvert.DeserializeObject<PriceChangedResponse[]>(jsonString);

            if (responses == null || responses.Length == 0)
            {
                _logger.LogWarning("Boş veya geçersiz response alındı");
                return;
            }

            var priceData = responses[0].Data;
            if (priceData == null)
            {
                _logger.LogWarning("PriceData null");
                return;
            }

            var queryDate = GetTurkeyTime();
            var rates = new List<Rate>();

            // Para birimlerini işle
            TryAddRate(rates, priceData.Altin, "XAU", "Altın", queryDate);
            TryAddRate(rates, priceData.GumusTry, "XAG", "Gümüş", queryDate);
            TryAddRate(rates, priceData.UsdTry, "USD", "Dolar", queryDate);
            TryAddRate(rates, priceData.EurTry, "EUR", "Euro", queryDate);

            // İlk kayıt ise direkt kaydet, değilse buffer'a ekle
            if (_isFirstSave && rates.Count > 0)
            {
                using (var scope = _serviceScopeFactory.CreateScope())
                {
                    var rateDataService = scope.ServiceProvider.GetRequiredService<RateDataService>();
                    await rateDataService.SaveRatesAsync(rates);
                }
                _isFirstSave = false;
                _logger.LogInformation("İlk kur bilgileri kaydedildi - Source: Harem, Currencies: {Currencies}",
                    string.Join(", ", rates.Select(r => $"{r.CurrencyName}({r.CurrencyCode})")));
            }
            else if (rates.Count > 0)
            {
                // Buffer'a ekle (periyodik kontrol ile kaydedilecek)
                foreach (var rate in rates)
                {
                    UpdateRateBuffer(rate);
                }
                _logger.LogDebug("Kur bilgileri buffer'a eklendi, periyodik kontrol bekleniyor");
            }
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "JSON parse hatası");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fiyat değişikliği işlenirken hata oluştu");
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("SocketIO servisi durduruluyor...");

        _cancellationTokenSource?.Cancel();
        _saveTimer?.Dispose();

        // Son buffer'daki verileri kaydet
        await SaveBufferedRatesAsync();

        if (_client != null && _client.Connected)
        {
            try
            {
                await _client.DisconnectAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "SocketIO kapatılırken hata oluştu");
            }
        }

        _client?.Dispose();
        _cancellationTokenSource?.Dispose();
    }

    private void StartPeriodicSaveCheck(CancellationToken cancellationToken)
    {
        var saveInterval = _configuration.GetValue<int>("WebSocket:SaveIntervalSeconds", 10);

        _saveTimer = new Timer(_ =>
        {
            Task.Run(async () => await SaveBufferedRatesAsync(), cancellationToken);
        },
            null,
            TimeSpan.FromSeconds(saveInterval),
            TimeSpan.FromSeconds(saveInterval));

        _logger.LogInformation("Periyodik kayıt kontrolü başlatıldı: {Interval} saniye aralıklarla kontrol edilecek", saveInterval);
    }

    private void TryAddRate(List<Rate> rates, CurrencyData? currencyData, string currencyCode, string currencyName, DateTimeOffset queryDate)
    {
        if (currencyData == null ||
            string.IsNullOrEmpty(currencyData.Satis) ||
            string.IsNullOrEmpty(currencyData.Alis))
        {
            return;
        }

        try
        {
            var buyingPrice = decimal.Parse(currencyData.Alis, new CultureInfo("en-GB"));
            var sellingPrice = decimal.Parse(currencyData.Satis, new CultureInfo("en-GB"));
            var rateDate = !string.IsNullOrEmpty(currencyData.Tarih)
                ? DateTimeOffset.Parse(currencyData.Tarih, new CultureInfo("tr-TR"))
                : queryDate;

            var rate = new Rate
            {
                Source = "Harem",
                CurrencyCode = currencyCode,
                CurrencyName = currencyName,
                BuyingPrice = buyingPrice,
                SellingPrice = sellingPrice,
                RateDate = rateDate,
                QueryDate = queryDate
            };

            rates.Add(rate);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "{CurrencyName} verisi parse edilemedi: Alis={Alis}, Satis={Satis}",
                currencyName, currencyData.Alis, currencyData.Satis);
        }
    }

    private void UpdateRateBuffer(Rate rate)
    {
        lock (_ratesLock)
        {
            _latestRates[rate.CurrencyCode] = rate;
        }

        _logger.LogDebug("{CurrencyName} kur bilgisi buffer'a eklendi: Alış={BuyingPrice}, Satış={SellingPrice}",
            rate.CurrencyName, rate.BuyingPrice, rate.SellingPrice);
    }

    private async Task SaveBufferedRatesAsync()
    {
        List<Rate> ratesToCheck;

        lock (_ratesLock)
        {
            if (_latestRates.Count == 0)
            {
                return;
            }

            ratesToCheck = _latestRates.Values.ToList();
        }

        if (ratesToCheck.Count > 0)
        {
            using (var scope = _serviceScopeFactory.CreateScope())
            {
                var rateDataService = scope.ServiceProvider.GetRequiredService<RateDataService>();
                await rateDataService.SaveRatesAsync(ratesToCheck);
            }
            _logger.LogInformation("Periyodik kontrol: {Count} adet kur bilgisi kontrol edildi - Source: Harem, Currencies: {Currencies}",
                ratesToCheck.Count,
                string.Join(", ", ratesToCheck.Select(r => $"{r.CurrencyName}({r.CurrencyCode})")));
        }
    }

}

