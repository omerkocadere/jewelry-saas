using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.PriceScreens;

namespace KuyumSmart.Application.PriceScreens.CompletePairing;

/// <summary>Whether a phone has claimed the code yet, and the screen it made if so.</summary>
/// <param name="Screen">The screen the TV's cookie is issued for; <c>null</c> while the code still waits.</param>
public sealed record PriceScreenPairingOutcome(PairedScreen? Screen)
{
    public bool Paired => Screen is not null;
}

/// <summary>What the TV is told: whether its code has been claimed. Its screen travels in the cookie, not here.</summary>
public sealed record PriceScreenPairingStatusDto(bool Paired);

/// <summary>The TV asks, every few seconds, whether its code has been claimed.</summary>
/// <remarks>
/// Only the TV that opened the code holds its secret, so only that TV learns its screen. It may ask again
/// for a minute after the first paired answer (to resend a lost answer); after that, or if unknown, expired,
/// or the secret is wrong, the code is gone and the TV must open a fresh one. A second claim attempt on an
/// already-claimed code fails only for the phone that sent it — it does not change what this answers.
/// </remarks>
public sealed record CompletePriceScreenPairingCommand(string Code, string Secret) : ICommand<PriceScreenPairingOutcome>;

internal sealed class CompletePriceScreenPairingCommandHandler(IPriceScreenPairings pairings)
    : ICommandHandler<CompletePriceScreenPairingCommand, PriceScreenPairingOutcome>
{
    public Task<Result<PriceScreenPairingOutcome>> Handle(
        CompletePriceScreenPairingCommand request,
        CancellationToken cancellationToken
    )
    {
        var poll = pairings.Poll(request.Code, request.Secret);

        return Task.FromResult(
            poll.Status switch
            {
                PairingStatus.Pending => Result.Success(new PriceScreenPairingOutcome(Screen: null)),
                PairingStatus.Paired => Result.Success(new PriceScreenPairingOutcome(poll.Screen)),
                _ => Result.Failure<PriceScreenPairingOutcome>(PriceScreenErrors.PairingCodeNotFound),
            }
        );
    }
}
