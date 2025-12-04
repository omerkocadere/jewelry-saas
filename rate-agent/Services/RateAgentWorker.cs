using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.RateAgent.Services;

public class RateAgentWorker : BackgroundService
{
    private readonly ILogger<RateAgentWorker> _logger;
    private readonly RateWebSocketService _webSocketService;
    private readonly AltinKaynakService _altinKaynakService;

    public RateAgentWorker(
        ILogger<RateAgentWorker> logger,
        RateWebSocketService webSocketService,
        AltinKaynakService altinKaynakService)
    {
        _logger = logger;
        _webSocketService = webSocketService;
        _altinKaynakService = altinKaynakService;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Rate Agent Worker başlatıldı. {Time}", DateTimeOffset.Now);

        try
        {
            // Altın Kaynak periyodik sorgulama başlat
            _altinKaynakService.StartPeriodicPolling(stoppingToken);

            // Harem WebSocket bağlantısını başlat
            await _webSocketService.StartAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Rate Agent Worker çalışırken hata oluştu");
            throw;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Rate Agent Worker durduruluyor...");

        _altinKaynakService.Stop();
        await _webSocketService.StopAsync(cancellationToken);

        await base.StopAsync(cancellationToken);
    }
}

