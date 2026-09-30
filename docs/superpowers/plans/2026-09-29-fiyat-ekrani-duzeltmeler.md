# Fiyat ekranı — Faz 1 düzeltmeleri: uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Yeni kur TV'de job yazdıktan en geç ~1 sn sonra görünsün; veritabanı yükü mağaza/TV sayısından
bağımsız kalsın; eşleştirme ve TV ekranındaki bulgular kapansın — kasanın davranışı değişmeden.

**Architecture:** Tek bir `RateFeedWatcher` 1 sn'de bir `MAX(Id)` okur ve `RateFeed` sürümünü ilerletir. Kur
kopyası, marjlar ve fiyat tablosu önbellekleri silinmez; anahtarlarına sürüm girer (kur sürümü, kopya damgası,
marj sürümü). TV akışı 3 sn'lik tur yerine `RateFeed` değişimini ya da 5 sn'lik yedeği bekler.

**Tech Stack:** .NET 10 / C# 14 (Minimal API, MediatR, EF Core, HybridCache, xUnit, Testcontainers,
FakeTimeProvider) · Angular 22 zoneless (signals, Signal Forms, Transloco, Vitest) · Orval.

**Spec:** `docs/superpowers/specs/2026-09-29-fiyat-ekrani-duzeltmeler-design.md`

## Global Constraints

- Çalışma ağacı: `C:\Users\zorka\Desktop\Store\Codes\Noktacode\KuyumSmart\KuyumSmart-Saas\.claude\worktrees\feat-tv-price-display`, dal `feat/tv-price-display`.
- `src/angular/src/app/core/api/` elle düzenlenmez; backend sözleşmesi değişince iki terminalle yeniden üretilir (Terminal 1 `cd src/backend/Api && dotnet run`, "Now listening" görünce Terminal 2 `cd src/angular && npm run api`).
- Backend her zaman launch profile ile başlar (`dotnet run`); **asla** `--no-launch-profile` — Production'ı prod DB'ye karşı açar. Yerel çalışma KuyumSmartTest'e yazar.
- Commit mesajları İngilizce, sonu: `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Worktree'de çıplak `git stash` yok.
- Ürün metninde "mağaza", asla "dükkân".
- Ön yüz metinleri üç dosyada birden: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json` (düz, noktalı anahtarlar).
- Docker Desktop açık olmalı: `[RequiresDockerFact]` testleri Docker yokken atlanır; **atlanan test geçmiş sayılmaz** — görevin test komutu çıktısında "Skipped" sayısı 0 olmalı ya da atlananlar açıkça raporlanmalı.
- Kasa davranışı değişmez: 20 dk'lık `MaxRateAgeMinutes`, `QueryDate`, fiyat hesabı.
- Türkiye saati sabit +03:00 (yaz saati yok); backend'deki `GetShopToday` "Europe/Istanbul" kullanıyor.
- Tek sunucu varsayımı: sürümler süreç belleğinde.
- Doğrulama çıtası: `dotnet build src/backend/Api` hatasız, `dotnet test src/backend/Tests` yeşil, `cd src/angular; npm run lint` yeni uyarı yok, `npm run build` başarılı, `npx ng test --watch=false` yeşil.

## Review Focus

- **Veritabanı dakikalarca erişilemez, sonra geri gelir:** gözcü hatayı bir kez Warning ile yazar, döngüyü bırakmaz, geri gelince sürümü tek seferde ilerletir. → Görev 2'deki test.
- **Aynı mağazanın çok TV'si aynı sinyalde aynı anda uyanır:** fiyat tablosu tek kez hesaplanmalı (HybridCache birleştirmesi). → Görev 5'teki gerçek HybridCache ile eşzamanlılık testi.
- **Türkiye gece yarısı ≠ UTC gece yarısı:** has fiyatı önbelleği ve TV'nin "ne zamandan beri" metni Türkiye gününe göre dönmeli (UTC 21:00 = TR 00:00). → Görev 4 ve Görev 11'deki testler.
- **Açık bir TV hattı, gece yarısı aboneliği düşen mağazada:** sinyal gelmese de 5 sn'lik yedek `screen-closed` yollamalı. → Görev 6'daki test.
- **Uygulama yeniden başlar, `RateFeed.Version` 0'dan başlar:** kur kopyası sürüm 0 anahtarıyla çalışmalı; ilk okuma sürümü bir kez sıçratır, zararsız. → Görev 3'teki test.

---

## Dosya haritası

| Dosya | Sorumluluk |
| --- | --- |
| `src/backend/Application/Common/Interfaces/Services/IRateFeed.cs` (yeni) | Kur beslemesinin sürümü ve değişim bekleme sözleşmesi |
| `src/backend/Infrastructure/Services/ExchangeRates/RateFeed.cs` (yeni) | Singleton: sürüm + `TaskCompletionSource` ile uyandırma |
| `src/backend/Infrastructure/Services/ExchangeRates/RateFeedWatcher.cs` (yeni) | 1 sn'de bir `MAX(Id)` okuyan `BackgroundService` |
| `src/backend/Infrastructure/Services/ExchangeRates/RateStore.cs` | `RateSnapshot` kaydı (damga + oranlar) |
| `src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateService.cs` | Kopya anahtarı sürümlü, damgayı verir |
| `src/backend/Application/Common/Interfaces/Services/IExchangeRateService.cs` | `GetSnapshotStampAsync` |
| `src/backend/Application/Valuables/Common/TenantRatesVersion.cs` (yeni) | Singleton: kiracı başına marj sürümü |
| `src/backend/Application/Valuables/Common/TenantRateSheet.cs` | Beş tabloyu kiracı+gün+sürüm anahtarıyla önbellekten okur |
| `src/backend/Application/ValuationSettings/SaveSettings/SaveValuationSettingsCommand.cs` | Kayıttan sonra marj sürümünü ilerletir |
| `src/backend/Application/PriceScreens/Common/PriceScreenQuotes.cs` | Tablo anahtarı = kopya damgası + marj sürümü |
| `src/backend/Api/Common/PriceScreenStream.cs` | Sinyal ya da 5 sn bekleyen döngü |
| `src/backend/Application/PriceScreens/Common/PriceScreenPresence.cs` | 1 dk / 2 dk |
| `src/backend/Infrastructure/Services/PriceScreens/PriceScreenPairings.cs` | 1 dk'lık tekrar toplama, güvenli `TryRemove` |
| `src/backend/Api/Common/RateLimit*.cs`, `Api/Extensions/RateLimitingExtensions.cs`, `Api/appsettings.json` | `PriceScreenCode`, `PriceScreenClaim` politikaları |
| `src/backend/Api/Endpoints/PriceScreens.cs` | Politikaların yerleri, akış OpenAPI dışı, `IRateFeed` |
| `src/backend/Application/PriceScreens/GetScreen/PriceScreenBoard.cs` | TL dışı ekranda nakit satırı yok |
| `src/backend/Infrastructure/Authentication/PriceScreenAuthentication.cs` | `store_id` kalkar |
| `src/backend/Application/ExchangeRates/GetCashRate/*` (yeni), `Api/Endpoints/ExchangeRates.cs` | `GET /api/ExchangeRates/cash-rate` |
| `src/angular/src/app/features/price-screens/tv/*`, `price-screen-rows.ts` | Türkiye saati, ▲/▼, susma, duraklatma metni |
| `src/angular/src/app/features/admin/valuation-settings/*` | Döviz önizlemesi, yorum düzeltmesi |
| `src/angular/src/app/features/price-screens/admin/price-screen-list.html` | Boş durum listenin dışında |
| Dokümanlar | Görev 13 |

---

### Görev 1: `RateFeed` — sürüm ve uyandırma

**Files:**
- Create: `src/backend/Application/Common/Interfaces/Services/IRateFeed.cs`
- Create: `src/backend/Infrastructure/Services/ExchangeRates/RateFeed.cs`
- Modify: `src/backend/Infrastructure/DependencyInjection.cs` (hosted service kayıtlarının yanına)
- Test: `src/backend/Tests/ExchangeRates/RateFeedTests.cs`

**Interfaces:**
- Produces: `IRateFeed { long Version { get; } Task ChangedAsync(CancellationToken cancellationToken); }`; `RateFeed : IRateFeed { bool Advance(long newestId); }` (singleton; hem `RateFeed` hem `IRateFeed` olarak aynı örnek).

- [ ] **Step 1: Failing testleri yaz**

```csharp
using KuyumSmart.Infrastructure.Services.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>The feed's version is the newest row this process has seen; a newer one wakes whoever waits.</summary>
public class RateFeedTests
{
    [Fact]
    public async Task ANewerRow_MovesTheVersion_AndWakesTheWaiter()
    {
        var feed = new RateFeed();
        var changed = feed.ChangedAsync(CancellationToken.None);

        Assert.True(feed.Advance(42));

        await changed.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(42, feed.Version);
    }

    [Fact]
    public void TheSameOrAnOlderRow_ChangesNothing()
    {
        var feed = new RateFeed();
        feed.Advance(42);
        var changed = feed.ChangedAsync(CancellationToken.None);

        Assert.False(feed.Advance(42));
        Assert.False(feed.Advance(41));

        Assert.False(changed.IsCompleted);
        Assert.Equal(42, feed.Version);
    }

    [Fact]
    public async Task AWaiterWhoCameAfterAChange_WaitsForTheNextOne()
    {
        var feed = new RateFeed();
        feed.Advance(1);

        var changed = feed.ChangedAsync(CancellationToken.None);
        Assert.False(changed.IsCompleted);

        feed.Advance(2);
        await changed.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task AWaiterWhoLeaves_IsReleased()
    {
        var feed = new RateFeed();
        using var leave = new CancellationTokenSource();
        var changed = feed.ChangedAsync(leave.Token);

        await leave.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => changed);
    }
}
```

- [ ] **Step 2: Kırmızıyı gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~RateFeedTests"`
Expected: derleme hatası — `RateFeed` bulunamadı.

- [ ] **Step 3: Arayüzü ve sınıfı yaz**

`IRateFeed.cs`:

```csharp
namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>The rate table's newest row as this process last saw it, and a way to wait for a newer one.</summary>
/// <remarks>
/// Held in this process's memory, like the pairing codes and the SSE buses: a second server keeps its own.
/// </remarks>
public interface IRateFeed
{
    /// <summary>The largest <c>ExchangeRates.Id</c> seen so far; 0 before the first read.</summary>
    long Version { get; }

    /// <summary>Completes the next time <see cref="Version"/> moves forward.</summary>
    Task ChangedAsync(CancellationToken cancellationToken);
}
```

`RateFeed.cs`:

```csharp
using KuyumSmart.Application.Common.Interfaces.Services;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>The feed's version, moved only by <see cref="RateFeedWatcher"/>.</summary>
/// <remarks>
/// A waiter holds the current signal; an advance completes it and hands out a fresh one. So a waiter who
/// asks <i>before</i> starting its work cannot miss a change that lands while it works.
/// </remarks>
internal sealed class RateFeed : IRateFeed
{
    private readonly Lock _gate = new();
    private long _version;
    private TaskCompletionSource _changed = NewSignal();

    public long Version => Interlocked.Read(ref _version);

    public Task ChangedAsync(CancellationToken cancellationToken)
    {
        Task changed;
        lock (_gate)
            changed = _changed.Task;

        return changed.WaitAsync(cancellationToken);
    }

    /// <returns>Whether the version moved — only a larger id moves it.</returns>
    public bool Advance(long newestId)
    {
        TaskCompletionSource released;

        lock (_gate)
        {
            if (newestId <= _version)
                return false;

            Interlocked.Exchange(ref _version, newestId);
            released = _changed;
            _changed = NewSignal();
        }

        released.TrySetResult();
        return true;
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
```

`DependencyInjection.cs` (Infrastructure), `PriceScreenPairings` satırının altına:

```csharp
        // The rate feed's version: one per process, moved by the watcher, read by the rate snapshot's key
        // and awaited by every open price-screen stream.
        services.AddSingleton<RateFeed>();
        services.AddSingleton<IRateFeed>(provider => provider.GetRequiredService<RateFeed>());
```

