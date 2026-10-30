namespace KuyumSmart.Domain.PriceScreens;

public static class PriceScreenErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("PriceScreen.Get.NotFound", "Price screen with ID {0} was not found.", id);

    /// <summary>The code is unknown, expired, or already claimed — the TV shows a fresh one either way.</summary>
    public static readonly Error PairingCodeNotFound = Error.NotFound(
        "PriceScreen.Pair.CodeNotFound",
        "This pairing code is unknown or has expired. Check the code on the TV and try again."
    );

    /// <summary>Too many codes are already waiting to be claimed; the TV asks again shortly.</summary>
    public static readonly Error PairingUnavailable = Error.ServiceUnavailable(
        "PriceScreen.Pair.Unavailable",
        "Pairing is busy right now. The screen will show a code in a moment."
    );

    /// <summary>
    /// The currency notice is the tenant's own liability, accepted in its admin's name — never by a
    /// SuperAdmin standing in for that admin.
    /// </summary>
    public static readonly Error ImpersonatedConsent = Error.Forbidden(
        "PriceScreen.Currencies.ImpersonatedConsent",
        "The legal notice must be accepted by the tenant's own admin, not in a support session."
    );

    /// <summary>The tenant's subscription has lapsed to payment-only access; its screens go dark with it.</summary>
    public static readonly Error SubscriptionInactive = Error.Forbidden(
        "PriceScreen.Subscription.Inactive",
        "The tenant's subscription is not active, so its price screens are paused."
    );
}
