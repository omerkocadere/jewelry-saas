using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatch;

public sealed record GetFreezeListMatchQuery(int Id) : IQuery<FreezeListMatchDto>, ITenantScoped;

internal sealed class GetFreezeListMatchQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetFreezeListMatchQuery, FreezeListMatchDto>
{
    private const int ReportWithinWorkingDays = 10;

    public async Task<Result<FreezeListMatchDto>> Handle(
        GetFreezeListMatchQuery request,
        CancellationToken cancellationToken
    )
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<FreezeListMatchDto>(refusal);

        var match = await context
            .FreezeListMatches.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == request.Id, cancellationToken);
        if (match is null)
            return Result.Failure<FreezeListMatchDto>(ComplianceErrors.MatchNotFound(request.Id));

        var card = await context
            .Counterparties.WithDeleted()
            .Where(c => c.Id == match.CounterpartyId)
            .Select(c => new MatchedCardDto(
                c.Id,
                c.FullName,
                c.Type,
                c.NationalId,
                c.TaxNumber,
                c.City,
                c.CurrentAccount != null && c.CurrentAccount.Balances.Any(b => b.Balance != 0)
            ))
            .SingleAsync(cancellationToken);

        return new FreezeListMatchDto(
            match.Id,
            match.Kind,
            match.Status,
            match.FirstSeenAt,
            card,
            new FreezeListEntryDto(
                match.EntrySourceNumber,
                match.EntrySection,
                match.EntryFullName,
                match.EntryOtherNames,
                match.EntryIdentityText,
                match.EntryNationality,
                match.EntryBirthDate,
                match.EntryBirthPlace,
                match.EntryMotherName,
                match.EntryFatherName,
                match.EntryOrganization,
                match.EntryDecision
            ),
            match.DecidedAt is { } decidedAt
                ? new MatchDecisionDto(match.DecidedByFullName ?? string.Empty, decidedAt, match.DecisionReason)
                : null,
            match.Status == FreezeListMatchStatus.Confirmed ? DutiesOf(match, card.HasOpenBalance) : null
        );
    }

    // Counted from when the match was first seen — the earliest a suspicion can be said to have arisen.
    private static MatchDutiesDto DutiesOf(FreezeListMatch match, bool hasOpenBalance)
    {
        var immediately = match.EntrySection == FreezeListSection.UnSecurityCouncil;
        var seen = DateOnly.FromDateTime(match.FirstSeenAt.AtShop().DateTime);
        return new MatchDutiesDto(
            immediately,
            immediately ? null : BusinessDays.After(seen, ReportWithinWorkingDays),
            hasOpenBalance,
            CashPaymentsForbidden: true
        );
    }
}
