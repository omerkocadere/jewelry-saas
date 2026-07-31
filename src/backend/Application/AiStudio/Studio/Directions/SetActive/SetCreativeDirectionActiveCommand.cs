using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Application.AiStudio.Studio.Directions.SetActive;

/// <summary>Activates or deactivates a creative direction. Deactivated directions can no longer be selected
/// for new jobs but existing jobs keep their reference. SuperAdmin-only.</summary>
public sealed record SetCreativeDirectionActiveCommand(string Key, bool IsActive) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioDirections];
}

internal sealed class SetCreativeDirectionActiveCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<SetCreativeDirectionActiveCommand>
{
    public async Task<Result> Handle(SetCreativeDirectionActiveCommand request, CancellationToken cancellationToken)
    {
        var key = request.Key.Trim().ToLowerInvariant();
        var direction = await dbContext.CreativeDirections.FirstOrDefaultAsync(
            d => d.Key == key,
            cancellationToken
        );
        if (direction is null)
            return Result.Failure(CreativeDirectionErrors.NotFound(key));

        if (request.IsActive)
            direction.Activate();
        else
            direction.Deactivate();

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
