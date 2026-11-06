using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The entries of the tenant's own lists an order is held to — a cancel reason, a payment note — for the tests that
/// cancel an order or give it a note.
/// </summary>
/// <remarks>
/// <para><b>Two worlds.</b> A test of the domain has no database: <see cref="Reason"/> builds the entity and gives it an
/// id, which is all <see cref="TrackedOrder.Cancel"/> reads (the id it holds, the words its step repeats). A test on the
/// database needs the row: the order holds its reason by the pair (tenant, id), so the row must exist in the same
/// tenant before the order is saved — <see cref="CancelReasonAsync"/> finds it or makes it, and hands the entity back to
/// pass to <c>Cancel</c>.</para>
///
/// <para><b>Find or make, never twice.</b> A name is once in a tenant's list, retired entries included, so asking for
/// the same entry again reads it. The entity returned is detached and read only for its id and name.</para>
///
/// <para><b>A tenant that is to start with the defaults must not be given an entry here:</b> a tenant with one active
/// entry is never given the defaults (<c>OrderChoiceStore.EnsureCancelReasonsAsync</c>). A test that cancels through the
/// handler with the defaults' words leaves the tenant's list empty and lets the handler make them.</para>
/// </remarks>
internal static class TestChoices
{
    /// <summary>The first of the reasons a new tenant starts with — the one most tests cancel with.</summary>
    public static readonly string ReasonName = OrderCancelReason.Defaults[0];

    /// <summary>A reason for a test with no database: numbered as the table would have numbered it.</summary>
    public static OrderCancelReason Reason(string? name = null, int id = 1)
    {
        var reason = OrderCancelReason.Create(name ?? ReasonName);
        reason.Id = id;
        return reason;
    }

    /// <summary>
    /// The tenant's cancel reason of this name, made when it has none: the entity to cancel an order with before the order
    /// is saved. One that exists is returned as it is, retired or not.
    /// </summary>
    public static async Task<OrderCancelReason> CancelReasonAsync(
        this SqlServerFixture fixture,
        FakeCurrentUser tenant,
        string? name = null,
        bool isActive = true
    )
    {
        var words = (name ?? ReasonName).Trim();
        await using var db = fixture.CreateContext(tenant);
        var reason = await db.OrderCancelReasons.FirstOrDefaultAsync(r => r.Name == words);
        if (reason is not null)
            return reason;

        reason = OrderCancelReason.Create(words, isActive);
        db.OrderCancelReasons.Add(reason);
        await db.SaveChangesAsync();
        return reason;
    }

    /// <summary>
    /// The words of the payment note an order holds by id, as a form names it (the commands take the words, never the id);
    /// null for an order with none. For a test that sends an order's own terms back.
    /// </summary>
    public static async Task<string?> PaymentNoteWordsAsync(this IApplicationDbContext db, int? id) =>
        id is { } held
            ? await db.OrderPaymentNotes.Where(n => n.Id == held).Select(n => n.Name).SingleAsync()
            : null;
}
