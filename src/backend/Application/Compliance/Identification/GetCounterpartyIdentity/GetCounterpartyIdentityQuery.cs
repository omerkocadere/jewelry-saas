using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Identification.GetCounterpartyIdentity;

/// <summary>A card's identity fields, for the identification dialog to start from, and when the card was last identified.</summary>
/// <remarks>Open to every tenant role that may see the card — the seller at the counter fills the dialog in. The
/// identification records kept from earlier visits, with their signed forms and photos, are the owner's alone
/// (<c>GetVerificationQuery</c>); a record of who read what is not kept (owner's decision, 13.10.2026).</remarks>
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

        return IdentityMapping.ToDto(card.Id, IdentitySnapshot.From(card), lastVerifiedAt);
    }
}
