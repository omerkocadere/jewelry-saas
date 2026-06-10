using KuyumSmart.Domain.Transfers;

namespace KuyumSmart.Application.Transfers.Cancel;

public sealed record CancelTransferRequestCommand(int TransferRequestId) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class CancelTransferRequestCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : ICommandHandler<CancelTransferRequestCommand>
{
    public async Task<Result> Handle(CancelTransferRequestCommand request, CancellationToken cancellationToken)
    {
        var transferRequest = await dbContext.TransferRequests.FirstOrDefaultAsync(
            x => x.Id == request.TransferRequestId,
            cancellationToken
        );

        if (transferRequest is null)
            return Result.Failure(TransferRequestErrors.NotFound(request.TransferRequestId));

        if (transferRequest.Status != TransferRequestStatus.Pending)
            return Result.Failure(TransferRequestErrors.NotPending);

        // Cancellation is reserved for the person who created the request — whoever opened it
        // cancels it. This holds for every role (even TenantAdmin): nobody can cancel someone
        // else's request. To stop another user's request, a reviewer rejects it instead.
        if (!transferRequest.IsRequestedBy(currentUser.UserId))
            return Result.Failure(TransferRequestErrors.Forbidden);

        transferRequest.Status = TransferRequestStatus.Cancelled;
        // Record who performed the cancellation and when, for audit purposes.
        transferRequest.ReviewedByUserId = currentUser.UserId!.Value;
        transferRequest.ReviewedAt = DateTimeOffset.UtcNow;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A concurrent Approve, Reject, or duplicate Cancel already changed the RowVersion.
            return Result.Failure(TransferRequestErrors.StatusChanged);
        }

        return Result.Success();
    }
}
