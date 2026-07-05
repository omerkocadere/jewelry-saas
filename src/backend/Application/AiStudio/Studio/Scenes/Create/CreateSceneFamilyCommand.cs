using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.Create;

/// <summary>Creates a scene tile in the catalog. SuperAdmin-only. The thumbnail is not part of creation —
/// it is uploaded afterwards via the dedicated thumbnail endpoint (clients never handle raw S3 keys).</summary>
public sealed record CreateSceneFamilyCommand(
    string Key,
    string DisplayName,
    string Description,
    SceneCategory Category,
    int SortOrder,
    SceneContent Content
) : ICommand<int>, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioScenes];
}

internal sealed class CreateSceneFamilyCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<CreateSceneFamilyCommand, int>
{
    public async Task<Result<int>> Handle(CreateSceneFamilyCommand request, CancellationToken cancellationToken)
    {
        var key = request.Key.Trim().ToLowerInvariant();

        var keyExists = await dbContext.SceneFamilies.AsNoTracking().AnyAsync(s => s.Key == key, cancellationToken);
        if (keyExists)
            return Result.Failure<int>(SceneFamilyErrors.DuplicateKey(key));

        var scene = SceneFamily.Create(
            key,
            request.DisplayName,
            request.Description,
            request.Category,
            request.SortOrder,
            request.Content
        );

        dbContext.SceneFamilies.Add(scene);
        await dbContext.SaveChangesAsync(cancellationToken);

        return scene.Id;
    }
}
