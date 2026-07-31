namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// The jewelry product family a render job is for. Drives the type-specific identity-preservation clause in the
/// render prompt (JewelryIdentityRules.IdentityLock). <see cref="Unknown"/> composes with type-neutral safe
/// wording, so a missing type never blocks or degrades a render into a wrong guess. Pendant/Chain are
/// deliberately NOT separate members — they preserve like a necklace (chain + clasp + pendant); split only if
/// real renders prove they need different rules.
/// </summary>
public enum JewelryType
{
    /// <summary>Type not known — compose with type-neutral safe wording.</summary>
    Unknown = 0,

    /// <summary>Ring — the identity lock preserves the prong setting and the band's exact shape and thickness.</summary>
    Ring = 1,

    /// <summary>Necklace family (incl. pendant/chain) — the lock preserves the chain links, clasp and pendant.</summary>
    Necklace = 2,

    /// <summary>Earrings — the lock keeps the pair identical to each other.</summary>
    Earring = 3,

    /// <summary>Bracelet/bangle — the lock preserves the clasp and links.</summary>
    Bracelet = 4,

    /// <summary>Multi-piece set — the lock keeps every piece's identity exact.</summary>
    Set = 5,
}
