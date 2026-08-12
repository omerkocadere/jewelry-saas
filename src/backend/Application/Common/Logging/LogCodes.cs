namespace KuyumSmart.Application.Common.Logging;

/// <summary>
/// Short event-type codes embedded as a structured <c>LogCode</c> property in key log entries.
/// Serilog forwards them as named properties; any structured sink (Loki, Seq, Elasticsearch)
/// can filter on them as indexed fields:
/// <code>
/// Loki:  {service_name="kuyumsmart-api"} | json | LogCode = "ZPLG"
/// Seq:   LogCode = "ZPLG"
/// </code>
/// </summary>
public static class LogCodes
{
    // ── Products ──────────────────────────────────────────────
    /// <summary>Product created successfully.</summary>
    public const string ProductCreated = "PROD-CREATE";

    /// <summary>Product creation rolled back because its images could not be stored.</summary>
    public const string ProductCreateRolledBack = "PROD-CREATE-FAIL";

    /// <summary>Product sold (inventory stock decremented).</summary>
    public const string ProductSold = "PROD-SOLD";

    // ── Labels ────────────────────────────────────────────────
    /// <summary>ZPL label batch generated.</summary>
    public const string ZplGenerated = "ZPLG";

    // ── Authentication ────────────────────────────────────────
    /// <summary>Login succeeded.</summary>
    public const string LoginOk = "AUTH-OK";

    /// <summary>Login failed (bad password / user not found / locked out).</summary>
    public const string LoginFail = "AUTH-FAIL";

    /// <summary>SuperAdmin impersonation session started.</summary>
    public const string ImpersonateStart = "IMP-START";

    /// <summary>Impersonation session exited; original session restored.</summary>
    public const string ImpersonateEnd = "IMP-END";

    // ── S3 / Image storage ────────────────────────────────────
    /// <summary>One product image uploaded (always every <c>ProductImageVariant</c>). Use as a per-image counter.</summary>
    public const string S3UploadOk = "S3-OK";

    /// <summary>S3 upload or image processing failed.</summary>
    public const string S3UploadFail = "S3-FAIL";

    // ── Subscription enforcement ──────────────────────────────
    /// <summary>Suspended tenant attempted a write operation.</summary>
    public const string SubWriteBlocked = "SUB-WRITE";

    /// <summary>Inactive subscription; access denied.</summary>
    public const string SubInactive = "SUB-INACTIVE";

    // ── System ────────────────────────────────────────────────
    /// <summary>Unhandled exception reached the global exception handler.</summary>
    public const string UnhandledException = "EXC";
}
