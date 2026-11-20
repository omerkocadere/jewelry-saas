using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The tenant's stages as their writers read them: the stage a piece is moved to, as its step names it — the drawer's one
/// piece and the list's ticked ones — and whether a name is taken, for the setup's save and the pickers' quick add.
/// </summary>
internal static class ProductionStageLookup
{
    /// <summary>
    /// The stage's name, or none when the stage is cleared; an id the tenant has no stage for — never had, or deleted
    /// since — is refused.
    /// </summary>
    public static async Task<Result<string?>> NameAsync(
        IApplicationDbContext context,
        int? stageId,
        CancellationToken cancellationToken
    )
    {
        if (stageId is not { } id)
            return Result.Success<string?>(null);

        var name = await context
            .ProductionStages.Where(s => s.Id == id)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(cancellationToken);
        return name is null ? Result.Failure<string?>(OrderTrackingErrors.StageNotFound) : Result.Success<string?>(name);
    }

    /// <summary>
    /// Whether the tenant already has a stage by this name — the database's collation decides case and Turkish letters,
    /// as its unique index does. <paramref name="exceptId"/> is the stage being renamed, which is no duplicate of itself;
    /// none for a new stage. The name is already trimmed.
    /// </summary>
    public static Task<bool> NameTakenAsync(
        IApplicationDbContext context,
        string name,
        int? exceptId,
        CancellationToken cancellationToken
    ) => context.ProductionStages.AnyAsync(s => s.Name == name && s.Id != exceptId, cancellationToken);
}
