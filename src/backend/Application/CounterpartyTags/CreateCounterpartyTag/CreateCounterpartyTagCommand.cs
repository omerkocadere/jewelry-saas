using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.CounterpartyTags.CreateCounterpartyTag;

/// <summary>Creates a card label the tenant defines for itself — VIP, düzenli, kampanya.</summary>
public sealed record CreateCounterpartyTagCommand(string Name, string? Color) : ICommand<int>, ITenantScoped;

internal sealed class CreateCounterpartyTagCommandHandler(IApplicationDbContext context)
    : ICommandHandler<CreateCounterpartyTagCommand, int>
{
    public async Task<Result<int>> Handle(CreateCounterpartyTagCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var key = CounterpartyTag.NameKeyOf(name);

        // As a user reads it: "vip" is the tenant's VIP, and the refusal names "VIP", the tag the list shows.
        var existing = await context
            .CounterpartyTags.Where(t => t.NameKey == key)
            .Select(t => t.Name)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
            return Result.Failure<int>(CounterpartyErrors.TagNameAlreadyExists(existing));

        var tag = new CounterpartyTag { Name = name, Color = request.Color?.Trim() };

        context.CounterpartyTags.Add(tag);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(tag.Id);
    }
}
