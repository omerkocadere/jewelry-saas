namespace KuyumSmart.Application.PriceScreens.Touch;

/// <summary>Stamp the moment a TV was last connected — what the admin screen's online badge reads.</summary>
/// <remarks>
/// A single UPDATE, not a load-and-save: it runs as a TV connects and every few minutes while it stays
/// connected, and nothing about it needs the audit stamps a tracked save would write. The tenant filter
/// still narrows it, so a screen id from another tenant touches nothing.
/// </remarks>
public sealed record TouchPriceScreenCommand(int ScreenId) : ICommand, ITenantScoped;

internal sealed class TouchPriceScreenCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<TouchPriceScreenCommand>
{
    public async Task<Result> Handle(TouchPriceScreenCommand request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        await context
            .PriceScreens.Where(screen => screen.Id == request.ScreenId)
            .ExecuteUpdateAsync(set => set.SetProperty(screen => screen.LastSeenAt, now), cancellationToken);

        return Result.Success();
    }
}
