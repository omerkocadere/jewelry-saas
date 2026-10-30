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

        if (await context.CounterpartyTags.AnyAsync(t => t.Name == name, cancellationToken))
            return Result.Failure<int>(CounterpartyErrors.TagNameAlreadyExists(name));

        var tag = new CounterpartyTag { Name = name, Color = request.Color?.Trim() };

        context.CounterpartyTags.Add(tag);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(tag.Id);
    }
}
