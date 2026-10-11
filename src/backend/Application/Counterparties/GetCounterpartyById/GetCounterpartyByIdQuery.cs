using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CounterpartyTags.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.GetCounterpartyById;

/// <summary>The customer card — what the edit form and the "Bilgiler & Ölçüler" tab read.</summary>
public sealed record GetCounterpartyByIdQuery(int Id) : IQuery<CounterpartyDto>, ITenantScoped;

internal sealed class GetCounterpartyByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetCounterpartyByIdQuery, CounterpartyDto>
{
    public async Task<Result<CounterpartyDto>> Handle(GetCounterpartyByIdQuery request, CancellationToken cancellationToken)
    {
        // A supplier's card reads as not found to a seller — see CounterpartyAccess.
        var counterparty = await context
            .Counterparties.AsNoTracking()
            .VisibleTo(currentUser)
            .Where(c => c.Id == request.Id)
            .Select(c => new
            {
                c.Id,
                c.FullName,
                c.Type,
                c.Role,
                c.PhoneNumber,
                c.Email,
                c.NationalId,
                c.TaxNumber,
                c.TaxOffice,
                c.Address,
                c.City,
                c.Notes,
                c.MarketingConsent,
                c.MarketingConsentAt,
                CreditLimit = c.CurrentAccount!.CreditLimit,
                CreditLimitUnit = c.CurrentAccount.CreditLimitUnit,
                Tags = c.TagLinks.Select(l => new CounterpartyTagChipDto(l.Tag!.Id, l.Tag.Name, l.Tag.Color)).ToList(),
                SpecialDates = c.SpecialDates.Select(d => new
                    {
                        d.Id,
                        d.Kind,
                        d.Date,
                        d.Label,
                    })
                    .ToList(),
                Measurements = c
                    .Measurements.Select(m => new CounterpartyMeasurementDto(m.Id, m.MeasurementType, m.Value, m.Note))
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (counterparty is null)
            return Result.Failure<CounterpartyDto>(CounterpartyErrors.NotFound(request.Id));

        // The countdown is worked out in memory from the same window the reminder list uses, so the
        // card and the home-screen card can never disagree about how far away a birthday is.
        var today = timeProvider.GetUtcToday();

        var specialDates = counterparty
            .SpecialDates.Select(d => new CounterpartySpecialDateDto(
                d.Id,
                d.Kind,
                d.Date,
                d.Label,
                SpecialDateWindow.DaysUntil(today, MonthDay.Of(d.Date))
            ))
            .OrderBy(d => d.DaysUntil)
            .ToList();

        return Result.Success(
            new CounterpartyDto(
                counterparty.Id,
                counterparty.FullName,
                counterparty.Type,
                counterparty.Role,
                counterparty.PhoneNumber,
                counterparty.Email,
                counterparty.NationalId,
                counterparty.TaxNumber,
                counterparty.TaxOffice,
                counterparty.Address,
                counterparty.City,
                counterparty.Notes,
                counterparty.MarketingConsent,
                counterparty.MarketingConsentAt,
                counterparty.CreditLimit,
                counterparty.CreditLimitUnit,
                counterparty.Tags,
                specialDates,
                counterparty.Measurements
            )
        );
    }
}
