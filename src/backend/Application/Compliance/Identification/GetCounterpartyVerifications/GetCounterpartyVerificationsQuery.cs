using KuyumSmart.Application.Compliance.Reviews;

namespace KuyumSmart.Application.Compliance.Identification.GetCounterpartyVerifications;

/// <summary>A customer's identification records, newest first.</summary>
/// <remarks>The owner's alone, in their own session (the endpoint's policy, and no impersonation). Nothing here carries the
/// identity or the evidence: a line says when, how, by whom and what for, and opening one is <c>GetVerificationQuery</c>.
/// Every record of the card is listed — a record an auditor asks for is never cut off the end of a list.</remarks>
public sealed record GetCounterpartyVerificationsQuery(int CounterpartyId)
    : IQuery<List<VerificationListItemDto>>,
        ITenantScoped;

internal sealed class GetCounterpartyVerificationsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCounterpartyVerificationsQuery, List<VerificationListItemDto>>
{
    public async Task<Result<List<VerificationListItemDto>>> Handle(
        GetCounterpartyVerificationsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<List<VerificationListItemDto>>(refusal);

        // No page: a line is a few dozen bytes and carries no photo, and a customer's records are what an auditor reads in full.
        return await context
            .IdentityVerifications.AsNoTracking()
            .Where(v => v.CounterpartyId == request.CounterpartyId)
            .OrderByDescending(v => v.VerifiedAt)
            .ThenByDescending(v => v.Id)
            .Select(v => new VerificationListItemDto(
                v.Id,
                v.VerifiedAt,
                v.VerifiedByFullName,
                v.Method,
                v.SaleDocumentId,
                context.SaleDocuments.Where(d => d.Id == v.SaleDocumentId).Select(d => d.DocumentNo).FirstOrDefault(),
                v.CurrentAccountEntryId
            ))
            .ToListAsync(cancellationToken);
    }
}
