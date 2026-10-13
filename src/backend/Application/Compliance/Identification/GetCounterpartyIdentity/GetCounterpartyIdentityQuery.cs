using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Identification.GetCounterpartyIdentity;

/// <summary>A card's identity fields, for the identification dialog to start from, and when the card was last identified.</summary>
/// <remarks>Open to every tenant role that may see the card — the seller at the counter fills the dialog in. Who may read
/// the identity fields of a card, and the record of who did, is the next phase's.</remarks>
public sealed record GetCounterpartyIdentityQuery(int CounterpartyId) : IQuery<CounterpartyIdentityDto>, ITenantScoped;

internal sealed class GetCounterpartyIdentityQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCounterpartyIdentityQuery, CounterpartyIdentityDto>
{
    public async Task<Result<CounterpartyIdentityDto>> Handle(
        GetCounterpartyIdentityQuery request,
        CancellationToken cancellationToken
    )
    {
        var card = await context
            .Counterparties.AsNoTracking()
            .VisibleTo(currentUser)
            .FirstOrDefaultAsync(c => c.Id == request.CounterpartyId, cancellationToken);

        if (card is null)
            return Result.Failure<CounterpartyIdentityDto>(CounterpartyErrors.NotFound(request.CounterpartyId));

        var lastVerifiedAt = await context
            .IdentityVerifications.Where(v => v.CounterpartyId == card.Id)
            .MaxAsync(v => (DateTimeOffset?)v.VerifiedAt, cancellationToken);

        return new CounterpartyIdentityDto(
            card.Id,
            card.Type,
            card.FullName,
            card.NationalId,
            card.TaxNumber,
            card.TaxOffice,
            card.Address,
            card.City,
            card.PhoneNumber,
            card.TradeRegistryNumber,
            card.ActivitySubject,
            IdentityMapping.ToDto(card.Identity),
            IdentityMapping.ToDto(card.Representative),
            lastVerifiedAt
        );
    }
}
