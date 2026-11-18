using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// The order list's "Son işlem" reads each page order's latest step from one index: the timeline's key index,
    /// <c>IX_TrackedOrderEvents_TenantId_TrackedOrderId</c>, becomes
    /// <c>(TenantId, TrackedOrderId, At, Id) INCLUDE (Kind, CreatedBy)</c>, still the key's index. Index changes only;
    /// Down puts the key's own index back.
    /// </summary>
    /// <remarks>
    /// Read with a TOP(1) per order (<c>TrackedOrderReadModel</c>), a page of 25 orders read 178 pages on KuyumSmartTest
    /// with the key's index, a seek and a lookup per step and a sort per order, and 100 on a copy with this one, as many
    /// at four times the steps. A step's save writes one index row either way: 4 pages for a step, about 2,100 for a sync
    /// turn's 500, before and after.
    /// </remarks>
    public partial class OrderListReads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderEvents_TenantId_TrackedOrderId",
                table: "TrackedOrderEvents");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderEvents_TenantId_TrackedOrderId_At_Id",
                table: "TrackedOrderEvents",
                columns: new[] { "TenantId", "TrackedOrderId", "At", "Id" })
                .Annotation("SqlServer:Include", new[] { "Kind", "CreatedBy" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderEvents_TenantId_TrackedOrderId_At_Id",
                table: "TrackedOrderEvents");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderEvents_TenantId_TrackedOrderId",
                table: "TrackedOrderEvents",
                columns: new[] { "TenantId", "TrackedOrderId" });
        }
    }
}
