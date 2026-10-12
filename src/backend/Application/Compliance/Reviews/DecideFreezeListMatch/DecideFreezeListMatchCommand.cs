using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.DecideFreezeListMatch;

/// <param name="Reason">Required when the owner says "somebody else": kept eight years, shown to an auditor.</param>
public sealed record DecideFreezeListMatchCommand(int Id, FreezeListMatchDecision Decision, string? Reason)
    : ICommand,
        ITenantScoped;

internal sealed class DecideFreezeListMatchCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<DecideFreezeListMatchCommand>
{
    public async Task<Result> Handle(DecideFreezeListMatchCommand request, CancellationToken cancellationToken)
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure(refusal);

        var match = await context.FreezeListMatches.FirstOrDefaultAsync(m => m.Id == request.Id, cancellationToken);
        if (match is null)
            return Result.Failure(ComplianceErrors.MatchNotFound(request.Id));

        var decided = match.Decide(
            request.Decision,
            request.Reason,
            currentUser.UserId!.Value,
            currentUser.FullName,
            timeProvider.GetUtcNow()
        );
        if (decided.IsFailure)
            return decided;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
