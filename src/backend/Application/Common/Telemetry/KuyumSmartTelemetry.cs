using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace KuyumSmart.Application.Common.Telemetry;

/// <summary>
/// Centralized OpenTelemetry primitives for KuyumSmart domain instrumentation.
/// </summary>
/// <remarks>
/// Source/meter names are exposed so the API layer's OTel pipeline can register them
/// via <c>AddSource("KuyumSmart.*")</c> / <c>AddMeter("KuyumSmart.*")</c>.
/// <para>
/// Tag cardinality contract: <c>tenant_id</c> is allowed as a metric tag (low-cardinality).
/// Never tag metrics with high-cardinality fields (user_id, product_id, request_id) — those
/// belong on trace span attributes only.
/// </para>
/// </remarks>
public static class KuyumSmartTelemetry
{
    public const string SourceNamePrefix = "KuyumSmart";
    public const string ActivitySourceName = "KuyumSmart.Application";
    public const string MeterName = "KuyumSmart.Application";

    private static readonly string Version =
        typeof(KuyumSmartTelemetry).Assembly.GetName().Version?.ToString() ?? "0.0.0";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName, Version);

    public static readonly Meter Meter = new(MeterName, Version);

    public static class Metrics
    {
        public static readonly Counter<int> ProductsCreated = Meter.CreateCounter<int>(
            name: "kuyumsmart.products.created",
            unit: "{product}",
            description: "Total number of products created."
        );

        public static readonly Counter<int> ImagesUploaded = Meter.CreateCounter<int>(
            name: "kuyumsmart.images.uploaded",
            unit: "{image}",
            description: "Total number of product images successfully uploaded."
        );

        public static readonly Counter<int> ProductsSold = Meter.CreateCounter<int>(
            name: "kuyumsmart.products.sold",
            unit: "{product}",
            description: "Total number of products marked as sold."
        );

        public static readonly Counter<int> UserLogins = Meter.CreateCounter<int>(
            name: "kuyumsmart.users.logins",
            unit: "{login}",
            description: "Total number of successful user logins."
        );

        public static readonly Counter<int> SubscriptionsCancelled = Meter.CreateCounter<int>(
            name: "kuyumsmart.subscriptions.cancelled",
            unit: "{subscription}",
            description: "Total number of subscriptions scheduled for cancellation."
        );

        public static readonly Counter<int> PdfLabelsGenerated = Meter.CreateCounter<int>(
            name: "kuyumsmart.labels.pdf.generated",
            unit: "{label}",
            description: "Total number of PDF product labels generated."
        );

        public static readonly Counter<int> ZplLabelsGenerated = Meter.CreateCounter<int>(
            name: "kuyumsmart.labels.zpl.generated",
            unit: "{label}",
            description: "Total number of ZPL product labels generated for direct Zebra printer output."
        );

        /// <summary>
        /// Incremented each time <c>BusinessMetricsService.RefreshAsync</c> throws an exception.
        /// A rising value indicates gauges are serving stale data and the DB may be unreachable.
        /// Alert on: <c>increase(kuyumsmart_metrics_refresh_failures_total[5m]) &gt; 0</c>
        /// </summary>
        public static readonly Counter<int> MetricsRefreshFailures = Meter.CreateCounter<int>(
            name: "kuyumsmart.metrics.refresh.failures",
            unit: "{failure}",
            description: "Number of times BusinessMetricsService failed to refresh gauge snapshots. A non-zero rate means gauges are stale."
        );

        /// <summary>
        /// Incremented for each stored object that failed to delete (orphaned in object storage). Orphans are
        /// cost-only (no data-integrity risk) and are NOT actively reclaimed; this counter is the signal to act.
        /// Tagged by <see cref="Tags.Source"/> ("product" | "aistudio").
        /// Alert on: <c>increase(kuyumsmart_storage_deletions_failed_total[1h]) &gt; N</c>.
        /// </summary>
        public static readonly Counter<int> StorageDeletionsFailed = Meter.CreateCounter<int>(
            name: "kuyumsmart.storage.deletions.failed",
            unit: "{object}",
            description: "Number of stored objects that failed to delete (orphaned in object storage), tagged by source."
        );
    }

    public static class Tags
    {
        public const string TenantId = "tenant_id";
        public const string SubscriptionStatus = "subscription_status";

        /// <summary>Origin of a storage operation for low-cardinality metric splitting: "product" | "aistudio".</summary>
        public const string Source = "source";
    }
}
