using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Application.AiStudio.Studio.Directions.Update;

/// <summary>Updates an existing creative direction — every field except the immutable Key and the
/// thumbnail, which is owned by the dedicated upload/remove endpoints (clients never handle raw S3 keys).
/// SuperAdmin-only. Replace semantics: every field must be supplied, like the string fields the validator
/// already requires.</summary>
/// <param name="SurfaceMode">Nullable ONLY so an omitted field is rejected instead of silently applied. A
/// non-nullable enum would deserialize a missing property to <c>default</c> = <see cref="SurfaceMode.Grounded"/>,
/// so a PUT that never mentions surface mode would quietly reset White Packshot from Seamless to Grounded — and
/// its renders would start ordering the contact shadow its own Avoid list forbids. The value is also absent from
/// <c>DirectionDto</c> (internal prompt content), so a caller cannot read it back to round-trip it; forcing the
/// field to be explicit is what keeps that from becoming a silent data loss. Validator enforces non-null.</param>
/// <param name="SubjectScale">Nullable for the same reason as <paramref name="SurfaceMode"/>: a missing property
/// would deserialize to <c>default</c> = <see cref="SubjectScale.Balanced"/>, silently demoting White Packshot
/// off the ~85% frame fill Amazon requires of a main listing image. Validator enforces non-null.</param>
public sealed record UpdateCreativeDirectionCommand(
    string Key,
    string DisplayName,
    string Description,
    int SortOrder,
    string DirectionSentence,
    string Avoid,
    SurfaceMode? SurfaceMode,
    SubjectScale? SubjectScale
) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.AiStudioDirections];
}

internal sealed class UpdateCreativeDirectionCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateCreativeDirectionCommand>
{
    public async Task<Result> Handle(UpdateCreativeDirectionCommand request, CancellationToken cancellationToken)
    {
        var key = request.Key.Trim().ToLowerInvariant();
        var direction = await dbContext.CreativeDirections.FirstOrDefaultAsync(
            d => d.Key == key,
            cancellationToken
        );
        if (direction is null)
            return Result.Failure(CreativeDirectionErrors.NotFound(key));

        direction.Update(
            request.DisplayName,
            request.Description,
            request.SortOrder,
            request.DirectionSentence,
            request.Avoid,
            request.SurfaceMode!.Value,
            request.SubjectScale!.Value
        );

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
