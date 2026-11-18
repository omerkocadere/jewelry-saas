using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// Where ikas lives and how long to trust what it hands out. Bound from the <c>"Ikas"</c> section; the defaults
/// are the production endpoints, verified against a live store on 2026-09-30. Credentials are not here — each
/// tenant brings its own, stored encrypted per tenant.
/// </summary>
public sealed class IkasOptions : IValidatableObject
{
    public const string SectionName = "Ikas";

    /// <summary>The OAuth client-credentials endpoint. The shared host works for every store; no subdomain needed.</summary>
    [Required, Url]
    public string TokenUrl { get; init; } = "https://api.myikas.com/api/admin/oauth/token";

    /// <summary>The Admin GraphQL endpoint (v2). The store is identified by the token, not the URL.</summary>
    [Required, Url]
    public string GraphQlUrl { get; init; } = "https://api.myikas.com/api/v2/admin/graphql";

    /// <summary>
    /// Per-request timeout. The jeweler is waiting at the counter: a slow ikas should become a "try again"
    /// message, not a spinner.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:02", "00:02:00")]
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long a tenant's access token is reused. ikas issues them for four hours (<c>expires_in: 14400</c>); ten
    /// minutes short of that, so a token never dies mid-use. If ikas ever shortens it, <c>LOGIN_REQUIRED</c>
    /// refreshes the token once and the call goes through.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "04:00:00")]
    public TimeSpan TokenLifetime { get; init; } = TimeSpan.FromMinutes(230);

    /// <summary>
    /// How long a search's ranked matches answer its later pages. A search is read whole to be ranked — up to ten ikas
    /// calls — and ikas allows an app 50 calls in ten seconds, so each page after the first is cut from that reading
    /// rather than reading it all again. The first page always reads ikas: it is the question asked, or a refresh.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:30", "00:30:00")]
    public TimeSpan SearchLifetime { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Hosts an invoice URL handed back by <c>downloadOrderInvoice</c> may point at, matched on the host's suffix.
    /// Anything else is refused rather than fetched: the server would otherwise follow a URL someone else chose.
    /// </summary>
    [MinLength(1)]
    public string[] InvoiceHostSuffixes { get; init; } = ["myikas.com", "ikas.com", "ikas.net", "ikasapps.com"];

    /// <summary>Largest invoice PDF accepted. A real one is tens of kilobytes.</summary>
    [Range(1024, 50 * 1024 * 1024)]
    public int MaxInvoiceBytes { get; init; } = 10 * 1024 * 1024;

    /// <summary>
    /// The most calls one tenant's app makes in any <see cref="CallWindow"/> (<see cref="IkasCallBudget"/>). ikas
    /// allows 50 in ten seconds and refuses the rest with a 429 that counts toward the error rate at which it blocks
    /// the app for an hour; 40 leaves room for a call that ikas's window and this one place on different sides of an
    /// edge.
    /// </summary>
    [Range(2, 50)]
    public int CallBudget { get; init; } = 40;

    /// <summary>
    /// Of <see cref="CallBudget"/>, how many may go out at once; the rest are spread across the window. A broad search of
    /// several words and its counts are about twenty-two calls together, nearly all of them at once.
    /// </summary>
    [Range(1, 49)]
    public int CallBurst { get; init; } = 20;

    /// <summary>The window <see cref="CallBudget"/> is counted over — ikas's own.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:01:00")]
    public TimeSpan CallWindow { get; init; } = TimeSpan.FromSeconds(10);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CallBurst >= CallBudget)
            yield return new ValidationResult(
                $"Ikas:CallBurst ({CallBurst}) must be below Ikas:CallBudget ({CallBudget}): the burst is the part of the "
                    + "budget that goes out at once, and the rest is what refills it.",
                [nameof(CallBurst), nameof(CallBudget)]
            );
    }
}
