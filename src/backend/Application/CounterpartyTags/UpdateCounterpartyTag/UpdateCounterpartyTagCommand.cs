using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.CounterpartyTags.UpdateCounterpartyTag;

/// <summary>Renames or recolours a card label.</summary>
public sealed record UpdateCounterpartyTagCommand(int Id, string Name, string? Color) : ICommand, ITenantScoped;

internal sealed class UpdateCounterpartyTagCommandHandler(IApplicationDbContext context)
    : ICommandHandler<UpdateCounterpartyTagCommand>
{
    public async Task<Result> Handle(UpdateCounterpartyTagCommand request, CancellationToken cancellationToken)
    {
        var tag = await context.CounterpartyTags.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);

        if (tag is null)
            return Result.Failure(CounterpartyErrors.TagNotFound(request.Id));

        var name = request.Name.Trim();

        // This tag left out: the column's collation is case-insensitive, so a rename that only changes the
        // case ("gold" to "Gold") would otherwise find the tag itself and refuse it.
        if (
            name != tag.Name
            && await context.CounterpartyTags.AnyAsync(t => t.Id != request.Id && t.Name == name, cancellationToken)
        )
            return Result.Failure(CounterpartyErrors.TagNameAlreadyExists(name));

        tag.Name = name;
        tag.Color = request.Color?.Trim();

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
