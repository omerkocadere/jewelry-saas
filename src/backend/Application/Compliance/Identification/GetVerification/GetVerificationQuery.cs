using KuyumSmart.Application.Compliance.Reviews;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Identification.GetVerification;

/// <summary>One identification record: the identity as it was checked that day, not as the card reads today.</summary>
/// <remarks>The owner's alone, in their own session (the endpoint's policy, and no impersonation). The signed form, the
/// signature and the ID document's photos are <c>GetVerificationFileQuery</c>.</remarks>
public sealed record GetVerificationQuery(int Id) : IQuery<VerificationDto>, ITenantScoped;

internal sealed class GetVerificationQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVerificationQuery, VerificationDto>
{
    public async Task<Result<VerificationDto>> Handle(GetVerificationQuery request, CancellationToken cancellationToken)
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<VerificationDto>(refusal);

        // Every column but the files: a photo can be megabytes and is its own request.
        var row = await context
            .IdentityVerifications.AsNoTracking()
            .Where(v => v.Id == request.Id)
            .Select(v => new
            {
                v.Id,
                v.CounterpartyId,
                v.VerifiedAt,
                v.VerifiedByFullName,
                v.Method,
                v.DisclosureVersion,
                v.SaleDocumentId,
                SaleDocumentNo = context
                    .SaleDocuments.Where(d => d.Id == v.SaleDocumentId)
                    .Select(d => d.DocumentNo)
                    .FirstOrDefault(),
                v.CurrentAccountEntryId,
                v.EvidenceContentType,
                v.DocumentFrontContentType,
                v.DocumentBackContentType,
                v.Snapshot,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
            return Result.Failure<VerificationDto>(IdentificationErrors.VerificationNotFound(request.Id));

        return new VerificationDto(
            row.Id,
            row.VerifiedAt,
            row.VerifiedByFullName,
            row.Method,
            row.DisclosureVersion,
            row.SaleDocumentId,
            row.SaleDocumentNo,
            row.CurrentAccountEntryId,
            row.EvidenceContentType,
            row.DocumentFrontContentType,
            row.DocumentBackContentType,
            IdentityMapping.ToDto(row.CounterpartyId, IdentitySnapshot.Read(row.Snapshot), row.VerifiedAt)
        );
    }
}
