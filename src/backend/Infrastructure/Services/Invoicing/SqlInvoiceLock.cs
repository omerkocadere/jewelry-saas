using System.Data;
using KuyumSmart.Application.Common.Interfaces.Invoicing;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Infrastructure.Services.Invoicing;

/// <summary>
/// <see cref="IInvoiceLock"/> on SQL Server's application locks (<c>sp_getapplock</c>), on a connection of its own. The
/// lock is that connection's session's, so a server that dies mid-conversation never leaves an invoice held.
/// </summary>
/// <remarks>
/// Released by name before the connection goes back to the pool: a pooled session lives on after <c>Close</c>, and with
/// it a lock nobody would release. A connection that cannot release is taken out of the pool instead.
/// </remarks>
internal sealed class SqlInvoiceLock(ApplicationDbContext context) : IInvoiceLock
{
    /// <summary>
    /// How long a look waits for another to finish with the invoice: a question and the ikas write that may follow take a
    /// few seconds. A send left to run out holds it for up to <see cref="InvoicingOptions.PayFlexTimeout"/>, and a look
    /// then is turned away, to ask again.
    /// </summary>
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public async Task<IAsyncDisposable?> TryHoldAsync(int invoiceId, CancellationToken cancellationToken)
    {
        var resource = $"invoicing-invoice:{invoiceId}";
        var connection = new SqlConnection(context.Database.GetConnectionString());
        try
        {
            await connection.OpenAsync(cancellationToken);

            await using var acquire = Procedure(connection, "sp_getapplock", resource);
            acquire.Parameters.AddWithValue("@LockMode", "Exclusive");
            acquire.Parameters.AddWithValue("@LockTimeout", (int)Wait.TotalMilliseconds);
            acquire.CommandTimeout = (int)Wait.TotalSeconds + 5;
            var granted = acquire.Parameters.Add(new SqlParameter("@Result", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue });
            await acquire.ExecuteNonQueryAsync(cancellationToken);

            // 0 granted, 1 granted after a wait; below zero timed out, cancelled or chosen as a deadlock victim.
            if ((int)granted.Value >= 0)
                return new Hold(connection, resource);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        await connection.DisposeAsync();
        return null;
    }

    private static SqlCommand Procedure(SqlConnection connection, string name, string resource)
    {
        var command = new SqlCommand(name, connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.AddWithValue("@Resource", resource);
        command.Parameters.AddWithValue("@LockOwner", "Session");
        return command;
    }

    private sealed class Hold(SqlConnection connection, string resource) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var release = Procedure(connection, "sp_releaseapplock", resource);
                await release.ExecuteNonQueryAsync(CancellationToken.None);
            }
            catch (SqlException)
            {
                // Not released: its session must end rather than wait in the pool, holding the invoice.
                SqlConnection.ClearPool(connection);
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
