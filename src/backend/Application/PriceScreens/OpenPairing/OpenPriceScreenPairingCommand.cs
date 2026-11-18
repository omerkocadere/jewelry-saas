using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.PriceScreens;

namespace KuyumSmart.Application.PriceScreens.OpenPairing;

/// <summary>A TV with no screen cookie asks for a code to show.</summary>
/// <remarks>
/// Anonymous by nature — the TV belongs to no tenant until a phone claims its code — so it touches no
/// tenant's data. The table it writes to is in memory, bounded, and rate-limited per address at the door.
/// </remarks>
public sealed record OpenPriceScreenPairingCommand : ICommand<PairingTicket>;

internal sealed class OpenPriceScreenPairingCommandHandler(IPriceScreenPairings pairings)
    : ICommandHandler<OpenPriceScreenPairingCommand, PairingTicket>
{
    public Task<Result<PairingTicket>> Handle(
        OpenPriceScreenPairingCommand request,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult(
            pairings.Open() is { } ticket
                ? Result.Success(ticket)
                : Result.Failure<PairingTicket>(PriceScreenErrors.PairingUnavailable)
        );
}
