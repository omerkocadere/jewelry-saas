namespace KuyumSmart.Domain.Marketplace;

/// <summary>
/// Domain errors for the marketplace orders module (ikas today).
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
/// <remarks>
/// None of these is a 401. The frontend reads any 401 as "your session ended" and signs the user out — a tenant's
/// ikas credentials being refused is not that, so a refusal from ikas is a 409 the screen explains.
/// </remarks>
public static class MarketplaceErrors
{
    // ─── Access ───────────────────────────────────────────────────────────────
    public static readonly Error ModuleNotEnabled = Error.Forbidden(
        "Marketplace.Access.ModuleNotEnabled",
        "Marketplace orders are not enabled for this tenant's subscription plan."
    );

    // ─── Connection ───────────────────────────────────────────────────────────
    public static readonly Error NotConnected = Error.Conflict(
        "Marketplace.Ikas.NotConnected",
        "No ikas store is connected yet."
    );

    /// <summary>ikas refused the credentials typed on the connect form — nothing was saved.</summary>
    public static readonly Error InvalidCredentials = Error.Problem(
        "Marketplace.Ikas.InvalidCredentials",
        "ikas did not accept this client ID and secret."
    );

    /// <summary>
    /// ikas accepted the credentials typed on the connect form but refused the app the one order read after them — an
    /// app not given access to orders in the ikas admin panel. Nothing was saved.
    /// </summary>
    public static readonly Error OrdersNotReadable = Error.Problem(
        "Marketplace.Ikas.OrdersNotReadable",
        "ikas accepted this client ID and secret, but the app may not read orders."
    );

    /// <summary>The stored credentials stopped working — revoked or regenerated in ikas.</summary>
    public static readonly Error CredentialsRejected = Error.Conflict(
        "Marketplace.Ikas.CredentialsRejected",
        "ikas no longer accepts the saved credentials. Reconnect the store."
    );

    /// <summary>
    /// The stored secret will not open under this server's key — a database restored from another
    /// environment, or a rotated key. The tenant reconnects; nothing is wrong with ikas.
    /// </summary>
    public static readonly Error CredentialsUnreadable = Error.Conflict(
        "Marketplace.Ikas.CredentialsUnreadable",
        "The saved ikas credentials cannot be read on this server. Reconnect the store."
    );

    // ─── Calling ikas ─────────────────────────────────────────────────────────
    /// <summary>ikas throttled us (50 requests per 10 seconds). Retrying at once would only feed its error-rate block.</summary>
    public static readonly Error RateLimited = Error.ServiceUnavailable(
        "Marketplace.Ikas.RateLimited",
        "ikas is receiving too many requests. Try again in a few seconds."
    );

    public static readonly Error Unavailable = Error.ServiceUnavailable(
        "Marketplace.Ikas.Unavailable",
        "ikas could not be reached. Try again shortly."
    );

    /// <summary>ikas rejected the request itself — a query this server built. A bug on our side, never retried.</summary>
    public static readonly Error RequestRejected = Error.Failure(
        "Marketplace.Ikas.RequestRejected",
        "ikas rejected the request."
    );

    // ─── Orders ───────────────────────────────────────────────────────────────
    public static readonly Error OrderNotFound = Error.NotFound(
        "Marketplace.Ikas.OrderNotFound",
        "The order was not found in ikas."
    );

    public static readonly Error InvoiceNotFound = Error.NotFound(
        "Marketplace.Ikas.InvoiceNotFound",
        "The invoice was not found on this order."
    );

    /// <summary>The invoice exists but ikas handed back no usable PDF for it.</summary>
    public static readonly Error InvoiceFileUnavailable = Error.NotFound(
        "Marketplace.Ikas.InvoiceFileUnavailable",
        "ikas has no downloadable file for this invoice."
    );
}