- [ ] **Step 4: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~RateFeedTests"`
Expected: 4 passed.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/Common/Interfaces/Services/IRateFeed.cs src/backend/Infrastructure/Services/ExchangeRates/RateFeed.cs src/backend/Infrastructure/DependencyInjection.cs src/backend/Tests/ExchangeRates/RateFeedTests.cs
git commit -m "feat(rates): a feed version that wakes whoever waits for a newer rate row"
```

---

### Görev 2: `RateFeedWatcher` — 1 sn'de bir `MAX(Id)`

**Files:**
- Create: `src/backend/Infrastructure/Services/ExchangeRates/RateFeedWatcher.cs`
- Modify: `src/backend/Infrastructure/DependencyInjection.cs` (`AddHostedService<DevExchangeRateFeedService>()` yanına)
- Test: `src/backend/Tests/ExchangeRates/RateFeedWatcherTests.cs`

**Interfaces:**
- Consumes: `RateFeed.Advance(long)` (Görev 1).
- Produces: `RateFeedWatcher : BackgroundService`, `internal static readonly TimeSpan Every = 1 s`.

- [ ] **Step 1: Failing testleri yaz**

```csharp
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>The watcher turns a new row in the table into a new feed version within a second.</summary>
[Collection(SqlServerCollection.Name)]
public class RateFeedWatcherTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Start = new(2026, 9, 29, 9, 0, 0, TimeSpan.Zero);

    [RequiresDockerFact]
    public async Task ARowWrittenByTheJob_MovesTheFeedWithinASecond()
    {
        var db = fixture.CreateContext();
        await db.ExchangeRates.ExecuteDeleteAsync();
        await AddRowAsync(db);

        var (watcher, feed, time) = Build(() => fixture.CreateContext());
        await watcher.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => feed.Version > 0);
        var first = feed.Version;

        var changed = feed.ChangedAsync(CancellationToken.None);
        var newest = await AddRowAsync(db);
        time.Advance(RateFeedWatcher.Every);

        await changed.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(newest, feed.Version);
        Assert.True(feed.Version > first);
        await watcher.StopAsync(CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task AfterTheDatabaseComesBack_ItCarriesOn()
    {
        var db = fixture.CreateContext();
        await db.ExchangeRates.ExecuteDeleteAsync();
        var newest = await AddRowAsync(db);

        var down = true;
        var (watcher, feed, time) = Build(() =>
            down ? throw new InvalidOperationException("the database is unreachable") : fixture.CreateContext()
        );
        await watcher.StartAsync(CancellationToken.None);

        for (var i = 0; i < 5; i++)
            time.Advance(RateFeedWatcher.Every);
        await Task.Delay(50);
        Assert.Equal(0, feed.Version);

        down = false;
        time.Advance(RateFeedWatcher.Every);
        await WaitUntilAsync(() => feed.Version == newest);
        await watcher.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task OnShutdown_ItStops()
    {
        var (watcher, _, _) = Build(() => throw new InvalidOperationException("no database in this test"));
        await watcher.StartAsync(CancellationToken.None);

        var stopped = watcher.StopAsync(CancellationToken.None);

        await stopped.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private static (RateFeedWatcher Watcher, RateFeed Feed, FakeTimeProvider Time) Build(
        Func<IApplicationDbContext> context
    )
    {
        var feed = new RateFeed();
        var time = new FakeTimeProvider(Start);
        var scopes = new ServiceCollection()
            .AddScoped(_ => context())
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        return (new RateFeedWatcher(scopes, feed, time, NullLogger<RateFeedWatcher>.Instance), feed, time);
    }

    private static async Task<long> AddRowAsync(IApplicationDbContext db)
    {
        var row = new ExchangeRate
        {
            Provider = Provider.Harem,
            CurrencyCode = CurrencyCode.HAS_ALTIN,
            BuyingPrice = 6_700m,
            SellingPrice = 6_730m,
            QueryDate = Start,
            RateDate = Start,
        };
        db.ExchangeRates.Add(row);
        await db.SaveChangesAsync(CancellationToken.None);
        return row.Id;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);

        Assert.True(condition());
    }
}
```

`fixture.CreateContext()` bir `ApplicationDbContext` döndürüyor; `IApplicationDbContext` olarak kaydetmek için `AddScoped(_ => context())` yeterli. `IApplicationDbContext.SaveChangesAsync(CancellationToken)` imzası farklıysa (`db.SaveChangesAsync()`) test derlemesinde düzelt.

- [ ] **Step 2: Kırmızıyı gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~RateFeedWatcherTests"`
Expected: derleme hatası — `RateFeedWatcher` yok. Docker kapalıysa iki test "Skipped" görünür: **Docker'ı aç ve tekrar çalıştır**, üçü de kırmızı olmalı.

- [ ] **Step 3: Gözcüyü yaz**

```csharp
using KuyumSmart.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Reads the newest <c>ExchangeRates.Id</c> every second and moves <see cref="RateFeed"/> when it grows.
/// </summary>
/// <remarks>
/// <para><b>Why a poll.</b> An outside job writes the table and tells nobody. The newest id is the cheapest
/// question the database can answer — the end of the clustered key, one row — and a price change always
/// arrives as a new row (EXCHANGE-RATE-CONTRACT.md), so a larger id is the change.</para>
///
/// <para><b>A read that fails is tried again next second.</b> The first failure of a run is a warning, the
/// rest debug. While it fails nothing moves, and every cache falls back to its own short lifetime —
/// which is how the system ran before there was a watcher.</para>
/// </remarks>
internal sealed partial class RateFeedWatcher(
    IServiceScopeFactory scopes,
    RateFeed feed,
    TimeProvider time,
    ILogger<RateFeedWatcher> logger
) : BackgroundService
{
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, time);
        var failing = false;

        try
        {
            do
            {
                try
                {
                    if (await NewestIdAsync(stoppingToken) is { } newest)
                        feed.Advance(newest);

                    failing = false;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (failing)
                        LogReadFailedAgain(logger, ex);
                    else
                        LogReadFailed(logger, ex);

                    failing = true;
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    private async Task<long?> NewestIdAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        return await db.ExchangeRates.MaxAsync(rate => (long?)rate.Id, cancellationToken);
    }

    [LoggerMessage(LogLevel.Warning, "Rate feed watcher could not read the newest rate; it tries again every second")]
    private static partial void LogReadFailed(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Rate feed watcher could not read the newest rate again")]
    private static partial void LogReadFailedAgain(ILogger logger, Exception exception);
}
```

`DependencyInjection.cs`:

```csharp
        // One poll of the rate table's newest id per second, for the whole process — see the type.
        services.AddHostedService<RateFeedWatcher>();
```

- [ ] **Step 4: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~RateFeedWatcherTests"`
Expected: 3 passed, 0 skipped.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Infrastructure/Services/ExchangeRates/RateFeedWatcher.cs src/backend/Infrastructure/DependencyInjection.cs src/backend/Tests/ExchangeRates/RateFeedWatcherTests.cs
git commit -m "feat(rates): watch the rate table's newest id every second"
```

---

### Görev 3: Kur kopyası — sürümlü anahtar ve damga

**Files:**
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/RateStore.cs` (kayıt ekle)
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateService.cs:33-41, 271-298`
- Modify: `src/backend/Application/Common/Interfaces/Services/IExchangeRateService.cs`
- Modify: `src/backend/Tests/TestSupport/StubExchangeRateService.cs`
- Modify: `src/backend/Tests/ExchangeRates/ExchangeRateServiceTests.cs` (`BuildAsync` + yeni testler)

**Interfaces:**
- Consumes: `IRateFeed.Version` (Görev 1).
- Produces: `Task<long> IExchangeRateService.GetSnapshotStampAsync(CancellationToken cancellationToken = default)` — bu isteğin fiyatladığı kopyanın damgası; her yeni yükleme farklı damga.

- [ ] **Step 1: Failing testleri yaz** (`ExchangeRateServiceTests` içine)

`BuildAsync`'i paylaşımlı bir önbellek ve besleme alacak şekilde genişlet:

```csharp
    private async Task<ExchangeRateService> BuildAsync(
        IEnumerable<ExchangeRate> rows,
        HybridCache? cache = null,
        RateFeed? feed = null
    )
    {
        var db = fixture.CreateContext();
        await db.ExchangeRates.ExecuteDeleteAsync();
        db.ExchangeRates.AddRange(rows);
        await db.SaveChangesAsync();

        return Service(db, cache ?? CreateHybridCache(), feed ?? new RateFeed());
    }

    private static ExchangeRateService Service(ApplicationDbContext db, HybridCache cache, RateFeed feed)
    {
        var store = new RateStore(db, new FixedTimeProvider(Now));
        var options = new FixedOptionsSnapshot<ExchangeRateOptions>(new ExchangeRateOptions());
        return new ExchangeRateService(new OneStoreScopeFactory(store), db, options, cache, feed);
    }
```


```csharp
    /// <summary>A new row reaches the next request at once — not when the copy's lifetime runs out.</summary>
    [RequiresDockerFact]
    public async Task ANewRow_ReachesTheNextRequest_OnceTheFeedMoves()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var first = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], cache, feed);
        Assert.Equal(6_700m, (await first.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price);

        var db = fixture.CreateContext();
        var newer = Row(CurrencyCode.HAS_ALTIN, 6_710m, Now.AddSeconds(-1));
        db.ExchangeRates.Add(newer);
        await db.SaveChangesAsync();

        var stillCopied = Service(fixture.CreateContext(), cache, feed);
        Assert.Equal(6_700m, (await stillCopied.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price);

        feed.Advance(newer.Id);

        var next = Service(fixture.CreateContext(), cache, feed);
        Assert.Equal(6_710m, (await next.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price);
    }

    /// <summary>One request prices from one copy; a new copy carries a new stamp.</summary>
    [RequiresDockerFact]
    public async Task TheStamp_IsTheCopys_AndMovesWithIt()
    {
        var cache = CreateHybridCache();
        var feed = new RateFeed();
        var service = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))], cache, feed);

        var stamp = await service.GetSnapshotStampAsync();
        Assert.Equal(stamp, await service.GetSnapshotStampAsync());
        Assert.Equal(stamp, await Service(fixture.CreateContext(), cache, feed).GetSnapshotStampAsync());

        feed.Advance(long.MaxValue - 1);

        Assert.NotEqual(stamp, await Service(fixture.CreateContext(), cache, feed).GetSnapshotStampAsync());
    }

    /// <summary>Before the watcher's first read the version is 0, and pricing still works.</summary>
    [RequiresDockerFact]
    public async Task BeforeTheWatchersFirstRead_PricesStillCome()
    {
        var service = await BuildAsync([Row(CurrencyCode.HAS_ALTIN, 6_700m, Now.AddSeconds(-2))]);

        Assert.Equal(6_700m, (await service.GetMetalGramRateAsync(SettlementUnit.PureGoldGram, DisplayCurrency.TRY))!.Price);
    }
```

- [ ] **Step 2: Kırmızıyı gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~ExchangeRateServiceTests"`
Expected: derleme hatası (`ExchangeRateService` 5 parametre almıyor, `GetSnapshotStampAsync` yok).

- [ ] **Step 3: Uygula**

`RateStore.cs`, `StoredRate` kaydının altına:

```csharp
/// <summary>One load of the rate table, and the stamp that tells it from every other load.</summary>
/// <param name="Stamp">Rises with every load in this process — what a price board keys itself on.</param>
public sealed record RateSnapshot(long Stamp, Dictionary<string, StoredRate> Rates);
```

`IExchangeRateService.cs` sonuna:

```csharp
    /// <summary>
    /// The stamp of the rate copy this request prices from — a different number for every copy the process
    /// loads. A cache of anything priced from the rates keys on it, so it cannot outlive the copy it came from.
    /// </summary>
    Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default);
```

`ExchangeRateService.cs`:

- Birincil kurucuya `IRateFeed feed` ekle (son parametre).
- Alanlar:

```csharp
    private const string SnapshotCacheKey = "exchange-rate-snapshot";

    // Rises with every load, process-wide: the stamp a copy carries.
    private static long s_loads;

    // Memoised for the lifetime of the request.
    private FrozenDictionary<string, StoredRate>? _snapshot;
    private long _stamp;
```

- `LoadAsync`:

```csharp
    private async Task<FrozenDictionary<string, StoredRate>> LoadAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is not null)
            return _snapshot;

        var settings = Options;

        // The key carries the feed's version: a new row makes a new key, so no load that began before the
        // row can be taken for the copy that includes it — the one a deletion could not rule out.
        var loaded = await hybridCache.GetOrCreateAsync(
            $"{SnapshotCacheKey}:{feed.Version}",
            (Scopes: scopeFactory, settings.MaxRateAgeMinutes, settings.SnapshotRowsPerPair),
            static async (state, ct) =>
            {
                await using var scope = state.Scopes.CreateAsyncScope();

                var rates = await scope
                    .ServiceProvider.GetRequiredService<RateStore>()
                    .LoadAsync(state.MaxRateAgeMinutes, state.SnapshotRowsPerPair, ct);

                return new RateSnapshot(Interlocked.Increment(ref s_loads), rates);
            },
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromSeconds(settings.SnapshotCacheTtlSeconds) },
            cancellationToken: cancellationToken
        );

        _stamp = loaded.Stamp;
        return _snapshot = loaded.Rates.ToFrozenDictionary();
    }

    public async Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default)
    {
        await LoadAsync(cancellationToken);
        return _stamp;
    }
```

- Sınıf açıklamasına bir paragraf: "**The copy's key carries the feed's version** (`RateFeedWatcher`): a new row reaches the next request within a second; the TTL stays as the fallback when the watcher is not running."

`StubExchangeRateService.cs`:

```csharp
    /// <summary>The copy a test prices from; move it to make a price board recompute.</summary>
    public long Stamp { get; set; } = 1;

    public Task<long> GetSnapshotStampAsync(CancellationToken cancellationToken = default) => Task.FromResult(Stamp);
```

