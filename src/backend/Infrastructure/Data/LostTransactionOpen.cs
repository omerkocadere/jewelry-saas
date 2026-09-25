using KuyumSmart.Infrastructure.Data.Configurations;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Infrastructure.Data;

/// <summary>
/// Two writers opening the same drawer transaction at once — told apart from every other failed save.
/// </summary>
/// <remarks>
/// <para><b>What it is.</b> <c>VaultPosting.EnsureTransactionAsync</c> looks for the header a source has
/// on a drawer and opens one when there is none. Two writers can both look, both find nothing and both
/// open one; the unique index <see cref="VaultTransactionConfiguration.OneHeaderPerSource"/> lets the
/// first save through and refuses the second. That is a lost optimistic race, exactly like a balance
/// whose row version moved, and it gets the same answer: the handlers' existing
/// <see cref="DbUpdateConcurrencyException"/> path, a retryable conflict rather than a 500.</para>
///
/// <para><b>Here, not in the handlers.</b> Recognising it means reading a SQL Server error number, which
/// is the provider's business; translated at the context, the Application layer sees only EF's own
/// concurrency exception and keeps no opinion about SQL Server.</para>
///
/// <para><b>Only this index.</b> Every other unique violation — a balance row opened twice, a duplicate
/// fiş number — stays the <see cref="DbUpdateException"/> it was: those have answers of their own, or
/// are bugs, and none of them is this race.</para>
/// </remarks>
internal static class LostTransactionOpen
{
    /// <summary>
    /// SQL Server error 2601: "Cannot insert duplicate key row in object '%.*ls' with unique index
    /// '%.*ls'. The duplicate key value is %ls." — a unique <i>index</i>, as this one is (2627 is the
    /// constraint form).
    /// </summary>
    private const int DuplicateKeyInUniqueIndex = 2601;

    /// <remarks>
    /// The index is found by its bare name. SQL Server words the message in the login's language, and not
    /// every language quotes the name — the German text reads "…eindeutigen IX_…-Index" — so matching the
    /// quoted form would turn this race back into a 500 on such a login. The name is unique in the schema,
    /// which is all the match needs.
    /// </remarks>
    public static bool Is(DbUpdateException exception) =>
        exception is not DbUpdateConcurrencyException
        && exception.InnerException is SqlException sql
        && sql.Errors.Cast<SqlError>()
            .Any(error =>
                error.Number == DuplicateKeyInUniqueIndex
                && error.Message.Contains(VaultTransactionConfiguration.OneHeaderPerSource, StringComparison.Ordinal)
            );

    /// <summary>The same failure, as the conflict every handler already answers.</summary>
    public static DbUpdateConcurrencyException AsConflict(DbUpdateException exception) =>
        new("Another writer opened the same drawer transaction first; read it again and retry.", exception);
}
