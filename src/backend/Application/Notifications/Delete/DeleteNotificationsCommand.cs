namespace KuyumSmart.Application.Notifications.Delete;

/// <summary>
/// Permanently deletes every notification belonging to the current user.
/// Backs the notification bell's "clear all" action. Notifications are transient UI
/// artifacts (not audited business records), so a hard delete is appropriate.
/// </summary>
public sealed record DeleteNotificationsCommand : ICommand;

internal sealed class DeleteNotificationsCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : ICommandHandler<DeleteNotificationsCommand>
{
    public async Task<Result> Handle(DeleteNotificationsCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId!.Value;

        await dbContext.Notifications.Where(n => n.RecipientUserId == userId).ExecuteDeleteAsync(cancellationToken);

        return Result.Success();
    }
}
