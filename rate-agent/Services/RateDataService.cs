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

    public async Task SaveRateAsync(Rate rate)
    {
        try
        {
            EnsureQueryDate(rate);
            _context.Rates.Add(rate);
            await _context.SaveChangesAsync();

            _logger.LogDebug("Kur bilgisi kaydedildi: Source={Source}, Currency={CurrencyCode}, SellingPrice={SellingPrice}",
                rate.Source, rate.CurrencyCode, rate.SellingPrice);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Kur bilgisi kaydedilirken hata oluştu: Source={Source}, Currency={CurrencyCode}",
                rate.Source, rate.CurrencyCode);
            throw;
        }
    }

    public async Task SaveRatesAsync(IEnumerable<Rate> rates)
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
                _context.Rates.AddRange(ratesToSave);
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

    public async Task<List<Rate>> GetRecentRatesAsync(int count = 100)
    {
        return await _context.Rates
            .OrderByDescending(r => r.QueryDate)
            .Take(count)
            .ToListAsync();
    }

    public async Task<List<Rate>> GetRatesByCurrencyAsync(string currencyCode, int count = 100)
    {
        return await _context.Rates
            .Where(r => r.CurrencyCode == currencyCode)
            .OrderByDescending(r => r.RateDate)
            .Take(count)
            .ToListAsync();
    }

    public async Task<Rate?> GetLatestRateAsync(string source, string currencyCode)
    {
        return await _context.Rates
            .Where(r => r.Source == source && r.CurrencyCode == currencyCode)
            .OrderByDescending(r => r.QueryDate)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> IsRateChangedAsync(Rate rate)
    {
        var latestRate = await GetLatestRateAsync(rate.Source ?? string.Empty, rate.CurrencyCode);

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

    private async Task<List<Rate>> FilterChangedRatesAsync(List<Rate> rates)
    {
        var ratesToSave = new List<Rate>();

        foreach (var rate in rates)
        {
            if (await IsRateChangedAsync(rate))
            {
                ratesToSave.Add(rate);
            }
            else
            {
                _logger.LogDebug("Kur bilgisi değişmedi, kaydedilmedi: Source={Source}, Currency={CurrencyCode}",
                    rate.Source, rate.CurrencyCode);
            }
        }

        return ratesToSave;
    }

    private static bool HasPriceChanged(Rate latestRate, Rate newRate)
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

    private static void EnsureQueryDate(Rate rate)
    {
        if (rate.QueryDate == default)
        {
            rate.QueryDate = GetTurkeyTime();
        }
    }

    private static void EnsureQueryDates(List<Rate> rates, DateTimeOffset queryDate)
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

