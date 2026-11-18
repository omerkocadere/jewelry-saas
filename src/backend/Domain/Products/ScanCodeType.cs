namespace KuyumSmart.Domain.Products;

/// <summary>
/// How far a scan lookup may reach. Not how the value is spelled — every mode resolves a ShortCode,
/// a CustomBarcode and a product Code alike.
/// </summary>
/// <remarks>
/// A ShortCode carries the tenant inside it, so it is the one kind of code that <i>can</i> be
/// resolved outside the caller's own catalogue. That is a feature of exactly one screen and a leak
/// everywhere else, which is why the safe reach is the default and the wide one has to be asked for.
/// </remarks>
public enum ScanCodeType
{
    /// <summary>
    /// Only this tenant's own stock. The default, and what every authenticated screen wants.
    /// </summary>
    /// <remarks>
    /// A till, a transfer request and a stock list are all asking "which of <i>my</i> pieces is
    /// this". Another tenant's ring is not an answer any of them can use — it cannot be sold,
    /// transferred or counted — so fetching it at all only puts a stranger's catalogue on a
    /// jeweler's screen. A ShortCode still takes the PK seek when it decodes to this tenant.
    /// </remarks>
    OwnTenant,

    /// <summary>
    /// Any tenant's publicly visible product, by ShortCode.
    /// </summary>
    /// <remarks>
    /// The public product page (<c>/p/{shortCode}</c>) and nothing else: a customer pointing a phone
    /// at a label in a window has no session and no tenant, and the whole point is that the label
    /// resolves. Visibility is still gated — a non-owner reaches only an Active or Sold product that
    /// is <c>IsPublic</c> under a tenant that allows public products, with confidential fields
    /// nulled.
    /// </remarks>
    AnyTenant,
}
