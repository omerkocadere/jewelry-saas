using System.Text.Json;
using System.Threading.Channels;
using RateAgent.Models;
using RateAgent.Services.Common;
using SocketIOClient;
using SocketIOClient.Transport;

namespace RateAgent.Services.Harem;

/// <summary>
/// Fetches exchange rates from Harem Altın via WebSocket.
/// Event-driven: rates are pushed when price changes.
/// </summary>
public sealed class HaremFetcher : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly ILogger<HaremFetcher> _logger;
    private readonly HaremOptions _options;
    private readonly Channel<RateData> _rateChannel;
    private SocketIOClient.SocketIO? _client;
    private bool _disposed;

    public HaremFetcher(ILogger<HaremFetcher> logger, HaremOptions options)
    {
        _logger = logger;
        _options = options;
        _rateChannel = Channel.CreateUnbounded<RateData>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = true }
        );
    }

    // Channel reader for consuming rate data.
    public ChannelReader<RateData> RateReader => _rateChannel.Reader;

    // Indicates whether the WebSocket is connected.
    public bool IsConnected => _client?.Connected ?? false;

    // Last successful data receive time.

    public DateTimeOffset? LastDataReceived { get; private set; }

    // Connects to Harem WebSocket and starts listening for price changes.
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _client = new SocketIOClient.SocketIO(
            _options.Url,
            new SocketIOOptions
            {
                Transport = TransportProtocol.WebSocket, // Default: Polling with fallback to WebSocket. Using WebSocket only for lower latency.
                Reconnection = true, // Default: true. Automatically reconnect on connection loss.
                ReconnectionAttempts = _options.MaxReconnectionAttempts, // Default: 5. Changed to configurable max (default 100) for production reliability.
                ReconnectionDelay = _options.ReconnectionDelayMs, // Default: 1000ms. Changed to 2000ms to reduce server load during reconnects.
                ReconnectionDelayMax = _options.MaxReconnectionDelayMs, // Default: 5000ms. Changed to 10000ms for exponential backoff ceiling.
                ConnectionTimeout = TimeSpan.FromSeconds(_options.ConnectionTimeoutSeconds), // Default: 20000ms (20s). Configurable timeout for initial connection.
            }
        );

        _client.OnConnected += (sender, e) =>
        {
            _logger.LogInformation("Harem WebSocket connected to {Url}", _options.Url);
        };

        _client.OnDisconnected += (sender, reason) =>
        {
            _logger.LogWarning("Harem WebSocket disconnected: {Reason}", reason);
        };

        _client.OnError += (sender, error) =>
        {
            _logger.LogError("Harem WebSocket error: {Error}", error);
        };

        _client.OnReconnectAttempt += (sender, attempt) =>
        {
            _logger.LogInformation("Harem WebSocket reconnection attempt {Attempt}", attempt);
        };

        _client.On("price_changed", response => OnPriceChanged(response));

        _logger.LogInformation("Connecting to Harem WebSocket at {Url}...", _options.Url);
        await _client.ConnectAsync(cancellationToken);
    }

    private void OnPriceChanged(SocketIOResponse response)
    {
        try
        {
            var jsonString = response.ToString();
            _logger.LogDebug("Received JSON from Harem: {Json}", jsonString);

            var responses = JsonSerializer.Deserialize<HaremPriceChangedResponse[]>(jsonString, JsonOptions);
            if (responses is null || responses.Length == 0)
            {
                _logger.LogWarning("Harem returned empty price data after deserialization");
                return;
            }

            var priceData = responses[0].Data;
            if (priceData is null)
            {
                _logger.LogWarning("Harem price data is null");
                return;
            }

            // Currency mapping: Property -> CurrencyCode
            var currencies = new[]
            {
                (Data: priceData.XAU_TRY, Code: CurrencyCode.XAU_TRY, Name: "XAU_TRY"),
                (Data: priceData.XAG_TRY, Code: CurrencyCode.XAG_TRY, Name: "XAG_TRY"),
                (Data: priceData.USD_TRY, Code: CurrencyCode.USD_TRY, Name: "USD_TRY"),
                (Data: priceData.EUR_TRY, Code: CurrencyCode.EUR_TRY, Name: "EUR_TRY"),
            };

            foreach (var currency in currencies)
            {
                if (currency.Data is null)
                    continue;

                if (TryParseRate(currency.Data, Provider.Harem, currency.Code, out var rate))
                {
                    _rateChannel.Writer.TryWrite(rate);
                    _logger.LogInformation(
                        "Harem {Currency} - Buy: {Buy:F4}, Sell: {Sell:F4}",
                        currency.Name,
                        rate.BuyingPrice,
                        rate.SellingPrice
                    );
                }
                else
                {
                    _logger.LogWarning("Failed to parse {Currency} rate", currency.Name);
                }
            }

            LastDataReceived = DateTimeOffset.Now;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing Harem price data");
        }
    }

    private bool TryParseRate(HaremCurrencyData currency, Provider provider, CurrencyCode code, out RateData rate)
    {
        rate = default!;

        if (!RateParsingHelpers.TryParseDecimal(currency.BuyingPrice, out var buyPrice))
            return false;

        if (!RateParsingHelpers.TryParseDecimal(currency.SellingPrice, out var sellPrice))
            return false;

        if (!RateParsingHelpers.TryParseTurkishDate(currency.Date, out var rateDate))
        {
            _logger.LogWarning(
                "Failed to parse date '{Date}' for {Currency}, using current time as fallback",
                currency.Date,
                code
            );
        }

        rate = RateParsingHelpers.CreateRateData(provider, code, buyPrice, sellPrice, rateDate);

        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;

        _rateChannel.Writer.Complete();

        if (_client is not null)
        {
            try
            {
                if (_client.Connected)
                {
                    await _client.DisconnectAsync();
                }
                _client.Dispose();
            }
            catch
            {
                // SocketIO client may throw during disposal on shutdown - safe to ignore
            }
        }
    }
}
