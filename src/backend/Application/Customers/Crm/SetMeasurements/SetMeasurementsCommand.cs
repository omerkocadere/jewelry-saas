using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Customers.Crm.SetMeasurements;

/// <summary>One measurement on the customer card.</summary>
public sealed record MeasurementInput(CategoryMeasurementType MeasurementType, decimal Value, string? Note);

/// <summary>Makes a customer's measurements exactly this list.</summary>
/// <remarks>
/// Keyed by kind, not by row id: a customer has one ring size, and a second one is a correction
/// rather than a new fact — which is also what the unique index on
/// <c>(CustomerId, MeasurementType)</c> says.
/// </remarks>
public sealed record SetMeasurementsCommand(int CustomerId, IReadOnlyList<MeasurementInput> Measurements)
    : ICommand,
        ITenantScoped;

internal sealed class SetMeasurementsCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<SetMeasurementsCommand>
{
    public async Task<Result> Handle(SetMeasurementsCommand request, CancellationToken cancellationToken)
    {
        var customer = await context
            .Customers.VisibleTo(currentUser)
            .Include(c => c.Measurements)
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken);

        if (customer is null)
            return Result.Failure(CustomerErrors.NotFound(request.CustomerId));

        var wanted = request.Measurements.ToDictionary(m => m.MeasurementType);

        foreach (var removed in customer.Measurements.Where(m => !wanted.ContainsKey(m.MeasurementType)).ToList())
            customer.Measurements.Remove(removed);

        foreach (var (type, input) in wanted)
        {
            var existing = customer.Measurements.FirstOrDefault(m => m.MeasurementType == type);

            if (existing is null)
            {
                customer.Measurements.Add(
                    new CustomerMeasurement
                    {
                        MeasurementType = type,
                        Value = input.Value,
                        Note = input.Note?.Trim(),
                    }
                );

                continue;
            }

            existing.Value = input.Value;
            existing.Note = input.Note?.Trim();
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
