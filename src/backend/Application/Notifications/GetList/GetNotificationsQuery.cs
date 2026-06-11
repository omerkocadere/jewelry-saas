using KuyumSmart.Application.Notifications.Common;

namespace KuyumSmart.Application.Notifications.GetList;

public sealed record GetNotificationsQuery : IQuery<List<NotificationDto>>;

internal sealed class GetNotificationsQueryHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : IQueryHandler<GetNotificationsQuery, List<NotificationDto>>
{
    public async Task<Result<List<NotificationDto>>> Handle(
        GetNotificationsQuery request,
        CancellationToken cancellationToken
    )
    {
        var userId = currentUser.UserId!.Value;
        var items = await dbContext
            .Notifications.Where(n => n.RecipientUserId == userId)
            .OrderByDescending(n => n.Created)
            .Take(10)
            .ProjectToListAsync<NotificationDto>(cancellationToken);

        return Result.Success(items);
    }
}
