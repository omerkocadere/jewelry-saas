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
        var rows = await dbContext
            .Notifications.AsNoTracking()
            .Where(n => n.RecipientUserId == userId)
            .OrderByDescending(n => n.Created)
            .Take(10)
            .Select(n => new
            {
                n.Id,
                n.Type,
                n.ReferenceId,
                n.Payload,
                n.IsRead,
                n.Created,
            })
            .ToListAsync(cancellationToken);

        // The payload is text in its column and a typed object on the wire, so it is read here, after the rows are in
        // hand — by the reader the live push uses, so the list and the stream say the same of one row.
        return Result.Success<List<NotificationDto>>([
            .. rows.Select(n => new NotificationDto(
                n.Id,
                n.Type,
                n.ReferenceId,
                NotificationPayloads.Read(n.Type, n.Payload),
                n.IsRead,
                n.Created
            )),
        ]);
    }
}
