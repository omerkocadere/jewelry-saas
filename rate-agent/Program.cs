using KuyumSmart.RateAgent.Services;
using KuyumSmart.RateAgent.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace KuyumSmart.RateAgent;

public class Program
{
    public static void Main(string[] args)
    {
        // Serilog ile logging yapılandırması
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", Serilog.Events.LogEventLevel.Fatal)
            .WriteTo.Console()
            .WriteTo.File("logs/rateagent-.log", rollingInterval: RollingInterval.Day)
            .CreateLogger();

        try
        {
            Log.Information("Rate Agent başlatılıyor...");
            CreateHostBuilder(args).Build().Run();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Rate Agent başlatılamadı!");
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    public static IHostBuilder CreateHostBuilder(string[] args) =>
        Host.CreateDefaultBuilder(args)
            .UseWindowsService() // Windows Service olarak çalışabilmesi için
            .UseSerilog()
            .ConfigureServices((hostContext, services) =>
            {
                var configuration = hostContext.Configuration;

                // Veritabanı bağlantısı (Mevcut tabloyu kullanıyoruz, migration oluşturmayacağız)
                services.AddDbContext<RateAgentDbContext>(options =>
                    options.UseSqlServer(
                        configuration.GetConnectionString("DefaultConnection")));

                // Servisler
                services.AddSingleton<RateWebSocketService>();
                services.AddScoped<RateDataService>();
                services.AddHttpClient(); // HttpClientFactory için
                services.AddSingleton<AltinKaynakService>();

                // Background Worker Service
                services.AddHostedService<RateAgentWorker>();
            });
}

