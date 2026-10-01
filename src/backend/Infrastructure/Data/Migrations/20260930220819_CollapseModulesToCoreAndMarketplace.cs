using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CollapseModulesToCoreAndMarketplace : Migration
    {
        /// <summary>
        /// The modules collapse to two product areas: Core (everything, RFID and AI Studio included) = 1 and
        /// Marketplace (ikas) = 2. Every plan saved before this had Core forced on by the domain, so every existing
        /// plan — and every billing period's snapshot of one — is the counter and nothing else, i.e. 1. The old bits
        /// (Rfid 2, Ecommerce 4, EInvoice 8, Accounting 16, AiStudio 32) are dropped: bit 2 now means Marketplace,
        /// and leaving an old Rfid bit behind would hand a shop the online orders it never bought.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [SubscriptionPlans] SET [EnabledModules] = 1;");
            migrationBuilder.Sql("UPDATE [SubscriptionPeriods] SET [EnabledModulesSnapshot] = 1;");
        }

        /// <summary>
        /// Nothing to restore: which add-ons a plan had is gone, and granting them back blindly would invent sales.
        /// Core (1) means the same under both numberings, so rolling the code back leaves every plan valid.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deliberately empty — see the summary: the old add-on flags cannot be recovered, only invented.
        }
    }
}
