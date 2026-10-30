using System.Net.ServerSentEvents;
using System.Text.Json;
using System.Threading.Channels;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Application.Notifications.Delete;
using KuyumSmart.Application.Notifications.GetList;
using KuyumSmart.Application.Notifications.MarkRead;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Api.Endpoints;

public sealed class Notifications : IEndpointGroup
{
    /// <summary>Every plan: each endpoint serves only the signed-in user's own notifications.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // The frontend consumes notifications via the SSE stream below, but this REST endpoint
        // anchors the NotificationDto schema in the generated OpenAPI client (which the SSE
        // initial-state handler types its payload with) and serves as a non-SSE fallback.
        groupBuilder
            .MapGet(GetNotifications, string.Empty)
            .Produces<List<NotificationDto>>(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapPost(MarkNotificationsRead, "read-all")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization();

        groupBuilder
            .MapPost(MarkNotificationRead, "{id}/read")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization();

        groupBuilder
            .MapDelete(DeleteNotifications, string.Empty)
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization();

        groupBuilder
            .MapGet(StreamNotifications, "stream")
            .Produces<NotificationSseEvent>(StatusCodes.Status200OK)
            .RequireAuthorization();
    }

    /// <summary>Get notifications for the current user</summary>
    /// <remarks>
    /// Returns the 10 most recent notifications for the authenticated user, ordered by newest first. Each carries its
    /// payload typed: the shape its type has, told apart by the payload's kind.
    /// </remarks>
    internal static async Task<IResult> GetNotifications(ISender sender)
    {
        var result = await sender.Send(new GetNotificationsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Mark all notifications as read</summary>
    /// <remarks>Sets IsRead=true and ReadAt=now for all unread notifications belonging to the current user.</remarks>
    internal static async Task<IResult> MarkNotificationsRead(ISender sender)
    {
        var result = await sender.Send(new MarkNotificationsReadCommand());
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    /// <summary>Mark a single notification as read</summary>
    /// <remarks>
    /// Sets IsRead=true and ReadAt=now for the specified notification. Returns 404 if the notification does not belong
    /// to the current user.
    /// </remarks>
    internal static async Task<IResult> MarkNotificationRead(int id, ISender sender)
    {
        var result = await sender.Send(new MarkNotificationReadCommand(id));
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    /// <summary>Delete all notifications for the current user</summary>
    /// <remarks>
    /// Permanently removes every notification belonging to the authenticated user (bell 'clear all').
    /// </remarks>
    internal static async Task<IResult> DeleteNotifications(ISender sender)
    {
        var result = await sender.Send(new DeleteNotificationsCommand());
        return result.Match(() => Results.NoContent(), CustomResults.Problem);
    }

    /// <summary>Stream real-time notifications (SSE)</summary>
    /// <remarks>
    /// Opens a Server-Sent Events stream for the current user. The first event is always 'initial-state' carrying the
    /// user's recent notifications as a JSON array. Subsequent 'notification' events deliver real-time pushes, each with
    /// the payload typed as the list's are. For a user of a tenant, 'order-arrived' events carry the tenant's new
    /// orders (an OrderArrival each), and 'order-changed' events the ids of its orders that changed in one save (by the
    /// web-shop sync or in the panel; none when the save moved the duplicate window) and whether the save may have
    /// changed the possible duplicates (an OrdersChanged each). Every stream of the tenant hears each, the one whose user
    /// made the change included. A 'ping' keepalive event is sent every 30 s to prevent proxy idle-timeout disconnects.
    /// </remarks>
    internal static async Task<IResult> StreamNotifications(
        ICurrentUser currentUser,
        INotificationEventBus notificationEventBus,
        IOrderArrivalBus arrivals,
        IOrderChangeBus changes,
        ISender sender,
        IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions,
        ILogger<Notifications> logger,
        CancellationToken ct
    )
    {
        if (currentUser.UserId is not { } userId)
            return Results.Forbid();

        // Subscribe before querying so no notification published between the two calls is missed.
        var reader = notificationEventBus.Subscribe(userId);

        // A tenant user's stream also carries the tenant's new orders — the order panel's ring — and its changed ones on this
        // one connection, not a second one per tab. Only the order panel's rows publish to these buses, so a tenant without
        // the panel listens to channels nothing writes to. A platform admin has no tenant: already-finished readers.
        var tenantId = currentUser.TenantId;
        var (arrivalReader, changeReader) = tenantId is { } tenant
            ? (arrivals.Subscribe(tenant), changes.Subscribe(tenant))
            : (NoArrivals, NoChanges);

        void Unsubscribe()
        {
            notificationEventBus.Unsubscribe(userId, reader);
            if (tenantId is { } id)
            {
                arrivals.Unsubscribe(id, arrivalReader);
                changes.Unsubscribe(id, changeReader);
            }
        }

        // Await the initial-state query before opening the stream so a failure can still return a
        // real HTTP error — once the SSE body starts streaming the response status is committed.
        var initialResult = await sender.Send(new GetNotificationsQuery(), ct);
        if (initialResult.IsFailure)
        {
            Unsubscribe();
            return CustomResults.Problem(initialResult);
        }

        var serializerOptions = jsonOptions.Value.SerializerOptions;
        var initialEvent = new SseItem<string>(
            JsonSerializer.Serialize(initialResult.Value, serializerOptions),
            eventType: SseEventTypes.InitialState
        );

        return TypedResults.ServerSentEvents(
            TabStream(initialEvent, reader, arrivalReader, changeReader, serializerOptions, Unsubscribe, logger, ct)
        );
    }

    /// <summary>
    /// What one tab's stream sends: <paramref name="initialEvent"/>, then the bell's events and the tenant's new and
    /// changed orders as they come, with the keepalive, until the request ends — or until the change bus has let the tab
    /// go.
    /// </summary>
    /// <remarks>
    /// A tab the change bus let go fell behind and lost a change (<c>OrderChangeBus</c>): its stream ends once the tab's
    /// change channel has given up what it kept, which may leave a kept change or two in the merge unsent. That costs
    /// nothing: the client reconnects, and the new stream's initial event is its resync, which reads everything anew. A
    /// platform admin's order channels are finished from the start: that lets nothing go.
    /// </remarks>
    internal static IAsyncEnumerable<SseItem<string>> TabStream(
        SseItem<string> initialEvent,
        ChannelReader<NotificationSseEvent> bell,
        ChannelReader<OrderArrival> arrivals,
        ChannelReader<OrdersChanged> changes,
        JsonSerializerOptions json,
        Action unsubscribe,
        ILogger logger,
        CancellationToken ct
    )
    {
        var open = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (!changes.Completion.IsCompleted)
            _ = changes.Completion.ContinueWith(
                static (_, state) => EndQuietly((CancellationTokenSource)state!),
                open,
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );

        // The stream's end stops the drains behind it, whatever ended it.
        void Closed()
        {
            unsubscribe();
            EndQuietly(open);
            open.Dispose();
        }

        SseItem<string> Notification(NotificationSseEvent evt) =>
            new(JsonSerializer.Serialize(evt, json), eventType: SseEventTypes.Notification);

        SseItem<string> OrderArrived(OrderArrival arrival) =>
            new(JsonSerializer.Serialize(arrival, json), eventType: SseEventTypes.OrderArrived);

        SseItem<string> OrderChanged(OrdersChanged change) =>
            new(JsonSerializer.Serialize(change, json), eventType: SseEventTypes.OrderChanged);

        // The tenant's orders, new and changed, as one source beside the bell's.
        var orders = ServerSentEventStream.Merge(arrivals, OrderArrived, changes, OrderChanged, open.Token);

        return ServerSentEventStream.Stream(
            initialEvent,
            ServerSentEventStream.Merge(bell, Notification, orders, item => item, open.Token),
            item => item,
            Closed,
            logger,
            "notifications",
            open.Token
        );
    }

    /// <summary>Ends a stream's token, which its own end may have disposed already.</summary>
    private static void EndQuietly(CancellationTokenSource open)
    {
        try
        {
            open.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The stream had already ended.
        }
    }

    /// <summary>The order stream of a session with no tenant: finished before it starts, so only the bell is left.</summary>
    private static readonly ChannelReader<OrderArrival> NoArrivals = CompletedReader<OrderArrival>();

    /// <summary>The changed orders of a session with no tenant: finished before they start, as <see cref="NoArrivals"/>.</summary>
    private static readonly ChannelReader<OrdersChanged> NoChanges = CompletedReader<OrdersChanged>();

    private static ChannelReader<T> CompletedReader<T>()
    {
        var channel = Channel.CreateUnbounded<T>();
        channel.Writer.Complete();
        return channel.Reader;
    }
}
