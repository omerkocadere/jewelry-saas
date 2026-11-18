using System.Data;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Infrastructure.Services.OrderTracking;

/// <summary>
/// <see cref="IDhlWriteLock"/> on SQL Server's application locks (<c>sp_getapplock</c>), owned by the open transaction of
/// the context's own connection: SQL Server releases it at commit or rollback, so nothing is released by hand.
/// </summary>
/// <remarks>
/// A tenant's resource name, so tenants never wait on one another. After the lock is granted, every read of the
/// transaction sees what the holder before it committed: it let go only by committing.
/// </remarks>
internal sealed class SqlDhlWriteLock(ApplicationDbContext context) : IDhlWriteLock
{
    /// <summary>
    /// How long a write waits for another: a 1,800-row upload is the longest, a few seconds. A write that waits longer is
    /// turned away, to ask again, rather than left hanging.
    /// </summary>
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    public async Task<bool> TryTakeAsync(CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("The DHL write lock belongs to a transaction; open one first.");

        var tenantId = context.DataScope.TenantId;
        if (tenantId is null)
            throw new InvalidOperationException("The DHL write lock is a tenant's; the unit of work has none.");

        var result = new SqlParameter("@Result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await context.Database.ExecuteSqlRawAsync(
            "EXEC @Result = sp_getapplock @Resource = @Name, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = @Timeout",
            [
                result,
                new SqlParameter("@Name", $"dhl-tenant:{tenantId}"),
                new SqlParameter("@Timeout", (int)Wait.TotalMilliseconds),
            ],
            cancellationToken
        );

        // 0 granted, 1 granted after a wait; below zero timed out, cancelled or chosen as a deadlock victim.
        return (int)result.Value >= 0;
    }
}
