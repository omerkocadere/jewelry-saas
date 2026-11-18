using System.Reflection;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Stands in for the price feed until the real one exists: writes a captured Harem payload into
/// <see cref="ExchangeRate"/> on a tick, re-stamped to now.
/// </summary>
/// <remarks>
/// <para><b>A tick, not a one-shot seed.</b> <c>ExchangeRateService</c> only reads rows whose
/// <c>QueryDate</c> falls inside <see cref="ExchangeRateOptions.MaxRateAgeMinutes"/> — twenty minutes
/// by default, and 14400 in this repo's Development settings. Either way a single INSERT eventually
/// goes invisible and every product price and valuation starts failing with "gold rate unavailable",
/// hours after the change that appeared to cause it. So this keeps writing, the way the real provider
/// will.</para>
///
/// <para><b>Two guards, and both must pass.</b> The environment must be Development <i>and</i>
/// <see cref="ExchangeRateOptions.UseDevFeed"/> must be on. One guard is what you get away with until
/// somebody deploys with the wrong <c>ASPNETCORE_ENVIRONMENT</c> and a tenant starts pricing gold off a
/// captured file — with no way to tell from the reading that it is not live.</para>
///
/// <para>Prices carry a small deterministic wobble so a stalled feed is visible on screen as a figure
/// that has stopped moving. It is well inside <see cref="ExchangeRateOptions.MaxDeviationPercentage"/>,
/// so it cannot trip the anomaly detector it exists to exercise.</para>
///
/// <para>Rows are written under <see cref="Provider.Harem"/> because that is the provider the payload
/// came from and the one the read path prefers. Nothing here is tenant-scoped: rates are global.</para>
/// </remarks>
public sealed partial class DevExchangeRateFeedService(
    IDataScopeRunner scopes,
    IHostEnvironment environment,
    IOptions<ExchangeRateOptions> options,
    TimeProvider timeProvider,
    ILogger<DevExchangeRateFeedService> logger
) : BackgroundService
{
    /// <summary>
    /// Comfortably inside the five-minute freshness window, so a row is always fresh even if one tick
    /// is missed entirely.
    /// </summary>
    private static readonly TimeSpan TickInterval = TimeSpan.FromMinutes(1);

    /// <summary>±0.2%. Visible movement, nowhere near the 5% anomaly threshold.</summary>
    private const decimal WobbleAmplitude = 0.002m;

    private const string SampleResource =
        "KuyumSmart.Infrastructure.Services.ExchangeRates.DevData.harem-feed-sample.json";

    private int _tick;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!environment.IsDevelopment() || !options.Value.UseDevFeed)
            return;

        var payload = ReadSample();

        if (payload is null)
        {
            LogSampleMissing(logger, options.Value.DevFeedPath ?? SampleResource);
            return;
        }

        var quotes = HaremFeedMapper.Parse(payload);

        if (quotes.Count == 0)
        {
            LogSampleUnusable(logger);
            return;
        }

        LogStarted(logger, quotes.Count, TickInterval.TotalMinutes);

        // The first pass fills the whole anomaly baseline, not one row.
        //
        // Anomaly detection compares a new rate against the SnapshotRowsPerPair most-recent rows. A
        // database holding rows from an earlier feed at a different price level therefore rejects the
        // sample as Anomalous — correctly — until enough ticks have pushed those rows out of the
        // window. That is ten minutes of "gold rate unavailable" on a machine where nothing is wrong,
        // which is ten minutes of debugging the wrong thing.
        await WriteAsync(quotes, options.Value.SnapshotRowsPerPair, stoppingToken);

        using var timer = new PeriodicTimer(TickInterval, timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await WriteAsync(quotes, rows: 1, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Shutdown.
        }
    }

    private async Task WriteAsync(IReadOnlyList<FeedQuote> quotes, int rows, CancellationToken cancellationToken)
    {
        try
        {
            await scopes.InPlatformAsync(services =>
                AddRowsAsync(services.GetRequiredService<ApplicationDbContext>(), quotes, rows, cancellationToken)
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A transient database hiccup must not tear down the host.
            LogWriteFailed(logger, ex);
        }
    }

    private async Task AddRowsAsync(
        ApplicationDbContext context,
        IReadOnlyList<FeedQuote> quotes,
        int rows,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();

        for (var row = 0; row < rows; row++)
        {
            var wobble = 1m + (WobbleAmplitude * (decimal)Math.Sin(_tick++ / 6.0));

            foreach (var quote in quotes)
            {
                context.ExchangeRates.Add(
                    new ExchangeRate
                    {
                        Provider = Provider.Harem,
                        CurrencyCode = quote.CurrencyCode,
                        BuyingPrice = Round(quote.Bid * wobble),
                        SellingPrice = Round(quote.Ask * wobble),
                        // The capture's own timestamp is months old and would read as a provider
                        // that has gone quiet. Both dates are now: the row *is* as fresh as it
                        // claims to be.
                        RateDate = now,
                        QueryDate = now,
                        // The provider's own name for the row, carried through the mapper. This
                        // is the column that lets a symbol→code mapping be checked in the table
                        // rather than only in the mapper's source — see ExchangeRate.SourceSymbol.
                        SourceSymbol = quote.SourceSymbol,
                    }
                );
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Six decimals: a gram price in dollars is ~145, and silver in euros ~2.</summary>
    private static decimal Round(decimal value) => Math.Round(value, 6, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The capture, from an override path when one is configured and from the embedded copy otherwise.
    /// </summary>
    /// <remarks>
    /// The override is what lets a fresh capture be dropped in without a rebuild; the embedded copy is
    /// what makes the default case work with no setup at all.
    /// </remarks>
    private string? ReadSample()
    {
        var path = options.Value.DevFeedPath;

        if (!string.IsNullOrWhiteSpace(path))
            return File.Exists(path) ? File.ReadAllText(path) : null;

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(SampleResource);

        if (stream is null)
            return null;

        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }

    [LoggerMessage(
        LogLevel.Warning,
        "DEV EXCHANGE RATE FEED ACTIVE — {Count} pairs written every {Minutes} min from a captured file. These are NOT live prices."
    )]
    private static partial void LogStarted(ILogger logger, int count, double minutes);

    [LoggerMessage(LogLevel.Error, "Dev exchange-rate sample not found at {Source}. No rates will be written.")]
    private static partial void LogSampleMissing(ILogger logger, string source);

    [LoggerMessage(LogLevel.Error, "Dev exchange-rate sample parsed to no usable quotes. No rates will be written.")]
    private static partial void LogSampleUnusable(ILogger logger);

    [LoggerMessage(LogLevel.Error, "Dev exchange-rate feed tick failed")]
    private static partial void LogWriteFailed(ILogger logger, Exception exception);
}
