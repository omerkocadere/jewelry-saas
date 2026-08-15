using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Application.AiStudio.Studio.Directions.Create;

/// <summary>Creates a creative direction in the catalog. SuperAdmin-only. The thumbnail is not part of
/// creation — it is uploaded afterwards via the dedicated thumbnail endpoint (clients never handle raw S3
/// keys). Returns the normalized (trimmed, lowercased) key.</summary>
public sealed record CreateCreativeDirectionCommand(
    string Key,
    string DisplayName,
    string Description,
    int SortOrder,
    string DirectionSentence,
    string Avoid,
    SurfaceMode SurfaceMode = SurfaceMode.Grounded,
    SubjectScale SubjectScale = SubjectScale.Balanced
) : ICommand<string>, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioDirections];
}

internal sealed class CreateCreativeDirectionCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<CreateCreativeDirectionCommand, string>
{
    public async Task<Result<string>> Handle(
        CreateCreativeDirectionCommand request,
        CancellationToken cancellationToken
    )
    {
        var key = request.Key.Trim().ToLowerInvariant();

        var keyExists = await dbContext
            .CreativeDirections.AsNoTracking()
            .AnyAsync(d => d.Key == key, cancellationToken);
        if (keyExists)
            return Result.Failure<string>(CreativeDirectionErrors.DuplicateKey(key));

        var direction = CreativeDirection.Create(
            key,
            request.DisplayName,
            request.Description,
            request.SortOrder,
            request.DirectionSentence,
            request.Avoid,
            request.SurfaceMode,
            request.SubjectScale
        );

        dbContext.CreativeDirections.Add(direction);
        await dbContext.SaveChangesAsync(cancellationToken);

        return direction.Key;
    }
}
