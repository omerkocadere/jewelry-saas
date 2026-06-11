using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.MarkRead;

public sealed record MarkNotificationReadCommand(int Id) : ICommand;

internal sealed class MarkNotificationReadCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : ICommandHandler<MarkNotificationReadCommand>
{
    public async Task<Result> Handle(MarkNotificationReadCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId!.Value;
        var notification = await dbContext.Notifications.FirstOrDefaultAsync(
            n => n.Id == request.Id && n.RecipientUserId == userId,
            cancellationToken
        );

        if (notification is null)
            return Result.Failure(NotificationErrors.NotFound(request.Id));

        if (notification.IsRead)
            return Result.Success();

        notification.IsRead = true;
        notification.ReadAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
