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
        var key = CounterpartyTag.NameKeyOf(name);

        // As a user reads it, and this tag left out: a rename that only changes the case or the marks ("gold" to
        // "Gold") is the tag itself, and would otherwise be refused. The refusal names the tag the list shows.
        var existing = await context
            .CounterpartyTags.Where(t => t.Id != request.Id && t.NameKey == key)
            .Select(t => t.Name)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
            return Result.Failure(CounterpartyErrors.TagNameAlreadyExists(existing));

        tag.Name = name;
        tag.Color = request.Color?.Trim();

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
