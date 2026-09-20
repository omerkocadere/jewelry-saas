using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>The has gram rate a fiş is valued at, where it came from and when.</summary>
/// <param name="AsOf">
/// The quote's own moment, or <c>null</c> for a figure somebody at the counter typed — a typed rate
/// belongs to the person who typed it, and the row already carries who that was.
/// </param>
public readonly record struct ResolvedFineRate(decimal Price, PureGoldRateSource Source, DateTimeOffset? AsOf);

/// <summary>
/// The <b>one</b> owner of the has gram rate a fiş is valued at, for both registers.
/// </summary>
/// <remarks>
/// <para><b>Why one.</b> The fiş handler declares what the counter typed, and the <see cref="Valuer"/>
/// reads the rate to value every leg. With a single reading per unit of work the two cannot come
/// apart — "two answers to one question" is the mistake this module keeps making.</para>
///
/// <para><b>Both metals, through one door.</b> <c>IExchangeRateService.GetMetalGramRateAsync</c> answers
/// for has altın and has gümüş alike, so there is nothing for a second path to do. Silver used to be
/// read straight off the feed beside this class, which meant the shop's own figure could never reach a
/// silver fiş and a silver document during an outage could never report what it earned.</para>
///
/// <para><b>What the market says, or the counter in its silence — and nothing else.</b> A seller working
/// around an outage must not be able to write over a live quote: the document's profit is computed from
/// that number.</para>
///
/// <para><b>The shop's own has fiyatı is not here, and that is deliberate.</b> It is not a reading of the
/// market but shop policy, set by the owner exactly as a has çarpanı is, so it is read by
/// <see cref="TenantRateSheet"/> with the shop's other figures and laid over this by
/// <see cref="Valuer"/> — the one place the shop's board is composed over the market's. Folding it in
/// here would put a database read inside the class that answers what the feed said, and would give the
/// shop's configuration two homes.</para>
///
/// <para><b>Declare everything before reading anything.</b> The first <see cref="ForAsync"/> for a pair
/// settles that pair for the whole unit of work, so a declaration arriving afterwards could not change
/// what was already valued and would silently do nothing. It throws instead — see
/// <see cref="Declare"/>.</para>
///
/// <para>Scoped to the request: the declaration and the cache both belong to one unit of work.</para>
/// </remarks>
internal sealed class FineGramRates(IExchangeRateService exchangeRates)
{
    private readonly Dictionary<DisplayCurrency, decimal> _declared = [];
    private readonly Dictionary<(FineMetal Metal, DisplayCurrency Currency), ResolvedFineRate?> _resolved = [];

    /// <summary>
    /// Declares the has altın figure to use in the feed's silence. The handler that owns the unit of
    /// work calls this before it writes anything.
    /// </summary>
    /// <remarks>
    /// <para>Per currency, because a rate is a fact about one: a dollar tender inside a ₺ fiş wants the
    /// dollar's own has rate, and that is a different number.</para>
    ///
    /// <para><b>Gold only, and there is no silver counterpart on purpose.</b> The counter has no field
    /// for a has gümüş rate, and a shop that needs silver to keep computing through an outage sets its
    /// own has fiyatı once instead of retyping a figure on every fiş.</para>
    ///
    /// <para><b>A declaration after the first read of that pair is a bug, not a late edit.</b> The
    /// figure has already valued whatever was worked out with it, and accepting the declaration would
    /// leave a handler believing its rate was in force over figures computed without it. Loudest failure
    /// wins: a retried transaction that declares inside its own lambda used to declare a second time on
    /// the second attempt, after the first attempt had already read — this is what makes that visible
    /// instead of quietly harmless.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="currency"/>'s gold rate has already been resolved on this unit of work.
    /// </exception>
    public void Declare(DisplayCurrency currency, decimal rate)
    {
        if (_resolved.ContainsKey((FineMetal.Gold, currency)))
            throw new InvalidOperationException(
                $"The has rate for {currency} was already resolved on this unit of work. Declare before reading."
            );

        _declared[currency] = rate;
    }

    /// <summary>
    /// The rate this unit of work values <paramref name="metal"/> in <paramref name="currency"/> at, or
    /// <c>null</c> when neither the feed nor a person could answer.
    /// </summary>
    public async Task<ResolvedFineRate?> ForAsync(
        FineMetal metal,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        if (_resolved.TryGetValue((metal, currency), out var cached))
            return cached;

        // Null is cached too: nothing that answered a moment ago will have changed its mind inside one
        // unit of work. It is also what closes the door on a late Declare — the key is present either
        // way.
        var resolved = await ResolveAsync(metal, currency, cancellationToken);
        _resolved[(metal, currency)] = resolved;
        return resolved;
    }

    private async Task<ResolvedFineRate?> ResolveAsync(
        FineMetal metal,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        var fed = await exchangeRates.GetMetalGramRateAsync(metal.ToSettlementUnit(), currency, cancellationToken);

        if (fed is { Price: > 0m })
            return new ResolvedFineRate(fed.Price, PureGoldRateSource.Feed, fed.AsOf);

        // Gold only, matching Declare: nothing types a silver rate.
        return metal == FineMetal.Gold && _declared.TryGetValue(currency, out var declared) && declared > 0m
            ? new ResolvedFineRate(declared, PureGoldRateSource.Entered, AsOf: null)
            : null;
    }
}
