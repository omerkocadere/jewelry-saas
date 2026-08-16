using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.SetActive;

/// <summary>Lists or de-lists a curated inspiration. SuperAdmin-only. A de-listed row disappears from the tenant
/// gallery but stays resolvable, so a job already rendering from it still gets the look the tenant paid for.</summary>
public sealed record SetAiStudioInspirationActiveCommand(int Id, bool IsActive) : ICommand;

internal sealed class SetAiStudioInspirationActiveCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<SetAiStudioInspirationActiveCommand>
{
    public async Task<Result> Handle(
        SetAiStudioInspirationActiveCommand request,
        CancellationToken cancellationToken
    )
    {
        var inspiration = await dbContext.AiStudioInspirations.FirstOrDefaultAsync(
            i => i.Id == request.Id,
            cancellationToken
        );
        if (inspiration is null)
            return Result.Failure(AiStudioInspirationErrors.NotFound(request.Id));

        if (inspiration.IsActive != request.IsActive)
        {
            inspiration.IsActive = request.IsActive;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
