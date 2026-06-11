namespace KuyumSmart.Application.Notifications.MarkRead;

public sealed record MarkNotificationsReadCommand : ICommand;

internal sealed class MarkNotificationsReadCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : ICommandHandler<MarkNotificationsReadCommand>
{
    public async Task<Result> Handle(MarkNotificationsReadCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId!.Value;
        var now = DateTimeOffset.UtcNow;

        await dbContext
            .Notifications.Where(n => n.RecipientUserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(
                s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAt, now),
                cancellationToken
            );

        return Result.Success();
    }
}
