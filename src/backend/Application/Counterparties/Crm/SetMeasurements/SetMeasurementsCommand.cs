using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Counterparties.Crm.SetMeasurements;

/// <summary>One measurement on the customer card.</summary>
public sealed record MeasurementInput(CategoryMeasurementType MeasurementType, decimal Value, string? Note);

/// <summary>Makes a customer's measurements exactly this list.</summary>
/// <remarks>
/// Keyed by kind, not by row id: a customer has one ring size, and a second one is a correction
/// rather than a new fact — which is also what the unique index on
/// <c>(CounterpartyId, MeasurementType)</c> says.
/// </remarks>
public sealed record SetMeasurementsCommand(int CounterpartyId, IReadOnlyList<MeasurementInput> Measurements)
    : ICommand,
        ITenantScoped;

internal sealed class SetMeasurementsCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<SetMeasurementsCommand>
{
    public async Task<Result> Handle(SetMeasurementsCommand request, CancellationToken cancellationToken)
    {
        var counterparty = await context
            .Counterparties.VisibleTo(currentUser)
            .Include(c => c.Measurements)
            .FirstOrDefaultAsync(c => c.Id == request.CounterpartyId, cancellationToken);

        if (counterparty is null)
            return Result.Failure(CounterpartyErrors.NotFound(request.CounterpartyId));

        var wanted = request.Measurements.ToDictionary(m => m.MeasurementType);

        foreach (var removed in counterparty.Measurements.Where(m => !wanted.ContainsKey(m.MeasurementType)).ToList())
            counterparty.Measurements.Remove(removed);

        foreach (var (type, input) in wanted)
        {
            var existing = counterparty.Measurements.FirstOrDefault(m => m.MeasurementType == type);

            if (existing is null)
            {
                counterparty.Measurements.Add(
                    new CounterpartyMeasurement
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
