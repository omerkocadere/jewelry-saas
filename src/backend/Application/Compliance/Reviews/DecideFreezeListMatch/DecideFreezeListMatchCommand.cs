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

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another owner decided it, or a screening superseded it, since it was read: say which, write nothing.
            await context.Entry(match).ReloadAsync(cancellationToken);
            return Result.Failure(
                match.Status == FreezeListMatchStatus.Superseded
                    ? ComplianceErrors.MatchSuperseded
                    : ComplianceErrors.MatchAlreadyDecided
            );
        }

        return Result.Success();
    }
}
