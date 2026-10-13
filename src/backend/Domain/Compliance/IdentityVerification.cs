using System.Linq.Expressions;

namespace KuyumSmart.Domain.Compliance;

/// <summary>One identification (kimlik tespiti): the card's identity as it was checked, the signature, the notice shown.</summary>
/// <remarks>
/// <para><b>Kept eight years from the last transaction</b> (md. 46). The card may change later; the snapshot is what
/// was checked that day.</para>
/// <para><b>Taken before the transaction, used by one.</b> md. 5/2: identification is completed before the transaction.
/// So the counter records it first and the fiş or the account entry then names it. Usable once, for its own card, and
/// only for a short while — a verification taken for a customer who walked off is not lying around for the next one.
/// "Once" is a conditional UPDATE inside the transaction that writes the document (<c>IdentificationGate.SpendAsync</c>):
/// a row this class held in memory could not tell two concurrent transactions apart.</para>
/// </remarks>
public class IdentityVerification : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    /// <summary>The card's identity fields as checked, JSON.</summary>
    public string Snapshot { get; set; } = string.Empty;

    public IdentificationMethod Method { get; set; }

    /// <summary>The drawn signature, or the photo of the signed form. Kept in the database (in Turkey) — never object storage.</summary>
    public byte[] Evidence { get; set; } = [];

    /// <summary><c>image/png</c>, <c>image/jpeg</c> or <c>application/pdf</c>.</summary>
    public string EvidenceContentType { get; set; } = string.Empty;

    /// <summary>A photo of the ID document's front, when the counter chose to take one — beside the evidence, never instead of
    /// it. <c>image/png</c>, <c>image/jpeg</c> or <c>application/pdf</c>, like the evidence. Kept in the database.</summary>
    public byte[]? DocumentFront { get; set; }

    public string? DocumentFrontContentType { get; set; }

    /// <summary>A photo of the ID document's back: see <see cref="DocumentFront"/>.</summary>
    public byte[]? DocumentBack { get; set; }

    public string? DocumentBackContentType { get; set; }

    /// <summary>The privacy notice's version shown to the customer (KVKK md. 10).</summary>
    public string DisclosureVersion { get; set; } = string.Empty;

    public DateTimeOffset VerifiedAt { get; set; }

    public int VerifiedByUserId { get; set; }

    public string VerifiedByFullName { get; set; } = string.Empty;

    public int? SaleDocumentId { get; init; }

    public int? CurrentAccountEntryId { get; init; }

    public bool IsUsed => SaleDocumentId is not null || CurrentAccountEntryId is not null;

    public static IdentityVerification Record(
        int tenantId,
        int counterpartyId,
        string snapshot,
        IdentificationMethod method,
        byte[] evidence,
        string evidenceContentType,
        string disclosureVersion,
        int userId,
        string userFullName,
        DateTimeOffset at,
        (byte[] Content, string ContentType)? documentFront = null,
        (byte[] Content, string ContentType)? documentBack = null
    ) =>
        new()
        {
            TenantId = tenantId,
            CounterpartyId = counterpartyId,
            Snapshot = snapshot,
            Method = method,
            Evidence = evidence,
            EvidenceContentType = evidenceContentType,
            DisclosureVersion = disclosureVersion,
            VerifiedAt = at,
            VerifiedByUserId = userId,
            VerifiedByFullName = userFullName,
            DocumentFront = documentFront?.Content,
            DocumentFrontContentType = documentFront?.ContentType,
            DocumentBack = documentBack?.Content,
            DocumentBackContentType = documentBack?.ContentType,
        };

    /// <summary>The rule for "usable", as a condition on the row: its own card, within <paramref name="validFor"/>, and not
    /// yet spent. A condition rather than a method because spending it is a conditional UPDATE — two transactions that both
    /// read it as usable must not both get to spend it, and only the database can decide between them.</summary>
    public static Expression<Func<IdentityVerification, bool>> UsableFor(
        int counterpartyId,
        DateTimeOffset now,
        TimeSpan validFor
    )
    {
        var earliest = now - validFor;
        return v =>
            v.CounterpartyId == counterpartyId
            && v.VerifiedAt >= earliest
            && v.SaleDocumentId == null
            && v.CurrentAccountEntryId == null;
    }
}
