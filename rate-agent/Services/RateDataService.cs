using KuyumSmart.RateAgent.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Runtime.InteropServices;

namespace KuyumSmart.RateAgent.Services;

public class RateDataService
{
    private const decimal PriceTolerance = 0.0001m;

    private readonly RateAgentDbContext _context;
    private readonly ILogger<RateDataService> _logger;

    public RateDataService(
        RateAgentDbContext context,
        ILogger<RateDataService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task SaveRateAsync(ExchangeRate rate)
    {
        try
        {
            EnsureQueryDate(rate);
            _context.ExchangeRates.Add(rate);
            await _context.SaveChangesAsync();

            _logger.LogDebug("Kur bilgisi kaydedildi: Provider={Provider}, Currency={CurrencyCode}, SellingPrice={SellingPrice}",
                rate.Provider, rate.CurrencyCode, rate.SellingPrice);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Kur bilgisi kaydedilirken hata oluştu: Provider={Provider}, Currency={CurrencyCode}",
                rate.Provider, rate.CurrencyCode);
            throw;
        }
    }

    public async Task SaveRatesAsync(IEnumerable<ExchangeRate> rates)
    {
        try
        {
            var rateList = rates.ToList();
            if (rateList.Count == 0)
            {
                return;
            }

            var queryDate = GetTurkeyTime();
            EnsureQueryDates(rateList, queryDate);

            var ratesToSave = await FilterChangedRatesAsync(rateList);

            if (ratesToSave.Count > 0)
            {
                _context.ExchangeRates.AddRange(ratesToSave);
                await _context.SaveChangesAsync();

                _logger.LogInformation("{Saved} adet kur bilgisi kaydedildi (Toplam {Total} adet kontrol edildi)",
                    ratesToSave.Count, rateList.Count);
            }
            else
            {
                _logger.LogDebug("Tüm kur bilgileri aynı, hiçbiri kaydedilmedi");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Toplu kur bilgisi kaydedilirken hata oluştu");
            throw;
        }
    }

    public async Task<List<ExchangeRate>> GetRecentRatesAsync(int count = 100)
    {
        return await _context.ExchangeRates
            .OrderByDescending(r => r.QueryDate)
            .Take(count)
            .ToListAsync();
    }

    public async Task<List<ExchangeRate>> GetRatesByCurrencyAsync(string currencyCode, int count = 100)
    {
        return await _context.ExchangeRates
            .Where(r => r.CurrencyCode == currencyCode)
            .OrderByDescending(r => r.RateDate)
            .Take(count)
            .ToListAsync();
    }

    public async Task<ExchangeRate?> GetLatestRateAsync(Provider provider, string currencyCode)
    {
        return await _context.ExchangeRates
            .Where(r => r.Provider == provider && r.CurrencyCode == currencyCode)
            .OrderByDescending(r => r.QueryDate)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> IsRateChangedAsync(ExchangeRate rate)
    {
        var latestRate = await GetLatestRateAsync(rate.Provider, rate.CurrencyCode);

        // Eğer kayıt yoksa veya fiyatlar 0 ise (ilk kayıt), direkt kaydet
        if (latestRate == null)
        {
            return true;
        }

        // Eğer son kayıt 0 değerliyse (başlangıç kaydı), yeni değerleri kaydet
        if (latestRate.BuyingPrice == 0 && latestRate.SellingPrice == 0)
        {
            return true;
        }

        return HasPriceChanged(latestRate, rate);
    }

    private async Task<List<ExchangeRate>> FilterChangedRatesAsync(List<ExchangeRate> rates)
    {
        var ratesToSave = new List<ExchangeRate>();

        foreach (var rate in rates)
        {
            if (await IsRateChangedAsync(rate))
            {
                ratesToSave.Add(rate);
            }
            else
            {
                _logger.LogDebug("Kur bilgisi değişmedi, kaydedilmedi: Provider={Provider}, Currency={CurrencyCode}",
                    rate.Provider, rate.CurrencyCode);
            }
        }

        return ratesToSave;
    }

    private static bool HasPriceChanged(ExchangeRate latestRate, ExchangeRate newRate)
    {
        var buyingPriceChanged = Math.Abs(latestRate.BuyingPrice - newRate.BuyingPrice) > PriceTolerance;
        var sellingPriceChanged = Math.Abs(latestRate.SellingPrice - newRate.SellingPrice) > PriceTolerance;

        return buyingPriceChanged || sellingPriceChanged;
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

    private static void EnsureQueryDate(ExchangeRate rate)
    {
        if (rate.QueryDate == default)
        {
            rate.QueryDate = GetTurkeyTime();
        }
    }

    private static void EnsureQueryDates(List<ExchangeRate> rates, DateTimeOffset queryDate)
    {
        foreach (var rate in rates)
        {
            if (rate.QueryDate == default)
            {
                rate.QueryDate = queryDate;
            }
        }
    }
}

