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
        protected override void Up(MigrationBuilder migrationBuilder) => EveryPlanToCore(migrationBuilder);

        /// <summary>
        /// Back to the old numbering, where bit 2 is Rfid: a plan sold with Marketplace (2 or 3) after this migration
        /// would hand the counter's RFID screens to a shop that bought the online orders. So the way back is the way in —
        /// every plan and snapshot to Core (1), the one value both numberings read alike and the one the old domain forced
        /// on every plan anyway. The old add-ons are not restored: which plan had them is gone, and granting them back
        /// blindly would invent sales.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder) => EveryPlanToCore(migrationBuilder);

        /// <summary>Core (1) on every plan and every period's snapshot — the one value both numberings read alike.</summary>
        private static void EveryPlanToCore(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [SubscriptionPlans] SET [EnabledModules] = 1;");
            migrationBuilder.Sql("UPDATE [SubscriptionPeriods] SET [EnabledModulesSnapshot] = 1;");
        }
    }
}
