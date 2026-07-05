namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// The jewelry product family a render job is for. Drives type-aware presentation (a necklace drapes, a ring
/// stands angled), the type-specific identity-preservation clause and the anti-pattern guards — the playbook's
/// evidence-based defaults (AI-JEWELRY-IMAGE-PLAYBOOK.md §5.2). <see cref="Unknown"/> renders with type-neutral
/// safe wording, so a missing detection never blocks or degrades a render into a wrong guess.
/// Sources today: an optional user hint at create time; later phases add the free Category→type map on the
/// product path (Faz 4) and an optional cheap VLM classification on upload (config skeleton in AiStudioOptions).
/// Pendant/Chain are deliberately NOT separate members — they present like a necklace (drape); split only if
/// real renders prove they need different rules.
/// </summary>
public enum JewelryType
{
    /// <summary>Type not known — compose with type-neutral safe wording.</summary>
    Unknown = 0,

    /// <summary>Ring — presented upright/angled so the stone and band read (playbook: 6/22).</summary>
    Ring = 1,

    /// <summary>Necklace family (incl. pendant/chain) — natural drape (5/22); bust is an option, never the default (2/22).</summary>
    Necklace = 2,

    /// <summary>Earrings — symmetric pair, hanging (4/22) or flat (2/22); never a single lone piece.</summary>
    Earring = 3,

    /// <summary>Bracelet/bangle — natural oval/curved form with the clasp readable; never a flat rectangle.</summary>
    Bracelet = 4,

    /// <summary>Multi-piece set — orderly group, ≤3 pieces per composition (JCK), each piece's identity distinct.</summary>
    Set = 5,
}