- [ ] **Step 4: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~ExchangeRate"`
Expected: hepsi geçer, 0 skipped.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Infrastructure/Services/ExchangeRates/RateStore.cs src/backend/Infrastructure/Services/ExchangeRates/ExchangeRateService.cs src/backend/Application/Common/Interfaces/Services/IExchangeRateService.cs src/backend/Tests/TestSupport/StubExchangeRateService.cs src/backend/Tests/ExchangeRates/ExchangeRateServiceTests.cs
git commit -m "feat(rates): the rate copy keys on the feed version and carries a stamp"
```

---

### Görev 4: Marj önbelleği — `TenantRatesVersion` ve `TenantRateSheet`

**Files:**
- Create: `src/backend/Application/Valuables/Common/TenantRatesVersion.cs`
- Modify: `src/backend/Application/Valuables/Common/TenantRateSheet.cs`
- Modify: `src/backend/Application/ValuationSettings/SaveSettings/SaveValuationSettingsCommand.cs:54-73`
- Modify: `src/backend/Application/DependencyInjection.cs:50-53`
- Create: `src/backend/Tests/TestSupport/RateSheets.cs`
- Modify: `new TenantRateSheet(` geçen 14 test yeri (9 dosya): `AssetsQueryTests`, `CompleteSaleMixedKindsTests`, `CompleteSaleTransactionTests`, `CashValuationTests`, `CounterRateTests`, `CurrencyRateSettingsTests`, `ShopBoardSettingsTests`, `TenantRateSheetTests`, `ValuerTests`; ve `new SaveValuationSettingsCommandHandler(` geçen yerler.
- Test: `src/backend/Tests/Valuables/TenantRateCacheTests.cs`

**Interfaces:**
- Produces: `TenantRatesVersion { long For(int tenantId); void Advance(int tenantId); }` (singleton, public sealed);
  `TenantRateSheet(IApplicationDbContext, ICurrentUser, TimeProvider, ICacheService, TenantRatesVersion)`;
  `internal static readonly TimeSpan TenantRateSheet.Lifetime = 1 h`;
  `RateSheets.Fresh(IApplicationDbContext db, ICurrentUser user, TimeProvider? time = null, ICacheService? cache = null, TenantRatesVersion? versions = null)` (TestSupport).

- [ ] **Step 1: Test desteğini ve failing testleri yaz**

`TestSupport/RateSheets.cs`:

```csharp
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A rate sheet as one request sees it: its own cache unless a test shares one on purpose.</summary>
internal static class RateSheets
{
    public static TenantRateSheet Fresh(
        IApplicationDbContext db,
        ICurrentUser user,
        TimeProvider? time = null,
        ICacheService? cache = null,
        TenantRatesVersion? versions = null
    ) => new(db, user, time ?? TimeProvider.System, cache ?? new RecordingCache(), versions ?? new TenantRatesVersion());
}
```

`ICurrentUser`'ın namespace'i farklıysa `TenantRateSheetTests`'teki `using`'i kopyala.

`Valuables/TenantRateCacheTests.cs`:

```csharp
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Application.ValuationSettings.SaveSettings;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// A shop's margins are read once and kept until they change — and a change is seen by the very next
/// request, the counter's included.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TenantRateCacheTests(SqlServerFixture fixture)
{
    private const int Us = 41;
    private const int Them = 42;

    [RequiresDockerFact]
    public async Task TheNextRequest_ReadsTheMarginsFromTheCache_NotTheDatabase()
    {
        await SeedAsync(Us, sellMargin: 0.30m);
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();

        Assert.Equal(0.30m, await SellMarginAsync(Us, cache, versions));

        await DeleteMarginsAsync(Us);

        Assert.Equal(0.30m, await SellMarginAsync(Us, cache, versions));
    }

    [RequiresDockerFact]
    public async Task ASave_IsSeenByTheNextRequest()
    {
        await SeedAsync(Us, sellMargin: 0.30m);
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();
        Assert.Equal(0.30m, await SellMarginAsync(Us, cache, versions));

        var handler = new SaveValuationSettingsCommandHandler(
            fixture.CreateContext(FakeCurrentUser.OnTenant(Us)),
            FakeCurrentUser.OnTenant(Us),
            TimeProvider.System,
            versions
        );
        var saved = await handler.Handle(WithCurrencySellMargin(0.50m), CancellationToken.None);
        Assert.True(saved.IsSuccess);

        Assert.Equal(0.50m, await SellMarginAsync(Us, cache, versions));
    }

    [RequiresDockerFact]
    public async Task EachShop_SeesOnlyItsOwn_FromTheSameCache()
    {
        await SeedAsync(Us, sellMargin: 0.30m);
        await SeedAsync(Them, sellMargin: 0.90m);
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();

        Assert.Equal(0.30m, await SellMarginAsync(Us, cache, versions));
        Assert.Equal(0.90m, await SellMarginAsync(Them, cache, versions));
    }

    /// <summary>Midnight in Istanbul is 21:00 UTC: today's has fiyatı stops there, not three hours later.</summary>
    [RequiresDockerFact]
    public async Task TodaysHasFiyati_EndsAtMidnightInTheShop()
    {
        var beforeMidnight = new ManualTimeProvider(new DateTimeOffset(2026, 9, 29, 20, 59, 0, TimeSpan.Zero));
        await SeedFineRateAsync(Us, day: new DateOnly(2026, 9, 29));
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();

        Assert.NotEmpty(await FineRatesAsync(Us, cache, versions, beforeMidnight));

        beforeMidnight.Advance(TimeSpan.FromMinutes(2));

        Assert.Empty(await FineRatesAsync(Us, cache, versions, beforeMidnight));
    }

    /// <summary>A read that began before a save and lands after it cannot put the old margin back.</summary>
    [RequiresDockerFact]
    public async Task AReadRacingASave_CannotPutTheOldMarginBack()
    {
        await SeedAsync(Us, sellMargin: 0.30m);
        var cache = new RecordingCache();
        var versions = new TenantRatesVersion();
        var keyBeforeTheSave = CacheTags.ForTenant(
            Us,
            $"tenant-rates:{TimeProvider.System.GetShopToday():yyyy-MM-dd}:{versions.For(Us)}"
        );

        var handler = new SaveValuationSettingsCommandHandler(
            fixture.CreateContext(FakeCurrentUser.OnTenant(Us)),
            FakeCurrentUser.OnTenant(Us),
            TimeProvider.System,
            versions
        );
        Assert.True((await handler.Handle(WithCurrencySellMargin(0.50m), CancellationToken.None)).IsSuccess);

        // The racing read lands now, carrying what it read before the save.
        await cache.GetOrCreateAsync(
            keyBeforeTheSave,
            _ => ValueTask.FromResult(
                new TenantRateRows(
                    [],
                    [],
                    [],
                    [],
                    [new TenantCurrencyRate { TenantId = Us, Currency = SettlementUnit.USD, SellMargin = 0.30m }]
                )
            )
        );

        Assert.Equal(0.50m, await SellMarginAsync(Us, cache, versions));
    }

    private async Task<decimal?> SellMarginAsync(int tenant, RecordingCache cache, TenantRatesVersion versions)
    {
        var sheet = RateSheets.Fresh(fixture.CreateContext(FakeCurrentUser.OnTenant(tenant)), FakeCurrentUser.OnTenant(tenant), cache: cache, versions: versions);
        var currencies = await sheet.CurrenciesAsync(CancellationToken.None);
        return currencies.TryGetValue(SettlementUnit.USD, out var usd) ? usd.SellMargin : null;
    }

    private async Task<IReadOnlyDictionary<(FineMetal Metal, DisplayCurrency Currency), TenantFineRate>> FineRatesAsync(
        int tenant,
        RecordingCache cache,
        TenantRatesVersion versions,
        TimeProvider time
    ) =>
        await RateSheets
            .Fresh(fixture.CreateContext(FakeCurrentUser.OnTenant(tenant)), FakeCurrentUser.OnTenant(tenant), time, cache, versions)
            .FineRatesAsync(CancellationToken.None);

    private async Task SeedAsync(int tenant, decimal sellMargin)
    {
        await DeleteMarginsAsync(tenant);
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        db.TenantCurrencyRates.Add(
            new TenantCurrencyRate
            {
                TenantId = tenant,
                Currency = SettlementUnit.USD,
                BuyMargin = 0.20m,
                SellMargin = sellMargin,
            }
        );
        await db.SaveChangesAsync();
    }

    private async Task DeleteMarginsAsync(int tenant)
    {
        await using var db = fixture.CreateContext();
        await db.TenantCurrencyRates.IgnoreQueryFilters().Where(r => r.TenantId == tenant).ExecuteDeleteAsync();
    }

    private async Task SeedFineRateAsync(int tenant, DateOnly day)
    {
        await using (var clear = fixture.CreateContext())
            await clear.TenantFineRates.IgnoreQueryFilters().Where(r => r.TenantId == tenant).ExecuteDeleteAsync();

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        db.TenantFineRates.Add(
            new TenantFineRate
            {
                TenantId = tenant,
                Metal = FineMetal.Gold,
                Currency = DisplayCurrency.TRY,
                GramPrice = 6_700m,
                Day = day,
            }
        );
        await db.SaveChangesAsync();
    }

    // The shape CurrencyRateSettingsTests saves with: the other four sheets empty.
    private static SaveValuationSettingsCommand WithCurrencySellMargin(decimal sellMargin) =>
        new([], [], [], [], [new CurrencyRateDto(SettlementUnit.USD, 0.20m, sellMargin)]);
}
```

- [ ] **Step 2: Kırmızıyı gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~TenantRateCacheTests"`
Expected: derleme hatası (`TenantRatesVersion` yok, kurucu parametreleri uymuyor).

- [ ] **Step 3: Uygula**

`TenantRatesVersion.cs`:

```csharp
using System.Collections.Concurrent;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>How many times each shop has saved its margins since this process started.</summary>
/// <remarks>
/// The margin cache keys on it, so a save makes a new key rather than deleting an old one: a read that
/// began before the save can only ever write the old key, and cannot put yesterday's margin back in front
/// of the counter. In this process's memory — one server, like the pairing codes.
/// </remarks>
public sealed class TenantRatesVersion
{
    private readonly ConcurrentDictionary<int, long> _versions = new();

    public long For(int tenantId) => _versions.GetValueOrDefault(tenantId);

    public void Advance(int tenantId) => _versions.AddOrUpdate(tenantId, 1, (_, version) => version + 1);
}
```

`TenantRateSheet.cs` — kurucu ve okuma:

```csharp
internal sealed class TenantRateSheet(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ICacheService cache,
    TenantRatesVersion versions
)
{
    /// <summary>How long a shop's margins stay cached with nothing saved — a backstop, not the rule.</summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    private TenantRateRows? _rows;
    private Dictionary<Karat, TenantScrapRate>? _scrap;
    private Dictionary<Karat, TenantBarRate>? _bars;
    private Dictionary<int, TenantCoinRate>? _coins;
    private Dictionary<(FineMetal Metal, DisplayCurrency Currency), TenantFineRate>? _fine;
    private Dictionary<SettlementUnit, TenantCurrencyRate>? _currencies;

    public async Task<IReadOnlyDictionary<Karat, TenantScrapRate>> ScrapAsync(CancellationToken cancellationToken) =>
        _scrap ??= (await RowsAsync(cancellationToken)).Scrap.ToDictionary(rate => rate.Purity);

    public async Task<IReadOnlyDictionary<Karat, TenantBarRate>> BarsAsync(CancellationToken cancellationToken) =>
        _bars ??= (await RowsAsync(cancellationToken)).Bars.ToDictionary(rate => rate.Purity);

    public async Task<IReadOnlyDictionary<int, TenantCoinRate>> CoinsAsync(CancellationToken cancellationToken) =>
        _coins ??= (await RowsAsync(cancellationToken)).Coins.ToDictionary(rate => rate.GoldCoinId);

    public async Task<IReadOnlyDictionary<SettlementUnit, TenantCurrencyRate>> CurrenciesAsync(
        CancellationToken cancellationToken
    ) => _currencies ??= (await RowsAsync(cancellationToken)).Currencies.ToDictionary(rate => rate.Currency);

    public async Task<
        IReadOnlyDictionary<(FineMetal Metal, DisplayCurrency Currency), TenantFineRate>
    > FineRatesAsync(CancellationToken cancellationToken) =>
        _fine ??= (await RowsAsync(cancellationToken)).Fine.ToDictionary(rate => (rate.Metal, rate.Currency));

    /// <summary>
    /// The shop's five tables, from the cache — keyed on the shop, the shop's day and its margin version.
    /// </summary>
    /// <remarks>
    /// The day is in the key because today's has fiyatı is today's only: past midnight in the shop the key
    /// is new and yesterday's row is not read. Rows travel as lists — a tuple cannot be a JSON key — and the
    /// dictionaries are built here, once per request.
    /// </remarks>
    private async Task<TenantRateRows> RowsAsync(CancellationToken cancellationToken)
    {
        if (_rows is not null)
            return _rows;

        if (currentUser.TenantId is not { } tenantId)
            return _rows = TenantRateRows.Empty;

        var today = timeProvider.GetShopToday();
        var key = CacheTags.ForTenant(tenantId, $"tenant-rates:{today:yyyy-MM-dd}:{versions.For(tenantId)}");

        return _rows = await cache.GetOrCreateAsync(
            key,
            token => new ValueTask<TenantRateRows>(LoadAsync(tenantId, today, token)),
            [CacheTags.All],
            Lifetime,
            cancellationToken
        );
    }

    private async Task<TenantRateRows> LoadAsync(int tenantId, DateOnly today, CancellationToken cancellationToken) =>
        new(
            await Own(context.TenantScrapRates, tenantId).ToListAsync(cancellationToken),
            await Own(context.TenantBarRates, tenantId).ToListAsync(cancellationToken),
            await Own(context.TenantCoinRates, tenantId).ToListAsync(cancellationToken),
            // Today's figure only: yesterday's row is read as no row — see TenantFineRate.Day.
            await Own(context.TenantFineRates, tenantId).Where(rate => rate.Day == today).ToListAsync(cancellationToken),
            await Own(context.TenantCurrencyRates, tenantId).ToListAsync(cancellationToken)
        );

    /// <summary>This tenant's rows — the class remarks say why the predicate is written out; this is the one place it is.</summary>
    private static IQueryable<TRate> Own<TRate>(IQueryable<TRate> rows, int tenantId)
        where TRate : class, ITenantEntity => rows.AsNoTracking().Where(rate => rate.TenantId == tenantId);
}

/// <summary>A shop's five margin tables as the cache holds them.</summary>
internal sealed record TenantRateRows(
    List<TenantScrapRate> Scrap,
    List<TenantBarRate> Bars,
    List<TenantCoinRate> Coins,
    List<TenantFineRate> Fine,
    List<TenantCurrencyRate> Currencies
)
{
    public static readonly TenantRateRows Empty = new([], [], [], [], []);
}
```

Sınıf açıklamasına bir paragraf ekle: "**Cached per shop until the shop saves** (`TenantRatesVersion`); the counter, the settings page and the price screens read one copy." Mevcut açıklamalar ("Explicitly scoped to the tenant…", "One reader for both consumers") kalır; "read once per request" ifadesini "read once per save" olarak düzelt.

`SaveValuationSettingsCommandHandler` kurucusuna `TenantRatesVersion versions` ekle; `SaveChangesAsync`'ten sonra:

```csharp
        await context.SaveChangesAsync(cancellationToken);

        // After the write, never before: a read racing the save lands on the old key and stays there.
        versions.Advance(tenantId);

        return Result.Success();
```

`Application/DependencyInjection.cs`, `TenantRateSheet` kaydının üstüne:

```csharp
        // Each shop's margin version — the key of the margin cache. Singleton: it outlives every request.
        services.AddSingleton<Valuables.Common.TenantRatesVersion>();
```

Test yerlerini güncelle: `new TenantRateSheet(db, user, TimeProvider.System)` → `RateSheets.Fresh(db, user)`; zaman veren yerlerde `RateSheets.Fresh(db, user, time)`. `new SaveValuationSettingsCommandHandler(db, user, time)` → sonuna `new TenantRatesVersion()` ekle. Liste:

```bash
grep -rn "new TenantRateSheet(\|new SaveValuationSettingsCommandHandler(" src/backend/Tests
```

- [ ] **Step 4: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~Valuables|FullyQualifiedName~Sales|FullyQualifiedName~Assets"`
Expected: hepsi geçer, 0 skipped.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application src/backend/Tests
git commit -m "feat(valuation): a shop's margins are cached until it saves them"
```

---

### Görev 5: Fiyat tablosu — kopya damgası ve marj sürümüyle anahtar

**Files:**
- Modify: `src/backend/Application/PriceScreens/Common/PriceScreenQuotes.cs`
- Modify: `src/backend/Tests/PriceScreens/PriceScreenQuotesTests.cs`

**Interfaces:**
- Consumes: `IExchangeRateService.GetSnapshotStampAsync` (Görev 3), `TenantRatesVersion.For` (Görev 4).
- Produces: `PriceScreenQuotes(IValuationService, PriceBoardCatalog, IExchangeRateService, ICacheService, ICurrentUser, TenantRatesVersion)`; `internal static readonly TimeSpan Lifetime = 1 dk`.

- [ ] **Step 1: Failing testleri yaz**

`PriceScreenQuotesTests`'teki `Quotes(...)` yardımcısını değiştir:

```csharp
    private readonly TenantRatesVersion _versions = new();

    private PriceScreenQuotes Quotes(
        StubExchangeRateService? rates = null,
        ICacheService? cache = null,
        TenantRatesVersion? versions = null
    ) =>
        new(
            _valuation,
            Catalog(),
            rates ?? new StubExchangeRateService(gramRate: 7_000m),
            cache ?? _cache,
            FakeCurrentUser.OnTenant(Shop),
            versions ?? _versions
        );
```

Testler:

```csharp
    [Fact]
    public async Task TwoScreensOfOneShop_ShareOneCount_OfTheSameCopy()
    {
        var quotes = Quotes();

        await quotes.ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        var calls = _valuation.Calls.Count;
        await Quotes().ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(calls, _valuation.Calls.Count);
    }

    [Fact]
    public async Task ANewRateCopy_IsCountedAgain()
    {
        var rates = new StubExchangeRateService(gramRate: 6_700m);
        await Quotes(rates).ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        var calls = _valuation.Calls.Count;

        rates.Stamp++;
        await Quotes(rates).ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(calls * 2, _valuation.Calls.Count);
    }

    [Fact]
    public async Task ASavedMargin_IsCountedAgain()
    {
        var versions = new TenantRatesVersion();
        await Quotes(versions: versions).ForAsync(DisplayCurrency.TRY, CancellationToken.None);
        var calls = _valuation.Calls.Count;

        versions.Advance(Shop);
        await Quotes(versions: versions).ForAsync(DisplayCurrency.TRY, CancellationToken.None);

        Assert.Equal(calls * 2, _valuation.Calls.Count);
    }
```

Gerçek HybridCache ile eşzamanlılık (Review Focus 2) — aynı dosyaya:

```csharp
    /// <summary>Ten TVs woken by one change ask at once; the shop's board is counted once.</summary>
    [Fact]
    public async Task ManyScreensWokenTogether_AreCountedOnce()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        var hybrid = services.BuildServiceProvider().GetRequiredService<HybridCache>();
        var cache = new HybridCacheService(hybrid);
        var versions = new TenantRatesVersion();

        await Task.WhenAll(
            Enumerable
                .Range(0, 10)
                .Select(_ => Quotes(cache: cache, versions: versions).ForAsync(DisplayCurrency.TRY, CancellationToken.None))
        );

        var catalog = await Catalog().AllAsync(CancellationToken.None);
        Assert.Equal(catalog.Count * 2, _valuation.Calls.Count);
    }
```

İmportlar: `KuyumSmart.Application.Common.Interfaces` (`ICacheService`), `KuyumSmart.Infrastructure.Services.Caching` (`HybridCacheService`), `Microsoft.Extensions.Caching.Hybrid`, `Microsoft.Extensions.DependencyInjection`. HybridCache eşzamanlı çağrıları tek fabrikaya birleştirdiği için `RecordingValuation.Calls`'a aynı anda tek hesap yazar; birleştirme çalışmasaydı sayım 10 katı çıkardı.

- [ ] **Step 2: Kırmızıyı gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreenQuotesTests"`
Expected: derleme hatası (kurucuda `TenantRatesVersion` yok).

- [ ] **Step 3: Uygula**

```csharp
internal sealed class PriceScreenQuotes(
    IValuationService valuation,
    PriceBoardCatalog catalog,
    IExchangeRateService exchangeRates,
    ICacheService cache,
    ICurrentUser currentUser,
    TenantRatesVersion versions
)
{
    /// <summary>Cleanup only: a board is replaced by a new key, not by its age.</summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    public async Task<ScreenQuotes> ForAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        var tenantId =
            currentUser.TenantId
            ?? throw new InvalidOperationException("A shop's prices are only ever read by one of its own screens.");

        // The board is a function of the rate copy and the shop's margins, and its key says so: a new copy
        // or a saved margin is a new key, and the old board simply stops being asked for.
        var stamp = await exchangeRates.GetSnapshotStampAsync(cancellationToken);

        return await cache.GetOrCreateAsync(
            CacheTags.ForTenant(tenantId, $"price-screen-quotes:{currency}:{stamp}:{versions.For(tenantId)}"),
            token => new ValueTask<ScreenQuotes>(QuoteAsync(currency, token)),
            [CacheTags.All],
            Lifetime,
            cancellationToken
        );
    }
```

`QuoteAsync` değişmez. Sınıf açıklamasındaki "Once per shop, not once per TV" paragrafını şöyle değiştir: "**Once per shop per rate copy.** The key carries the copy's stamp and the shop's margin version, so every TV of a shop shares one count of each copy, and nothing needs invalidating: a new copy, or a saved margin, is a new key."

- [ ] **Step 4: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreen"`
Expected: hepsi geçer.

- [ ] **Step 5: Commit**

```bash
git add src/backend/Application/PriceScreens/Common/PriceScreenQuotes.cs src/backend/Tests/PriceScreens/PriceScreenQuotesTests.cs
git commit -m "feat(price-screens): a shop's board keys on the rate copy and its margin version"
```

---

### Görev 6: TV akışı — sinyal ya da 5 sn; "buradayım" 1 dk

**Files:**
- Modify: `src/backend/Api/Common/PriceScreenStream.cs`
- Modify: `src/backend/Api/Endpoints/PriceScreens.cs` (`StreamPriceScreen`)
- Modify: `src/backend/Application/PriceScreens/Common/PriceScreenPresence.cs`
- Modify: `src/backend/Tests/PriceScreens/PriceScreenStreamTests.cs`

**Interfaces:**
- Consumes: `IRateFeed` (Görev 1).
- Produces: `PriceScreenStream.Run(PriceScreenDto first, int screenId, IServiceScopeFactory scopes, IRateFeed feed, TimeProvider time, JsonSerializerOptions json, ILogger logger, CancellationToken stopping, CancellationToken ct)`; `internal static readonly TimeSpan Fallback = 5 s`; `PriceScreenPresence.TouchEvery = 1 dk`, `OnlineWithin = 2 dk`.

- [ ] **Step 1: Failing testleri yaz**

Yardımcıları değiştir (importlar: `KuyumSmart.Domain.Valuables`, `KuyumSmart.Infrastructure.Services.ExchangeRates`):

```csharp
    private static PriceScreenDto BoardAt(decimal price) =>
        Board with { Rows = [new PriceScreenRowDto("BAR:24", ValuableKind.GoldBar, Karat.Karat24, null, null, price, price + 30m)] };

    private static IAsyncEnumerator<SseItem<string>> Stream(
        TimeProvider time,
        RateFeed feed,
        Func<GetPriceScreenQuery, Result<PriceScreenDto>> answer,
        CancellationToken stop
    ) => Stream(time, feed, new ScreenSender(answer), stop);

    private static IAsyncEnumerator<SseItem<string>> Stream(
        TimeProvider time,
        RateFeed feed,
        ScreenSender sender,
        CancellationToken stop
    )
    {
        var scopes = new ServiceCollection()
            .AddSingleton<ISender>(sender)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        return PriceScreenStream
            .Run(Board, 11, scopes, feed, time, Json, NullLogger.Instance, stop, CancellationToken.None)
            .GetAsyncEnumerator(CancellationToken.None);
    }
```

`ScreenSender.Send<TResponse>`'u sayaçlı yap; diğer üyeleri aynen kalır:

```csharp
        private int _asked;
        private int _touched;

        public int Asked => Volatile.Read(ref _asked);
        public int Touched => Volatile.Read(ref _touched);

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            switch (request)
            {
                case GetPriceScreenQuery query:
                    Interlocked.Increment(ref _asked);
                    return Task.FromResult((TResponse)(object)answer(query));
                case TouchPriceScreenCommand:
                    Interlocked.Increment(ref _touched);
                    return Task.FromResult((TResponse)(object)Result.Success());
                default:
                    throw new NotSupportedException(request.GetType().Name);
            }
        }
```

Mevcut iki test `Stream(time, new RateFeed(), …, token)` olur, başka değişmez. Bekleyen bir `MoveNextAsync` varken yineleyici atılamaz (`NotSupportedException`); bu yüzden bekleyen adımla biten testler bir durdurma belirtecini iptal edip o adımı bekler. Yeni testler:

```csharp
    [Fact]
    public async Task ARateChange_IsSentAtOnce()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new RateFeed();
        var price = 6_700m;
        await using var events = Stream(time, feed, _ => Result.Success(BoardAt(price)), CancellationToken.None);
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        price = 6_710m;
        feed.Advance(1);

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(SseEventTypes.Board, events.Current.EventType);
    }

    [Fact]
    public async Task WithNoChange_ItAsksAgainAfterFiveSeconds()
    {
        var time = new FakeTimeProvider(Start);
        var sender = new ScreenSender(_ => Result.Success(Board));
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, new RateFeed(), sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();

        await RunForAsync(time, TimeSpan.FromSeconds(4));
        Assert.Equal(0, sender.Asked);

        await RunForAsync(time, TimeSpan.FromSeconds(1));
        Assert.Equal(1, sender.Asked);

        await stop.CancelAsync();
        await next;
    }

    /// <summary>A change that lands while a tick is asking is not lost — the next tick comes at once.</summary>
    [Fact]
    public async Task AChangeDuringATick_IsNotLost()
    {
        var time = new FakeTimeProvider(Start);
        var feed = new RateFeed();
        var advancedDuringATick = 0;
        var sender = new ScreenSender(_ =>
        {
            if (Interlocked.Exchange(ref advancedDuringATick, 1) == 0)
                feed.Advance(2);

            return Result.Success(Board);
        });
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, feed, sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();

        feed.Advance(1);
        await Task.Delay(200);

        Assert.Equal(2, sender.Asked);

        await stop.CancelAsync();
        await next;
    }

    /// <summary>The shop pauses at midnight and no rate moves: the fallback still closes the screen.</summary>
    [Fact]
    public async Task APausedShop_IsClosedByTheFallback_WithoutARateChange()
    {
        var time = new FakeTimeProvider(Start);
        await using var events = Stream(
            time,
            new RateFeed(),
            _ => Result.Failure<PriceScreenDto>(PriceScreenErrors.SubscriptionInactive),
            CancellationToken.None
        );
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        await RunForAsync(time, TimeSpan.FromSeconds(5));

        Assert.True(next.IsCompleted && next.Result);
        Assert.Equal(SseEventTypes.ScreenClosed, events.Current.EventType);
    }

    [Fact]
    public async Task ItSaysItIsHere_OnceAMinute()
    {
        var time = new FakeTimeProvider(Start);
        var sender = new ScreenSender(_ => Result.Success(Board));
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, new RateFeed(), sender, stop.Token);
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();

        await RunForAsync(time, TimeSpan.FromMinutes(3));
        Assert.Equal(3, sender.Touched);

        // Pings may have come meanwhile; drain them until the cancelled stream ends.
        await stop.CancelAsync();
        while (await next)
            next = events.MoveNextAsync().AsTask();
    }
```

`AChangeDuringATick_IsNotLost` eski döngüde kırmızıdır: abonelik sorudan sonra alındığı için soru sırasındaki değişiklik kaçar ve ikinci soru ancak 5 sn sonra gelir (`Asked == 1`).

- [ ] **Step 2: Kırmızıyı gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreenStreamTests"`
Expected: derleme hatası (`Run` `IRateFeed` almıyor).

- [ ] **Step 3: Uygula**

`PriceScreenPresence.cs`:

```csharp
    public static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan OnlineWithin = TouchEvery + TimeSpan.FromMinutes(1);
```

`PriceScreenStream.cs`:

- `Tick` yerine:

```csharp
    /// <summary>
    /// How long a stream waits with no rate change before it asks anyway — for everything a new row does not
    /// announce: the screen's settings, the shop's subscription, midnight, a rate ageing out, a watcher that stopped.
    /// </summary>
    internal static readonly TimeSpan Fallback = TimeSpan.FromSeconds(5);
```

- `Run` imzasına `IRateFeed feed` (`scopes`'tan sonra). Döngü:

```csharp
            // Subscribe before asking: a change that lands while a tick asks is then already waiting.
            var changed = feed.ChangedAsync(ct);

            while (await WaitAsync(changed, time, ct))
            {
                changed = feed.ChangedAsync(ct);

                var touch = time.GetUtcNow() - lastTouchAt >= PriceScreenPresence.TouchEvery;
                var tick = await AskAsync(scopes, screenId, touch, failing, logger, ct);
                // … the rest of the loop body is unchanged …
            }
```

- `WaitAsync`:

```csharp
    /// <returns><c>false</c> once the stream is cancelled — the loop's signal to end quietly.</returns>
    private static async Task<bool> WaitAsync(Task changed, TimeProvider time, CancellationToken ct)
    {
        using var fallback = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var delay = Task.Delay(Fallback, time, fallback.Token);

        await Task.WhenAny(changed, delay);
        await fallback.CancelAsync();

        return !ct.IsCancellationRequested;
    }
```

- Sınıf açıklamasındaki "**A tick, not a bus.**" paragrafını değiştir: "**A signal, then a fallback.** The prices come from a table an outside job writes; `RateFeedWatcher` notices a new row within a second and every open stream wakes on it. With no new row a stream still asks every five seconds, for what a row does not announce. The board is cached per shop and rate copy, so ten TVs in a shop cost one count."

`PriceScreens.cs` — `StreamPriceScreen` parametrelerine `IRateFeed feed` ekle ve `Run(first.Value, screenId, scopes, feed, time, …)` olarak geçir. `using KuyumSmart.Application.Common.Interfaces.Services;` ekle.

- [ ] **Step 4: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreen"`
Expected: hepsi geçer (`TheList_SaysWhichScreensAreConnected` `OnlineWithin`'i kullanıyor; kırmızıya dönerse değerini değil zamanlamasını güncelle).

- [ ] **Step 5: Commit**

```bash
git add src/backend/Api/Common/PriceScreenStream.cs src/backend/Api/Endpoints/PriceScreens.cs src/backend/Application/PriceScreens/Common/PriceScreenPresence.cs src/backend/Tests/PriceScreens/PriceScreenStreamTests.cs
git commit -m "feat(price-screens): a stream wakes on a rate change, or after five seconds"
```

---

### Görev 7: Eşleştirme kodları — 1 dk'lık tekrar toplama ve güvenli silme

**Files:**
- Modify: `src/backend/Infrastructure/Services/PriceScreens/PriceScreenPairings.cs:79-109`
- Modify: `src/backend/Tests/PriceScreens/PriceScreenPairingsTests.cs` (`Poll_AfterAClaim_TellsTheTvItsScreenOnce_ThenForgetsTheCode`)

**Interfaces:**
- Produces: `Poll` toplanmış kodda `Collect` süresi boyunca `Paired` döner; `Claim` toplanmış kodu reddeder.

- [ ] **Step 1: Mevcut testi yeni davranışa çevir (kırmızı)**

`Poll_AfterAClaim_TellsTheTvItsScreenOnce_ThenForgetsTheCode` testini şununla değiştir:

```csharp
    /// <summary>
    /// The TV's "paired" answer can be lost on the way. Asked again with its secret within a minute, the
    /// code answers again — then it is gone.
    /// </summary>
    [Fact]
    public void Poll_AfterAClaim_TellsTheTvAgainForAMinute_ThenForgetsTheCode()
    {
        var ticket = _pairings.Open()!;
        Assert.True(_pairings.Claim(ticket.Code, Screen));

        Assert.Equal(PairingStatus.Paired, _pairings.Poll(ticket.Code, ticket.Secret).Status);
        _clock.Advance(TimeSpan.FromSeconds(50));
        Assert.Equal(PairingStatus.Paired, _pairings.Poll(ticket.Code, ticket.Secret).Status);

        _clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Equal(PairingStatus.Unknown, _pairings.Poll(ticket.Code, ticket.Secret).Status);
    }

    [Fact]
    public void ACollectedCode_CannotBeClaimedAgain()
    {
        var ticket = _pairings.Open()!;
        Assert.True(_pairings.Claim(ticket.Code, Screen));
        _pairings.Poll(ticket.Code, ticket.Secret);

        Assert.False(_pairings.Claim(ticket.Code, Screen));
        Assert.False(_pairings.IsPending(ticket.Code));
    }
```

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreenPairingsTests"`
Expected: `…TellsTheTvAgainForAMinute…` FAIL (ikinci poll Unknown dönüyor).

- [ ] **Step 2: Uygula**

`Poll`'un "Collected once" dalı:

```csharp
            if (entry.Screen is not { } screen)
                return new PairingPoll(PairingStatus.Pending, null);

            // Collected: the TV holds a cookie now — unless the answer was lost on the way. The same secret
            // may collect again for a minute from the first collection; after that the sweep forgets it.
            if (entry.CollectedAt is null)
            {
                entry.CollectedAt = timeProvider.GetUtcNow();
                entry.ExpiresAt = entry.CollectedAt.Value + Collect;
            }

            return new PairingPoll(PairingStatus.Paired, screen);
```

`Entry`'ye `public DateTimeOffset? CollectedAt { get; set; }` ekle. `Sweep`:

```csharp
            if (entry.ExpiresAt <= now)
                // The pair, not the key: a code swept here may already belong to a newer TV.
                _entries.TryRemove(KeyValuePair.Create(code, entry));
```

`Collect` açıklamasını güncelle: "How long a claimed code outlives its expiry, and how long a collected one can be collected again — so a claim in its last second, or a "paired" answer lost on the way, still reaches the TV."

**Ruling (plan):** `TryRemove(KeyValuePair)` yarışı (süpürme sırasında aynı numarayla yeni açılan kodun silinmesi) iş parçacıkları arasına belirli bir sırayla girmeyi gerektiriyor; üretim koduna test kancası koymadan belirlenimci test yazılamaz. Tek satırlık API değişikliği incelemeyle doğrulanır; final incelemede ayrıca bakılır.

- [ ] **Step 3: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreenPairing"`
Expected: hepsi geçer.

- [ ] **Step 4: Commit**

```bash
git add src/backend/Infrastructure/Services/PriceScreens/PriceScreenPairings.cs src/backend/Tests/PriceScreens/PriceScreenPairingsTests.cs
git commit -m "fix(price-screens): a lost 'paired' answer can be collected again for a minute"
```

---

### Görev 8: İstek sınırları — kod açma ve kod girme

**Files:**
- Modify: `src/backend/Api/Common/RateLimitPolicies.cs`
- Modify: `src/backend/Api/Common/RateLimitingOptions.cs:59-66`
- Modify: `src/backend/Api/Extensions/RateLimitingExtensions.cs:68-71`
- Modify: `src/backend/Api/appsettings.json:119`
- Modify: `src/backend/Api/Endpoints/PriceScreens.cs:25-40, 62-66`
- Test: `src/backend/Tests/PriceScreens/PriceScreenRateLimitTests.cs`

**Interfaces:**
- Produces: `RateLimitPolicies.PriceScreenCode = "price-screen-code"`, `RateLimitPolicies.PriceScreenClaim = "price-screen-claim"`; `RateLimitingOptions.PriceScreenCode`, `.PriceScreenClaim` (10/dk). `PriceScreenPairing` kalkar.

- [ ] **Step 1: Failing testi yaz**

```csharp
using System.Text.Json;
using KuyumSmart.Api.Common;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>
/// Opening a code costs the server memory, so it is budgeted per address; typing one is budgeted per
/// user. Polling for a claim costs nothing and is left to the global limit. appsettings.json repeats the
/// defaults, and a value left behind there would override the code.
/// </summary>
public class PriceScreenRateLimitTests
{
    [Fact]
    public void OpeningAndClaimingACode_AreTenAMinute()
    {
        var options = new RateLimitingOptions();

        Assert.Equal((10, TimeSpan.FromMinutes(1)), (options.PriceScreenCode.PermitLimit, options.PriceScreenCode.Window));
        Assert.Equal((10, TimeSpan.FromMinutes(1)), (options.PriceScreenClaim.PermitLimit, options.PriceScreenClaim.Window));
    }

    [Fact]
    public void AppSettings_SaysTheSame_AndNoLongerNamesTheOldPolicy()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var section = json.RootElement.GetProperty("RateLimiting");

        Assert.False(section.TryGetProperty("PriceScreenPairing", out _));
        Assert.Equal(10, section.GetProperty("PriceScreenCode").GetProperty("PermitLimit").GetInt32());
        Assert.Equal(10, section.GetProperty("PriceScreenClaim").GetProperty("PermitLimit").GetInt32());
    }
}
```

`appsettings.json` test çıktısına kopyalanmıyorsa (`AppContext.BaseDirectory`'de yok), yolu depo kökünden kur: testin `TranslationFiles` yardımcısının depo kökünü nasıl bulduğunu kopyala.

- [ ] **Step 2: Kırmızıyı gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreenRateLimitTests"`
Expected: derleme hatası (`PriceScreenCode` yok).

- [ ] **Step 3: Uygula**

`RateLimitPolicies.cs` — `PriceScreenPairing` satırı yerine:

```csharp
    /// <summary>A TV opening a pairing code — anonymous, per client network.</summary>
    public const string PriceScreenCode = "price-screen-code";

    /// <summary>A shop admin typing a TV's code, per user — guessing another shop's waiting code.</summary>
    public const string PriceScreenClaim = "price-screen-claim";
```

`RateLimitingOptions.cs` — `PriceScreenPairing` yerine:

```csharp
    /// <summary>
    /// A TV opening a pairing code, per client network. Each code holds server memory for ten minutes; a TV
    /// opens one every ten minutes, and a shop setting up ten TVs opens ten at once. Polling for a claim is
    /// not counted here — it holds nothing and answers only to the code's own secret.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit PriceScreenCode { get; init; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) };

    /// <summary>
    /// A shop admin claiming a TV's code, per user. A jeweler types a code or two; a script guessing codes
    /// that other shops' TVs are showing types hundreds.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit PriceScreenClaim { get; init; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) };
```

`RateLimitingExtensions.cs` — `PriceScreenPairing` politikası yerine:

```csharp
        options.AddPolicy(
            RateLimitPolicies.PriceScreenCode,
            context => TokenBucket(context.GetClientNetwork(), limits.PriceScreenCode)
        );
        options.AddPolicy(
            RateLimitPolicies.PriceScreenClaim,
            context =>
                TokenBucket(
                    context.User.GetUserId() is int userId ? $"user:{userId}" : context.GetClientNetwork(),
                    limits.PriceScreenClaim
                )
        );
```

`appsettings.json` — `"PriceScreenPairing"` satırı yerine:

```json
    "PriceScreenCode": { "PermitLimit": 10, "Window": "00:01:00" },
    "PriceScreenClaim": { "PermitLimit": 10, "Window": "00:01:00" }
```

`PriceScreens.cs`:

```csharp
        // A TV with no cookie yet: anonymous, touching no shop's data. Opening a code holds memory and is
        // budgeted per address; asking after it is left to the global limit.
        var pairing = groupBuilder.MapGroup("screen/pairing").AllowAnonymous();

        pairing
            .MapPost(OpenPriceScreenPairing, string.Empty)
            .RequireRateLimiting(RateLimitPolicies.PriceScreenCode)
            .Produces<PairingTicket>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
```

`complete` değişmez (global sınır da 429 dönebildiği için `ProducesProblem(429)` kalır). `PairPriceScreen`:

```csharp
        admin
            .MapPost(PairPriceScreen, string.Empty)
            .RequireRateLimiting(RateLimitPolicies.PriceScreenClaim)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
```

- [ ] **Step 4: Yeşili gör ve derle**

Run: `dotnet build src/backend/Api && dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreenRateLimitTests"`
Expected: 0 hata, 2 passed. (Uçtan uca 429 davranışı Görev 14'te gerçek HTTP ile ölçülür.)

- [ ] **Step 5: Commit**

```bash
git add src/backend/Api src/backend/Tests/PriceScreens/PriceScreenRateLimitTests.cs
git commit -m "fix(price-screens): budget opening a code per address and typing one per user"
```

---

### Görev 9: Board, kimlik ve akışın OpenAPI kaydı

**Files:**
- Modify: `src/backend/Application/PriceScreens/GetScreen/PriceScreenBoard.cs:24`
- Modify: `src/backend/Infrastructure/Authentication/PriceScreenAuthentication.cs:38`
- Modify: `src/backend/Api/Endpoints/PriceScreens.cs:51-55`
- Test: `src/backend/Tests/PriceScreens/PriceScreenBoardTests.cs`, `PriceScreenPrincipalTests.cs`

- [ ] **Step 1: Failing testleri yaz**

`PriceScreenBoardTests`'e (dosyadaki `Config`, `Quotes` ve `Now` ile):

```csharp
    /// <summary>The shop's spread on a note is against lira; a board in dollars has no honest kur for a note.</summary>
    [Fact]
    public void ABoardNotInLira_ShowsNoNotes_EvenWithCurrenciesOn()
    {
        var screen = PriceScreenBoard.Compose(
            Config(visible: ["CASH:TRY", "CASH:USD", "BAR:24"], currencies: true) with { QuoteCurrency = DisplayCurrency.USD },
            Quotes,
            null,
            Now
        );

        Assert.DoesNotContain(screen.Rows, row => row.Kind == ValuableKind.Cash);
        Assert.Contains(screen.Rows, row => row.AssetKey == "BAR:24");
    }
```

`PriceScreenPrincipalTests`'teki `AScreensPrincipal_CarriesItsShop_ItsStore_AndItsScreen` bugün `store_id`'yi doğruluyor; yerine:

```csharp
    /// <summary>A TV's principal names its shop and its screen — not the store, which nothing on the screen's side reads.</summary>
    [Fact]
    public void AScreensPrincipal_CarriesItsShop_AndItsScreen_AndNoStore()
    {
        var principal = PriceScreenAuthentication.CreatePrincipal(Screen);

        Assert.Equal<(int?, int?, int?)>(
            (7, null, 11),
            (principal.GetTenantId(), principal.GetStoreId(), principal.GetPriceScreenId())
        );
        Assert.True(principal.IsAuthenticated());
        Assert.Equal(PriceScreenAuthentication.Scheme, principal.Identity!.AuthenticationType);
    }
```

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreenBoardTests|FullyQualifiedName~PriceScreenPrincipalTests"`
Expected: iki yeni test FAIL.

- [ ] **Step 2: Uygula**

`PriceScreenBoard.Compose`'daki `ShowCurrencies` satırını:

```csharp
            // Notes only on a lira board: the shop's spread on a note is against lira, and a dollar board's
            // euro row would be one conversion rate on both sides.
            .Where(row => row.Kind != ValuableKind.Cash || (config.ShowCurrencies && config.QuoteCurrency == DisplayCurrency.TRY))
```

`PriceScreenAuthentication.CreatePrincipal`'dan `StoreIdClaimType` satırını sil.

`PriceScreens.cs` — akış uç noktası:

```csharp
        // Read by EventSource, never by the generated client: out of the OpenAPI document, so Orval does not
        // generate a method nobody can call.
        screen.MapGet(StreamPriceScreen, "stream").ExcludeFromDescription();
```

- [ ] **Step 3: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~PriceScreen"`
Expected: hepsi geçer.

- [ ] **Step 4: Commit**

```bash
git add src/backend/Application/PriceScreens/GetScreen/PriceScreenBoard.cs src/backend/Infrastructure/Authentication/PriceScreenAuthentication.cs src/backend/Api/Endpoints/PriceScreens.cs src/backend/Tests/PriceScreens
git commit -m "fix(price-screens): no notes on a board not in lira, no unused store claim, no client for the stream"
```

---

### Görev 10: Döviz kuru adresi — `GET /api/ExchangeRates/cash-rate`

**Files:**
- Create: `src/backend/Application/ExchangeRates/GetCashRate/GetCashRateQuery.cs`
- Create: `src/backend/Application/ExchangeRates/GetCashRate/GetCashRateQueryValidator.cs`
- Modify: `src/backend/Api/Endpoints/ExchangeRates.cs`
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json` (doğrulama mesajı)
- Test: `src/backend/Tests/ExchangeRates/GetCashRateQueryTests.cs`

**Interfaces:**
- Produces: `CashRateDto(SettlementUnit Currency, decimal? Bid, decimal? Ask, DateTimeOffset? AsOf)`; `GetCashRateQuery(SettlementUnit Currency) : IQuery<CashRateDto>`; route `GET /api/ExchangeRates/cash-rate?Currency=USD`, `AnyTenantRolePolicy`.

- [ ] **Step 1: Failing testleri yaz**

```csharp
using KuyumSmart.Application.ExchangeRates.GetCashRate;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>The settings page previews a note's kur from the same market side the counter trades on.</summary>
public class GetCashRateQueryTests
{
    [Fact]
    public async Task ANote_ComesWithTheMarketsBidAndAsk()
    {
        var rates = new StubExchangeRateService(gramRate: null, pairs: new Dictionary<CurrencyCode, (decimal, decimal)>
        {
            [CurrencyCode.USD_TRY] = (48.961m, 49.041m),
        });

        var result = await new GetCashRateQueryHandler(rates).Handle(new GetCashRateQuery(SettlementUnit.USD), CancellationToken.None);

        Assert.Equal((48.961m, 49.041m), (result.Value.Bid, result.Value.Ask));
    }

    [Fact]
    public async Task WithNoMarket_TheKurIsEmpty()
    {
        var result = await new GetCashRateQueryHandler(new StubExchangeRateService(gramRate: null))
            .Handle(new GetCashRateQuery(SettlementUnit.EUR), CancellationToken.None);

        Assert.Equal((null, null), (result.Value.Bid, result.Value.Ask));
    }

    [Theory]
    [InlineData(SettlementUnit.TRY)]
    [InlineData(SettlementUnit.PureGoldGram)]
    public void OnlyAForeignNote_IsAsked(SettlementUnit unit)
    {
        var validation = new GetCashRateQueryValidator(new FakeLocalizer()).Validate(new GetCashRateQuery(unit));

        Assert.False(validation.IsValid);
    }
}
```

(`StubExchangeRateService`'in `pairs` sözlüğünün `GetPairSnapshotAsync`'ten `ChosenRate` olarak döndüğünü dosyada doğrula; `AsOf` karşılaştırması eklenecekse stub'ın verdiği zamanı kullan.)

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~GetCashRateQueryTests"`
Expected: derleme hatası.

- [ ] **Step 2: Uygula**

`GetCashRateQuery.cs`:

```csharp
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.ExchangeRates.GetCashRate;

/// <summary>A foreign note's market kur against lira: the bid the counter buys under, the ask it sells over.</summary>
public sealed record CashRateDto(SettlementUnit Currency, decimal? Bid, decimal? Ask, DateTimeOffset? AsOf);

public sealed record GetCashRateQuery(SettlementUnit Currency) : IQuery<CashRateDto>;

internal sealed class GetCashRateQueryHandler(IExchangeRateService exchangeRates)
    : IQueryHandler<GetCashRateQuery, CashRateDto>
{
    public async Task<Result<CashRateDto>> Handle(GetCashRateQuery request, CancellationToken cancellationToken)
    {
        // The pair and the side the counter reads in ValuationService.NoteInLiraAsync — one source, so the
        // preview cannot show a kur the counter would not charge.
        var pair = RatePairs.ForCross(request.Currency.ToDisplayCurrency(), DisplayCurrency.TRY).Code;
        var market = (await exchangeRates.GetPairSnapshotAsync(pair, cancellationToken)).ChosenRate;

        return market is { BuyingPrice: > 0m, SellingPrice: > 0m }
            ? new CashRateDto(request.Currency, market.BuyingPrice, market.SellingPrice, market.QueryDate)
            : new CashRateDto(request.Currency, null, null, null);
    }
}
```

`ToDisplayCurrency()` null dönebiliyorsa (`row.Currency?.ToDisplayCurrency()` kullanımı var), doğrulayıcı yalnız USD/EUR'u geçirdiği için `!.Value` ya da açık eşleme kullan — `Domain/Valuables` altındaki uzantı imzasına göre.

`GetCashRateQueryValidator.cs`:

```csharp
namespace KuyumSmart.Application.ExchangeRates.GetCashRate;

public sealed class GetCashRateQueryValidator : AbstractValidator<GetCashRateQuery>
{
    public GetCashRateQueryValidator(ILocalizer localizer)
    {
        // A note the shop trades against lira — the pairs a spread is set on.
        RuleFor(x => x.Currency)
            .Must(unit => unit is SettlementUnit.USD or SettlementUnit.EUR)
            .WithMessage(localizer["ExchangeRate.CashRate.NoteOnly"]);
    }
}
```

`AppTranslations.tr.json`: `"ExchangeRate.CashRate.NoteOnly": "Yalnız dolar ya da euro sorulabilir."`; `en`: `"Only dollars or euros can be asked for."`; `de`: `"Nur Dollar oder Euro können abgefragt werden."` (dosyanın anahtar düzenine göre yerleştir).

`ExchangeRates.cs`:

```csharp
        groupBuilder
            .MapGet(GetCashRate, "cash-rate")
            .Produces<CashRateDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);
```

```csharp
    /// <summary>Get a foreign note's market kur against lira</summary>
    /// <remarks>
    /// The bid and ask the counter trades a dollar or euro note from, before the shop's own spread — for the
    /// valuation settings page to preview what a spread charges. Null prices mean no usable rate.
    /// </remarks>
    internal static async Task<IResult> GetCashRate(
        [AsParameters] GetCashRateQuery query,
        ISender sender,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(query, cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }
```

- [ ] **Step 3: Yeşili gör**

Run: `dotnet test src/backend/Tests --filter "FullyQualifiedName~GetCashRateQueryTests|FullyQualifiedName~Translation"`
Expected: hepsi geçer (çeviri anahtarları üç dilde eşit).

- [ ] **Step 4: API istemcisini yeniden üret**

Terminal 1: `cd src/backend/Api && dotnet run` → "Now listening on: http://localhost:5122" görünene kadar bekle.
Terminal 2: `cd src/angular && npm run api`
Expected: `core/api/exchange-rates/exchange-rates.service.ts`'te `getCashRate`, `models/cashRateDto.ts` oluşur; `core/api/price-screens/price-screens.service.ts`'ten `streamPriceScreen` kalkar. `git diff --stat src/angular/src/app/core/api` başka bir şey göstermemeli. Backend'i durdur.

- [ ] **Step 5: Commit**

```bash
git add src/backend src/angular/src/app/core/api
git commit -m "feat(rates): a note's market kur for the settings page's spread preview"
```

---

### Görev 11: TV ön yüzü — Türkiye saati, ▲/▼, susma, duraklatma metni

**Files:**
- Create: `src/angular/src/app/features/price-screens/tv/turkey-time.ts` + `turkey-time.spec.ts`
- Modify: `src/angular/src/app/features/price-screens/price-screen-rows.ts` (`sinceFormat`) + spec
- Modify: `src/angular/src/app/features/price-screens/tv/tv-screen.ts` (sağlayıcı, gece yenilemesi)
- Modify: `src/angular/src/app/features/price-screens/tv/tv-board.html`, `tv-board.css`
- Create: `src/angular/src/app/features/price-screens/tv/tv-board.spec.ts`
- Modify: `src/angular/src/app/features/price-screens/tv/tv-pairing.ts`, `tv-pairing.html`, `tv-pairing.spec.ts`
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

**Interfaces:**
- Produces: `TURKEY_OFFSET = '+0300'`; `turkeyDay(at: Date): string` (`yyyy-mm-dd`); `nextTurkeyHour(now: number, hour: number): number` (ms, bir sonraki o saat); `TV_DATE_OPTIONS: DatePipeConfig`.

- [ ] **Step 1: Failing testleri yaz**

`turkey-time.spec.ts`:

```ts
import { DatePipe } from '@angular/common';
import { describe, expect, it } from 'vitest';
import { nextTurkeyHour, turkeyDay, TV_DATE_OPTIONS } from './turkey-time';

/** Instants are built in UTC, so the tests read the same on a machine in any zone. */
describe('Turkey time', () => {
  it('turns the day at 21:00 UTC — midnight in Istanbul', () => {
    expect(turkeyDay(new Date(Date.UTC(2026, 8, 28, 20, 59)))).toBe('2026-09-28');
    expect(turkeyDay(new Date(Date.UTC(2026, 8, 28, 21, 0)))).toBe('2026-09-29');
  });

  it('formats a clock in Turkey whatever the device says', () => {
    const pipe = new DatePipe('en-US', null, TV_DATE_OPTIONS);
    expect(pipe.transform(Date.UTC(2026, 8, 28, 21, 5), 'HH:mm')).toBe('00:05');
  });

  it('finds the next 04:00 in Turkey', () => {
    const now = Date.UTC(2026, 8, 28, 22, 0); // 01:00 TR
    expect(nextTurkeyHour(now, 4)).toBe(Date.UTC(2026, 8, 29, 1, 0)); // 04:00 TR the same Turkish day

    const late = Date.UTC(2026, 8, 29, 2, 0); // 05:00 TR
    expect(nextTurkeyHour(late, 4)).toBe(Date.UTC(2026, 8, 30, 1, 0));
  });
});
```

`price-screen-rows.spec.ts`'teki `sinceFormat` testlerini UTC anlarıyla yeniden yaz ve bir tane ekle:

```ts
describe('sinceFormat', () => {
  it('gives the time alone for earlier the same Turkish day', () => {
    expect(sinceFormat(new Date(Date.UTC(2026, 8, 28, 6, 5)), new Date(Date.UTC(2026, 8, 28, 8, 0)))).toBe('HH:mm');
  });

  it('adds the weekday for another Turkish day', () => {
    expect(sinceFormat(new Date(Date.UTC(2026, 8, 25, 20, 55)), new Date(Date.UTC(2026, 8, 28, 8, 0)))).toBe('EEEE HH:mm');
  });

  /** 23:55 and 00:05 in Istanbul are the same UTC day but two shop days. */
  it('counts the day in Turkey, not in UTC', () => {
    expect(sinceFormat(new Date(Date.UTC(2026, 8, 28, 20, 55)), new Date(Date.UTC(2026, 8, 28, 21, 5)))).toBe('EEEE HH:mm');
  });
});
```

`tv-board.spec.ts`:

```ts
import { TestBed } from '@angular/core/testing';
import type { PriceScreenDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { describe, expect, it } from 'vitest';
import { TvBoard } from './tv-board';

const board: PriceScreenDto = {
  shopName: 'Goldman',
  storeName: 'Avcılar',
  logoUrl: null,
  theme: 'Dark',
  announcement: null,
  quoteCurrency: 'TRY',
  rows: [
    { assetKey: 'BAR:24', kind: 'GoldBar', purity: '24K', currency: null, coinCode: null, buy: 6700, sell: 6730 },
  ],
  pricesAsOf: '2026-09-28T09:00:00Z',
  serverTime: '2026-09-28T09:00:00Z',
};

/** Colour alone does not say which way a price moved — an arrow does, for everyone. */
describe('TvBoard', () => {
  it('marks a price that went up with ▲ and one that went down with ▼', async () => {
    await TestBed.configureTestingModule({ imports: [TvBoard], providers: [provideTranslocoTesting()] }).compileComponents();
    const fixture = TestBed.createComponent(TvBoard);
    fixture.componentRef.setInput('board', board);
    fixture.componentRef.setInput('stale', false);
    fixture.componentRef.setInput('clock', new Date('2026-09-28T09:00:00Z'));
    fixture.componentRef.setInput('moves', new Map([['BAR:24', { buy: 1, sell: -1 }]]));
    fixture.detectChanges();

    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('.tv-buy .tv-move')?.textContent).toBe('▲');
    expect(el.querySelector('.tv-sell .tv-move')?.textContent).toBe('▼');
  });
});
```

(`PriceScreenDto` alan adlarını `core/api/models/priceScreenDto.ts`'e göre düzelt.)

`tv-pairing.spec.ts`'e (dosyanın `beforeEach`'indeki `fixture`, `openPriceScreenPairing`, `completePriceScreenPairing` ve sahte saatle):

```ts
  /** A TV nobody pairs — removed, or its setup abandoned — must not ask the server for months. */
  it('stops asking after half an hour unpaired, and starts again on a touch', async () => {
    await vi.advanceTimersByTimeAsync(30 * 60_000);
    const asked = completePriceScreenPairing.mock.calls.length;

    await vi.advanceTimersByTimeAsync(10 * 60_000);
    expect(completePriceScreenPairing.mock.calls.length).toBe(asked);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).not.toContain('111 111');

    document.dispatchEvent(new PointerEvent('pointerdown'));
    await vi.advanceTimersByTimeAsync(4_000);

    expect(openPriceScreenPairing).toHaveBeenCalledTimes(2);
    expect(completePriceScreenPairing.mock.calls.length).toBeGreaterThan(asked);
  });
```

Run: `cd src/angular; npx ng test --watch=false --include=src/app/features/price-screens`
Expected: yeni testler FAIL (`turkey-time` yok, `.tv-move` yok, susma yok; UTC gün testi FAIL).

- [ ] **Step 2: Uygula**

`turkey-time.ts`:

```ts
import type { DatePipeConfig } from '@angular/common';

/**
 * The shop's clock. Turkey keeps +03:00 all year, and the backend counts the shop's day in Istanbul — so a
 * TV whose box is set to another zone must not move the board's clock, its "since" line or its nightly reload.
 */
export const TURKEY_OFFSET = '+0300';
const TURKEY_OFFSET_MS = 3 * 60 * 60_000;

/** For every DatePipe on the TV. */
export const TV_DATE_OPTIONS: DatePipeConfig = { timezone: TURKEY_OFFSET };

/** The calendar day in Turkey, as `yyyy-mm-dd`. */
export function turkeyDay(at: Date): string {
  return new Date(at.getTime() + TURKEY_OFFSET_MS).toISOString().slice(0, 10);
}

/** The next moment it is `hour`:00 in Turkey, strictly after `now`. */
export function nextTurkeyHour(now: number, hour: number): number {
  const local = new Date(now + TURKEY_OFFSET_MS);
  local.setUTCHours(hour, 0, 0, 0);
  let next = local.getTime() - TURKEY_OFFSET_MS;
  if (next <= now) next += 24 * 60 * 60_000;
  return next;
}
```

`price-screen-rows.ts`:

```ts
import { turkeyDay } from './tv/turkey-time';

/** "Since 23:55" the same shop day; "since Friday 23:55" once the day has turned — counted in Turkey. */
export function sinceFormat(at: Date, now: Date): 'HH:mm' | 'EEEE HH:mm' {
  return turkeyDay(at) === turkeyDay(now) ? 'HH:mm' : 'EEEE HH:mm';
}
```

`tv-screen.ts`:

```ts
import { DATE_PIPE_DEFAULT_OPTIONS, DOCUMENT } from '@angular/common';
import { nextTurkeyHour, TV_DATE_OPTIONS } from './turkey-time';
// …
  providers: [ScreenConnection, { provide: DATE_PIPE_DEFAULT_OPTIONS, useValue: TV_DATE_OPTIONS }],
// …
  private reloadNightly(): ReturnType<typeof setTimeout> {
    return setTimeout(
      () => this.document.defaultView?.location.reload(),
      nextTurkeyHour(Date.now(), NIGHTLY_RELOAD_HOUR) - Date.now(),
    );
  }
```

`tv-board.html` — her fiyat hücresinde sayıdan önce:

```html
                @if (move?.buy === 1) {
                  <span class="tv-move" aria-hidden="true">▲</span>
                } @else if (move?.buy === -1) {
                  <span class="tv-move" aria-hidden="true">▼</span>
                }
```

(`tv-sell` hücresinde `move?.sell` ile aynısı.)

`tv-board.css`:

```css
.tv-price {
  position: relative;
}

/* The arrow sits in the gap before the figure, so a moving price never widens its column. */
.tv-move {
  position: absolute;
  right: 100%;
  margin-right: 0.2em;
  font-size: 0.55em;
  line-height: 1;
  top: 50%;
  transform: translateY(-50%);
}
```

`tv-pairing.ts`:

```ts
/** Half an hour — three codes — and then an unpaired TV stops asking until someone touches it. */
const GIVE_UP_MS = 30 * 60_000;

@Component({
  // …
  host: {
    '(document:keydown)': 'wake()',
    '(document:pointerdown)': 'wake()',
  },
})
export class TvPairing {
  // …
  protected readonly asleep = signal(false);
  private poll?: ReturnType<typeof setInterval>;
  private giveUp?: ReturnType<typeof setTimeout>;

  constructor() {
    this.begin();
    inject(DestroyRef).onDestroy(() => this.halt());
  }

  protected wake(): void {
    if (!this.asleep()) return;
    this.asleep.set(false);
    this.begin();
  }

  private begin(): void {
    void this.open();
    this.poll = setInterval(() => void this.ask(), POLL_MS);
    this.giveUp = setTimeout(() => this.sleep(), GIVE_UP_MS);
  }

  private sleep(): void {
    this.halt();
    this.ticket.set(null);
    this.asleep.set(true);
  }

  private halt(): void {
    clearInterval(this.poll);
    clearTimeout(this.giveUp);
  }
```

Mevcut `poll()` metodunun adını `ask()` yap (alan adıyla çakışmasın).

`tv-pairing.html` — `<section>` içeriğini `@if (asleep()) { … } @else { …mevcut içerik… }` ile sar:

```html
  @if (asleep()) {
    <h1 class="text-color text-[4.2vh] font-semibold">{{ t('priceScreen.pair.idleTitle') }}</h1>
    <p class="text-muted-color max-w-[60ch] text-[2.6vh] leading-relaxed">
      {{ t('priceScreen.pair.idleHint') }}
    </p>
  } @else {
    <!-- mevcut başlık, adım, kod ve adres -->
  }
```

i18n (üç dosya, düz anahtarlar, alfabetik yere):

| Anahtar | tr-TR | en-US | de-DE |
| --- | --- | --- | --- |
| `priceScreen.pair.idleTitle` | Bu ekran bir mağazaya bağlı değil | This screen is not connected to a shop | Dieser Bildschirm ist mit keinem Geschäft verbunden |
| `priceScreen.pair.idleHint` | Yeni kod almak için ekrana dokunun veya sayfayı yenileyin. | Touch the screen or reload the page for a new code. | Tippen Sie auf den Bildschirm oder laden Sie die Seite neu, um einen neuen Code zu erhalten. |
| `priceScreen.inactive.title` | Fiyat ekranı şu an kullanılamıyor | The price screen is unavailable right now | Der Preisbildschirm ist gerade nicht verfügbar |
| `priceScreen.inactive.detail` | Güncel fiyatlar için lütfen sorunuz. | Please ask for today's prices. | Bitte fragen Sie nach den aktuellen Preisen. |

- [ ] **Step 3: Yeşili gör**

Run: `cd src/angular; npx ng test --watch=false --include=src/app/features/price-screens; npm run lint`
Expected: hepsi geçer, lint temiz.

- [ ] **Step 4: Commit**

```bash
git add src/angular/src/app/features/price-screens src/angular/public/assets/i18n
git commit -m "feat(price-screens): Turkey time on the TV, arrows on a move, an unpaired TV falls quiet, a neutral pause"
```

---

### Görev 12: Değerleme ayarları — döviz önizlemesi ve temizlikler

**Files:**
- Modify: `src/angular/src/app/features/admin/valuation-settings/valuation-settings.ts` (`currencyRows`, `cashRates`, yorum taşıma)
- Modify: `src/angular/src/app/features/admin/valuation-settings/valuation-settings.html:445-450`
- Modify: `src/angular/src/app/features/admin/valuation-settings/valuation-settings.spec.ts`
- Modify: `src/backend/Application/ValuationSettings/SaveSettings/SaveValuationSettingsCommandValidator.cs:193-197`
- Modify: `src/angular/src/app/features/price-screens/admin/price-screen-list.html:35-89`
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

**Interfaces:**
- Consumes: `ExchangeRatesService.getCashRate({ Currency })` → `CashRateDto { currency, bid, ask, asOf }` (Görev 10).

- [ ] **Step 1: Failing testi yaz**

`valuation-settings.spec.ts`'teki `render()`'ın `ExchangeRatesService` sahtesine ekle:

```ts
          getCashRate: ({ Currency }: { Currency: string }) =>
            of({ currency: Currency, bid: 48.961, ask: 49.041, asOf: '2026-09-29T09:00:00Z' }),
```

Test:

```ts
  /** The jeweler sees the kur a spread charges before saving it — "5" instead of "0,50" shows at once. */
  it('previews the kur each spread charges, as it is typed', async () => {
    const { fixture, sheet, text } = await render();

    sheet.currencyRates[0].sellMargin().value.set(0.3);
    sheet.currencyRates[0].buyMargin().value.set(0.2);
    fixture.detectChanges();

    // Market ask 49.041 + 0.30 and bid 48.961 − 0.20, in whichever separator the test locale writes.
    expect(text()).toMatch(/49[.,]34/);
    expect(text()).toMatch(/48[.,]76/);
  });
```

Run: `cd src/angular; npx ng test --watch=false --include=src/app/features/admin/valuation-settings`
Expected: FAIL (önizleme yok).

- [ ] **Step 2: Uygula**

`valuation-settings.ts`:

```ts
  /**
   * Each note's market kur, for the spread preview. Errors go quiet like the coin preview's: a shop can set a
   * spread with the feed down.
   */
  private readonly cashRates = rxResource({
    // The server's list, not the edit buffer: typing a spread must not refetch the kur on every key.
    params: () => (this.saved()?.currencyRates ?? []).map(({ currency }) => currency),
    stream: ({ params }) =>
      params.length === 0
        ? of([])
        : forkJoin(params.map((currency) => this.exchangeRates.getCashRate({ Currency: currency }))),
  });

  private readonly cashRateList = valueOr<CashRateDto[], CashRateDto[]>(this.cashRates, []);

  /**
   * One row per note, index-aligned with `currencyForm.currencyRates`: the kur the counter will charge at the
   * spread being typed — market bid less the buy spread, ask plus the sell spread.
   */
  protected readonly currencyRows = computed<CurrencyRow[]>(() => {
    const rates = this.cashRateList();
    const kur = (value: number | null): string | null =>
      value === null ? null : formatMoney(value, this.locale, 'TRY');

    return this.currencySheet().currencyRates.map((draft) => {
      const market = rates.find((rate) => rate.currency === draft.currency);
      const bid = market?.bid ?? null;
      const ask = market?.ask ?? null;

      return {
        buyKur: bid === null ? null : kur(bid - (draft.buyMargin ?? 0)),
        sellKur: ask === null ? null : kur(ask + (draft.sellMargin ?? 0)),
      };
    });
  });
```

`cashRateList`, `quoted` ile aynı desen: `valueOr` bir kez, alan olarak. Dosya sonuna:

```ts
/** What a note row shows under its name. */
interface CurrencyRow {
  readonly buyKur: string | null;
  readonly sellKur: string | null;
}
```

İmportlar: `forkJoin, of` (`rxjs`), `CashRateDto` (`@core/api/models`).

`valuation-settings.html` — döviz satırında `<span class="font-medium sm:pt-2">{{ t('settlementUnit.' + currency) }}</span>` yerine:

```html
                    @let preview = currencyRows()[$index];
                    <div class="flex min-w-0 flex-col sm:pt-2">
                      <span class="font-medium">{{ t('settlementUnit.' + currency) }}</span>
                      <!-- The kur the counter will charge at the spread being typed, so a slipped digit shows before Kaydet. -->
                      @if (preview?.buyKur && preview?.sellKur) {
                        <span class="text-muted-color text-sm tabular-nums">
                          {{ t('valuationSettings.coinBuyPrice') }} {{ preview?.buyKur }} /
                          {{ t('valuationSettings.coinSellPrice') }} {{ preview?.sellKur }}
                        </span>
                      } @else {
                        <span class="text-muted-color text-sm">{{ t('valuationSettings.noCashRate') }}</span>
                      }
                    </div>
```

i18n `valuationSettings.noCashRate`: tr "Kur yok", en "No rate", de "Kein Kurs".

`valuation-settings.ts` — "The bounds a has fiyatı carries…" yorumunu `spreadMarginRules`'un üstünden `gramPriceRules`'un üstüne taşı.

`SaveValuationSettingsCommandValidator.cs`:

```csharp
    /// A ceiling on a note's spread, in lira — a guard against the missing decimal point (30 for 0,30), not a
    /// price policy: a dollar trades around 49 (2026-09), and a spread of 10 is already a fifth of it. The
    /// settings page previews the resulting kur, which is what catches the slipped digit (5 for 0,50).
```

`price-screen-list.html` — `<ul>…@empty {…}</ul>` yapısını:

```html
    @if (screens().length > 0) {
      <ul class="flex flex-col gap-2">
        @for (screen of screens(); track screen.id) {
          <!-- mevcut <li> içeriği aynen -->
        }
      </ul>
    } @else {
      <app-empty-state framed icon="pi pi-desktop" [title]="t('priceScreens.none')" [message]="t('priceScreens.noneHint')">
        <!-- mevcut buton aynen -->
      </app-empty-state>
    }
```

- [ ] **Step 3: Yeşili gör**

Run: `cd src/angular; npx ng test --watch=false; npm run lint; npm run build`
Expected: hepsi geçer, lint temiz, build başarılı.
Run: `dotnet build src/backend/Api`
Expected: 0 hata.

- [ ] **Step 4: Commit**

```bash
git add src/angular src/backend/Application/ValuationSettings
git commit -m "feat(valuation): preview the kur a note's spread charges; tidy the price-screen list"
```

---

### Görev 13: Dokümanlar

**Files:**
- Modify: `docs/price-screens/PRICE-SCREENS.md`
- Modify: `docs/platform/SSE-SCALING.md` (§ "The Price-Screen Stream — No Bus")
- Modify: `docs/platform/CACHE-SYSTEM.md`
- Modify: `src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md` (§ "Why 20 and not 15", yapılandırma tablosu, önbellek)
- Modify: `docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md` (§ "Değişmeyecek kurallar")

- [ ] **Step 1: Yaz**

- **PRICE-SCREENS.md:**
  - "How the parts fit" şemasına `RateFeedWatcher → RateFeed → PriceScreenStream` hattı eklenir.
  - Kurallara şunlar girer:
    - "Caches key on versions, never delete": kur sürümü, kopya damgası, marj sürümü ve nedeni (yarış).
    - Akış: sinyal ya da 5 sn yedek.
    - Touch 1 dk, çevrimiçi 2 dk.
    - Türkiye saati.
    - TL dışı ekranda nakit satırı yok.
  - Tuzaklara şunlar girer:
    - "One server": sürümler, eşleştirme kodları.
    - Eşleştirme sınırları (kod açma adres başına 10/dk, kod girme kullanıcı başına 10/dk, "complete" genel sınırda).
    - 30 dk susma.
    - 1 dk'lık tekrar toplama.
  - "Deliberately not built": SQL bildirimi ve "Gecikmeli" etiketi, gerekçeleriyle.
- **SSE-SCALING.md:** "No Bus" başlığı "The Price-Screen Stream — a watcher, not a bus" olur. Metin şunu söyler: 1 sn'lik `MAX(Id)`, süreç içi `RateFeed`, 5 sn yedek. İkinci sunucunun kendi gözcüsüyle çalıştığı, sürümlerin sunucular arası yayılmadığı, dolayısıyla marj önbelleğinin ikinci sunucuda 1 saate kadar eski kalabileceği tuzak olarak yazılır.
- **CACHE-SYSTEM.md:** Yeni bölüm "Versioned keys": kur kopyası `exchange-rate-snapshot:{feed}`, marjlar `tenant-rates:{day}:{version}`, fiyat tablosu `price-screen-quotes:{currency}:{stamp}:{version}`. Kural: silme mantıksal olduğu için para ya da canlı fiyat taşıyan önbellek silinmez, sürümlenir. Eski "manual screen caches" satırları güncellenir.
- **EXCHANGE-RATE-SERVICE.md:**
  - "Why 20 and not 15" paragrafına 2026-09-22→29 ölçümü eklenir: hafta sonu 30 sn aralık; mağaza saatlerinde 2 dk'yı aşan boşluk yok; en uzun gece boşluğu ~17 dk. 20 dk'nın bugünkü gerekçesi kısa kesintileri örtmek.
  - Tabloya `SnapshotCacheTtlSeconds` için "fallback when the watcher is not running" notu düşülür.
  - Kopya anahtarının besleme sürümünü taşıdığı yazılır.
- **EXCHANGE-RATE-CONTRACT.md**, "Fiyat değişmediyse yeni satır atılmayabilir" kuralının altına: "**Fiyat değiştiğinde her zaman yeni satır yazılır; mevcut satırın fiyatı yerinde güncellenmez.** Uygulamanın gözcüsü (`RateFeedWatcher`) yeni `Id`'yi fiyat değişikliği sayar; yerinde güncellenen bir fiyat TV'ye ancak 5 sn'lik yedekle, ~10 sn'de ulaşır."

- [ ] **Step 2: Kontrol et**

Run: `grep -rn "Tick\b\|3 s\|every 3 s\|3-second\|TouchEvery = 5" docs src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md`
Expected: fiyat ekranına ait eski ifade kalmamış.

- [ ] **Step 3: Commit**

```bash
git add docs src/backend/Infrastructure/Services/ExchangeRates/EXCHANGE-RATE-SERVICE.md
git commit -m "docs(price-screens): the rate watcher, versioned caches, pairing budgets and this week's feed measurements"
```

---

### Görev 14: Doğrulama — uçtan uca, yük, tarayıcı, tam paket

**Files:**
- Create: `tools/load-tests/price-screen-latency.mjs` (ölçüm aracı)
- Modify: `tools/load-tests/README.md` (gecikme ölçümü)

- [ ] **Step 1: Tam paket**

Run: `dotnet build src/backend/Api; dotnet test src/backend/Tests`
Expected: 0 hata; test çıktısında Failed 0, **Skipped 0** (Docker açık).
Run: `cd src/angular; npm run lint; npm run build; npx ng test --watch=false`
Expected: temiz, başarılı, yeşil.

- [ ] **Step 2: Gecikme ölçüm aracını yaz**

`tools/load-tests/price-screen-latency.mjs`:
- Mevcut `price-screen-streams.mjs`'teki giriş ve eşleştirme akışıyla bir TV eşleştirir, sonra akışı açar (`GET /api/PriceScreens/screen/stream`).
- `sqlcmd` ile yerel KuyumSmartTest'e `HAS_ALTIN` için bir önceki satırdan +1,000 farklı yeni bir satır ekler (`INSERT INTO dbo.ExchangeRates (Provider, CurrencyCode, BuyingPrice, SellingPrice, RateDate, QueryDate, SourceSymbol) VALUES (1, N'HAS_ALTIN', …, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET(), N'ALTIN')`).
- Ekleme anından ilk `board` olayına kadar geçen süreyi ölçer.
- Bunu 20 kez yapar (her seferinde 6 sn arayla) ve p50/p95/max yazar. Sonunda ekranı siler.
- Bağlantı dizesini `src/backend/Api/.env`'deki `ConnectionStrings__TestConnection`'dan okur ve hiçbir yere basmaz.

**Önemli:** Bu adım yalnız **Test** veritabanına yazar; `ProdConnection`'a asla dokunmaz. Araç, bağlantıdaki veritabanı adı `KuyumSmartTest` değilse çıkar.

- [ ] **Step 3: Uçtan uca gecikmeyi ölç**

Terminal 1: `cd src/backend/Api && dotnet run` (launch profile, Development). Terminal 2: `node tools/load-tests/price-screen-latency.mjs`
Expected: p95 ≤ 1500 ms. Değilse sebebini bul (gözcü çalışıyor mu, akış sinyali alıyor mu), düzelt, yeniden ölç.

- [ ] **Step 4: Eşleştirme sınırlarını gerçek HTTP ile ölç**

Terminal 2'de (PowerShell):

```powershell
1..11 | ForEach-Object { (Invoke-WebRequest -Method Post -Uri http://localhost:5122/api/PriceScreens/screen/pairing -SkipHttpErrorCheck).StatusCode }
```

Expected: ilk 10 → 200, 11. → 429. Ardından tek bir kodla 20 kez `complete` → hiçbiri 429 değil. Yönetici oturumuyla 11 yanlış kod girişi → 11. → 429.

- [ ] **Step 5: Yük**

`node tools/load-tests/price-screen-streams.mjs --count 300 --minutes 10`. EF log'undaki `Executed DbCommand` satırları README'deki gibi dakika dakika sayılır.

Expected: 0 hata, 300/300 açık. DB komutları:

| Kalem | Beklenen |
| --- | --- |
| Gözcü | ~60/dk |
| Kur kopyası | ≤ ~15/dk |
| Touch | ~300/dk (300 TV × 1/dk) |
| Marj okuması | ~0 |

Toplamın dökümü raporlanır; önceki ölçüm 148/dk'ydı.

- [ ] **Step 6: Tarayıcı**

Playwright ile:
- **TV, 1920×1080 ve 1080×1920:** Eşleşmiş tahta açılır. Test DB'ye bir satır eklenir; ▲/▼ ok işaretinin sütunu genişletmeden göründüğü ekran görüntüsüyle doğrulanır. Mümkünse tarayıcı saat dilimi `UTC` taklit edilir (`browser_run_code_unsafe` ile `timezoneId: 'UTC'` bağlamı); ekran saati yine Türkiye saatini göstermeli.
- **Eşleşmemiş TV:** Susma ekranı doğrulanır. Sahte saat kullanılamıyorsa bileşen testi yeterli sayılır ve bu rapora yazılır.
- **Yönetim, 375×667 ve 1280:** Değerleme Ayarları'nda döviz farkına 5 yazılır; önizlemede satışın ~54 TL olduğu görülür, kaydetmeden çıkılır.

- [ ] **Step 7: Raporla ve commit**

```bash
git add tools/load-tests
git commit -m "test(price-screens): measure rate-to-screen latency end to end"
```

Ölçüm sonuçları (p50/p95, DB komut dökümü, 429 sayıları, ekran görüntüleri) kullanıcıya rapor edilir.
