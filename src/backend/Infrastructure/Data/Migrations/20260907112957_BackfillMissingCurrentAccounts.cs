using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Opens a current account for every customer card that has none.
    /// </summary>
    /// <remarks>
    /// <para><b>Accounts are opened with the customer, and were not always.</b>
    /// <c>CreateCustomerCommand</c> has added one alongside every card since 2026-08-24; cards created
    /// before that got nothing, and nothing has filled them in since. On the test database that is two
    /// of five customers.</para>
    ///
    /// <para><b>What it cost.</b> The POS asks for a customer's credit standing the moment a name goes
    /// on the fiş, and a card with no account answered 404 — so picking one of those customers put
    /// "cari hesabı bulunmuyor" on the seller's screen mid-sale, naming a customer they had just chosen
    /// from a list. Worse, <c>CompleteSaleDocumentCommand</c> looked the account up for <i>every</i>
    /// named fiş, paid-up ones included, and failed with <c>Customer.NotFound</c> — a fiş that could not
    /// be completed at all, reported as a customer who does not exist.</para>
    ///
    /// <para>Both call sites now stand on their own — the read treats a missing account as "owes
    /// nothing", the write opens one — so this is a cleanup rather than the fix. It is here because a
    /// row lazily created on the first sale carries that sale's timestamp, and an account is supposed to
    /// be as old as the customer.</para>
    ///
    /// <para><b>Idempotent, and a no-op on any database whose customers all have one.</b> Soft-deleted
    /// cards are included: their history has to stay addressable, which is the same reason the
    /// customer↔account relationship is <c>Restrict</c> rather than <c>Cascade</c>.</para>
    /// </remarks>
    public partial class BackfillMissingCurrentAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // `Created` copied from the card rather than stamped now: the account existed in every sense
            // that matters from the day the customer did, and a creation date months after the
            // customer's would misread as somebody having opened it by hand.
            migrationBuilder.Sql(
                """
                INSERT INTO [CurrentAccounts] ([TenantId], [CustomerId], [IsActive], [Created], [IsDeleted])
                SELECT c.[TenantId], c.[Id], 1, c.[Created], 0
                FROM [Customers] AS c
                WHERE NOT EXISTS (
                    SELECT 1 FROM [CurrentAccounts] AS a WHERE a.[CustomerId] = c.[Id]
                );
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deliberately empty. Which accounts this created is not recorded anywhere, and an account
            // with entries behind it is a customer's ledger — guessing at a set to delete could take one
            // with it. Leaving them costs an empty row per customer, which is what the schema wants
            // anyway.
        }
    }
}
