using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Screens a card against the freeze list, opens a review for each new match, and says whether to hold.</summary>
/// <remarks>
/// <para><b>Fresh for a transaction, as is for a rescan.</b> A sale, a card save and an invoice first make sure the list
/// is at most <see cref="FreezeListOptions.FreshFor"/> old; a rescan after a list change has just read it.</para>
/// <para><b>Held while any current hit is pending or confirmed.</b> A hit the owner called "somebody else" for this card
/// as it reads holds nothing; a hit that has left the list is no hit.</para>
/// <para><b>Recorded either way.</b> Every screening is a row naming the version read, so an audit can be shown what the
/// sale was checked against.</para>
/// <para><b>A tenant's own.</b> Runs in the scope of the tenant whose card it is — its own request's, or the one the
/// daily rescan opens for the card. The tenant filter narrows what it reads, and the scope's tenant is the one its rows
/// name; outside a tenant's scope there is no card to screen, and it refuses.</para>
/// <para><b>Not for a tenant MASAK is off for</b> (<see cref="TenantSettings.ComplianceEnabled"/>): nothing is
/// screened, recorded or held there, and a review opened while it was on holds nothing either.</para>
/// </remarks>
internal sealed class FreezeListScreener(
    IApplicationDbContext context,
    FreezeListRefresher refresher,
    FreezeListIndexCache cache,
    ComplianceNotifier notifier,
    TimeProvider timeProvider,
    IOptions<FreezeListOptions> options
) : IComplianceScreening
{
    public async Task<bool> ScreenAsync(
        int counterpartyId,
        ScreeningTrigger trigger,
        CancellationToken cancellationToken
    )
    {
        var tenantId =
            context.DataScope.TenantId
            ?? throw new InvalidOperationException("A card is screened in the scope of the tenant it belongs to.");

        if (!await context.IsComplianceEnabledAsync(cancellationToken))
            return false;

        var freshness =
            trigger == ScreeningTrigger.ListChanged
                ? null
                : await refresher.EnsureFreshAsync(options.Value.FreshFor, cancellationToken);

        // A deleted card too: an invoice for its old fiş still goes to that person, and a held card deleted afterwards is
        // still held — only the owner's decision lets it go.
        var card = await context
            .Counterparties.WithDeleted()
            .Where(c => c.Id == counterpartyId)
            .Select(c => new CardIdentity(c.FullName, c.NationalId, c.TaxNumber))
            .FirstOrDefaultAsync(cancellationToken);
        if (card is null)
            return false;

        var index = await cache.GetAsync(context, cancellationToken);
        var hits = index.Match(card);

        // Two screenings of one card at once both try to open the same review; the unique index lets one in and the
        // other reads it on its second pass.
        (bool Held, int? Opened) outcome;
        try
        {
            outcome = await RecordOnceAsync();
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            outcome = await RecordOnceAsync();
        }

        Task<(bool Held, int? Opened)> RecordOnceAsync() =>
            RecordAsync(tenantId, counterpartyId, trigger, card, index, hits, freshness, cancellationToken);

        if (outcome.Opened is { } matchId)
            await notifier.ReviewRequestedAsync(matchId, cancellationToken);

        if (freshness is { Stale: true } && trigger is ScreeningTrigger.SaleCompletion or ScreeningTrigger.InvoiceIssue)
            await notifier.ListUnavailableAsync(freshness.LastConfirmedAt, cancellationToken);

        return outcome.Held;
    }

    private async Task<(bool Held, int? Opened)> RecordAsync(
        int tenantId,
        int counterpartyId,
        ScreeningTrigger trigger,
        CardIdentity card,
        FreezeListIndex index,
        IReadOnlyList<FreezeListHit> hits,
        FreezeListFreshness? freshness,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var reviews = await context
            .FreezeListMatches.Where(m => m.CounterpartyId == counterpartyId)
            .ToListAsync(cancellationToken);

        // A card held for an entry — waiting for the owner, or confirmed by them — stays held for it when somebody edits
        // the card, for as long as the entry is on the list as it was: only the owner lets a card go. Without this,
        // retyping the TC or a letter of the name at the counter would clear the card and tell nobody.
        var toCheck = hits.ToList();
        foreach (var holding in reviews.Where(m => m.Holds))
            if (
                toCheck.TrueForAll(hit => hit.EntryFingerprint != holding.EntryFingerprint)
                && index.Find(holding.EntryFingerprint) is { } entry
            )
                toCheck.Add(new FreezeListHit(entry, holding.Kind, holding.EntryFingerprint));

        // A waiting review is about one card as it read and one entry as it reads. Once either has moved it asks nothing
        // any more; the card's new reading, still held for the same entry, has a review of its own below.
        var current = toCheck.Select(hit => hit.EntryFingerprint).ToHashSet(StringComparer.Ordinal);
        foreach (
            var stale in reviews.Where(m =>
                m.Status == FreezeListMatchStatus.Pending
                && (m.CardFingerprint != card.Fingerprint || !current.Contains(m.EntryFingerprint))
            )
        )
            stale.Supersede();

        var held = false;
        FreezeListMatch? firstOpened = null;
        foreach (var hit in toCheck)
        {
            // By what the entry says, not by its row number: MASAK numbers by position, and a number is not an identity.
            var match = reviews.Find(m =>
                m.CardFingerprint == card.Fingerprint && m.EntryFingerprint == hit.EntryFingerprint
            );
            if (match is null)
            {
                match = FreezeListMatch.Open(
                    tenantId,
                    counterpartyId,
                    hit.Entry,
                    hit.Kind,
                    hit.EntryFingerprint,
                    card.Fingerprint,
                    now
                );
                context.FreezeListMatches.Add(match);
                firstOpened ??= match;
            }
            else if (match.Status == FreezeListMatchStatus.Superseded)
            {
                // The card is exactly as it read when this was asked: asked again, and held.
                match.Reopen();
                firstOpened ??= match;
            }

            held |= match.Holds;
        }

        context.FreezeListScreenings.Add(
            new FreezeListScreening
            {
                TenantId = tenantId,
                CounterpartyId = counterpartyId,
                VersionId = index.VersionId,
                ScreenedAt = now,
                Trigger = trigger,
                Held = held,
                ListWasStale = freshness?.Stale ?? false,
            }
        );
        await context.SaveChangesAsync(cancellationToken);
        return (held, firstOpened?.Id);
    }
}
