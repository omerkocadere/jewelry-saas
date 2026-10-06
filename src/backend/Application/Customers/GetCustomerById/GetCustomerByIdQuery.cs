using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Application.CustomerTags.Common;
using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.GetCustomerById;

/// <summary>The customer card — what the edit form and the "Bilgiler & Ölçüler" tab read.</summary>
public sealed record GetCustomerByIdQuery(int Id) : IQuery<CustomerDto>, ITenantScoped;

internal sealed class GetCustomerByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetCustomerByIdQuery, CustomerDto>
{
    public async Task<Result<CustomerDto>> Handle(GetCustomerByIdQuery request, CancellationToken cancellationToken)
    {
        // A supplier's card reads as not found to a seller — see CustomerAccess.
        var customer = await context
            .Customers.AsNoTracking()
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
                Tags = c.TagLinks.Select(l => new CustomerTagChipDto(l.Tag!.Id, l.Tag.Name, l.Tag.Color)).ToList(),
                SpecialDates = c.SpecialDates.Select(d => new
                    {
                        d.Id,
                        d.Kind,
                        d.Date,
                        d.Label,
                    })
                    .ToList(),
                Measurements = c
                    .Measurements.Select(m => new CustomerMeasurementDto(m.Id, m.MeasurementType, m.Value, m.Note))
                    .ToList(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (customer is null)
            return Result.Failure<CustomerDto>(CustomerErrors.NotFound(request.Id));

        // The countdown is worked out in memory from the same window the reminder list uses, so the
        // card and the home-screen card can never disagree about how far away a birthday is.
        var today = timeProvider.GetUtcToday();

        var specialDates = customer
            .SpecialDates.Select(d => new CustomerSpecialDateDto(
                d.Id,
                d.Kind,
                d.Date,
                d.Label,
                SpecialDateWindow.DaysUntil(today, MonthDay.Of(d.Date))
            ))
            .OrderBy(d => d.DaysUntil)
            .ToList();

        return Result.Success(
            new CustomerDto(
                customer.Id,
                customer.FullName,
                customer.Type,
                customer.Role,
                customer.PhoneNumber,
                customer.Email,
                customer.NationalId,
                customer.TaxNumber,
                customer.TaxOffice,
                customer.Address,
                customer.City,
                customer.Notes,
                customer.MarketingConsent,
                customer.MarketingConsentAt,
                customer.CreditLimit,
                customer.CreditLimitUnit,
                customer.Tags,
                specialDates,
                customer.Measurements
            )
        );
    }
}
