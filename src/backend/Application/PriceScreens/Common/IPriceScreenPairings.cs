namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>What a TV gets when it asks to be paired: the code it shows, and the secret it keeps.</summary>
/// <param name="Code">Six digits, shown large on the TV and typed on a phone.</param>
/// <param name="Secret">Never shown. Only the TV that holds it can collect the screen the code was claimed for.</param>
public sealed record PairingTicket(string Code, string Secret, DateTimeOffset ExpiresAt);

/// <summary>The screen a claimed code belongs to — what the TV's cookie is issued for.</summary>
public sealed record PairedScreen(int TenantId, int StoreId, int ScreenId);

/// <summary>Whether a phone has claimed a waiting code yet, and the screen it made if so.</summary>
/// <param name="Screen">The screen the TV's cookie is issued for; <c>null</c> while the code still waits.</param>
public sealed record PairingPoll(PairedScreen? Screen)
{
    public bool Paired => Screen is not null;
}

/// <summary>
/// The codes TVs show while they wait for a phone to claim them.
/// </summary>
/// <remarks>
/// <para><b>Memory, not the database.</b> A code lives ten minutes. A restart that loses one costs the
/// TV a fresh code and the admin a second glance at it — not worth a table, a sweep job, or a row any
/// anonymous caller could create.</para>
///
/// <para><b>The code is not the key.</b> Anyone who reads the six digits off the TV can claim it for
/// their tenant only by being that tenant's admin; nobody but the TV that opened it can collect the screen,
/// because only the TV holds the secret.</para>
/// </remarks>
public interface IPriceScreenPairings
{
    /// <returns>
    /// A fresh ticket — a full table makes way by dropping the code its TV asked about least recently — or
    /// <c>null</c> only when every code the table holds is already claimed.
    /// </returns>
    PairingTicket? Open();

    /// <summary>
    /// Whether the code is waiting to be claimed: open, unclaimed, and asked about by its TV within the
    /// last few seconds — a code no TV is showing any more would pair a screen nobody collects.
    /// </summary>
    bool IsPending(string code);

    /// <summary>Hands a waiting code to a screen. False if it expired or was claimed meanwhile.</summary>
    bool Claim(string code, PairedScreen screen);

    /// <summary>
    /// The TV's question. A paired answer is given for a minute from the first; the code is gone after it.
    /// </summary>
    /// <returns>
    /// <c>null</c> when the code is unknown, expired, already collected, or asked with the wrong secret — all
    /// the same to the TV.
    /// </returns>
    PairingPoll? Poll(string code, string secret);
}
