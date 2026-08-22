using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.Vaults;

/// <summary>
/// A user who may work a drawer. The composite primary key <c>(VaultId, UserId)</c> guarantees one
/// row per pair.
/// </summary>
/// <remarks>
/// <para>This table <b>is</b> the authorization rule for every drawer operation — see
/// <see cref="Vault"/> for why it cannot be a claim. A handler that forgets to consult it gives every
/// seller in the tenant the run of every drawer, and nothing in the response says so.</para>
///
/// <para>Tenant isolation is inherited from the parent <see cref="Vault"/> — no direct
/// <c>TenantId</c> column, the same as <c>InventoryStockParticipant</c>.</para>
/// </remarks>
public class VaultUser
{
    public int VaultId { get; set; }
    public int UserId { get; set; }

    public DateTimeOffset AssignedAt { get; set; }

    public virtual Vault Vault { get; set; } = null!;
    public virtual IUser? User { get; set; }
}
