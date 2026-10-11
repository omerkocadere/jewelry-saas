using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Crm.SetSpecialDates;

/// <summary>One row of the special-dates editor.</summary>
/// <param name="Id">
/// <c>null</c> for a row the jeweler just added. An existing id is edited in place rather than
/// replaced, so the audit stamp keeps saying when the date was first recorded.
/// </param>
/// <param name="Label">Whose date it is, when it is not the customer's own — "eşinin doğum günü".</param>
public sealed record SpecialDateInput(int? Id, SpecialDateKind Kind, DateOnly Date, string? Label);

/// <summary>Makes a customer's special dates exactly this list.</summary>
/// <remarks>
/// A whole-list write rather than add/remove endpoints: the editor shows every row at once, and two
/// half-applied calls from a phone on a bad connection is how a birthday goes missing.
/// </remarks>
public sealed record SetSpecialDatesCommand(int CounterpartyId, IReadOnlyList<SpecialDateInput> Dates)
    : ICommand,
        ITenantScoped;

internal sealed class SetSpecialDatesCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<SetSpecialDatesCommand>
{
    public async Task<Result> Handle(SetSpecialDatesCommand request, CancellationToken cancellationToken)
    {
        var counterparty = await context
            .Counterparties.VisibleTo(currentUser)
            .Include(c => c.SpecialDates)
            .FirstOrDefaultAsync(c => c.Id == request.CounterpartyId, cancellationToken);

        if (counterparty is null)
            return Result.Failure(CounterpartyErrors.NotFound(request.CounterpartyId));

        var keptIds = request.Dates.Where(d => d.Id.HasValue).Select(d => d.Id!.Value).ToHashSet();

        foreach (var removed in counterparty.SpecialDates.Where(d => !keptIds.Contains(d.Id)).ToList())
            counterparty.SpecialDates.Remove(removed);

        foreach (var input in request.Dates)
        {
            var existing = input.Id is { } id ? counterparty.SpecialDates.FirstOrDefault(d => d.Id == id) : null;

            if (existing is null)
            {
                counterparty.SpecialDates.Add(
                    new CounterpartySpecialDate
                    {
                        Kind = input.Kind,
                        Date = input.Date,
                        Label = input.Label?.Trim(),
                    }
                );

                continue;
            }

            existing.Kind = input.Kind;
            existing.Date = input.Date;
            existing.Label = input.Label?.Trim();
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
