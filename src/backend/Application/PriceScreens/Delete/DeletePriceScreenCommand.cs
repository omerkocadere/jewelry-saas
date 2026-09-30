using KuyumSmart.Domain.PriceScreens;

namespace KuyumSmart.Application.PriceScreens.Delete;

/// <summary>Take a screen down. Its TV hears <c>screen-closed</c> on its next tick and shows its pairing code.</summary>
public sealed record DeletePriceScreenCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.PriceScreens];
}

internal sealed class DeletePriceScreenCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeletePriceScreenCommand>
{
    public async Task<Result> Handle(DeletePriceScreenCommand request, CancellationToken cancellationToken)
    {
        var screen = await context.PriceScreens.SingleOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
        if (screen is null)
            return Result.Failure(PriceScreenErrors.NotFound(request.Id));

        context.PriceScreens.Remove(screen);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
