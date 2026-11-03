using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// The Kargolar list's index (<c>IX_DhlParcels_TenantId_WaitReason_ShippedOn</c>, a tenant's parcels by tab and ship
    /// day) carries what the search box reads — <c>SearchKey</c>, the folded recipient and province, and the tracking
    /// number — so a search scans the tenant's range of its tab in the index alone, never the table's rows.
    /// </summary>
    public partial class DhlParcelSearchIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_DhlParcels_TenantId_WaitReason_ShippedOn", table: "DhlParcels");

            migrationBuilder
                .CreateIndex(
                    name: "IX_DhlParcels_TenantId_WaitReason_ShippedOn",
                    table: "DhlParcels",
                    columns: new[] { "TenantId", "WaitReason", "ShippedOn" }
                )
                .Annotation("SqlServer:Include", new[] { "SearchKey", "TrackingNumber" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_DhlParcels_TenantId_WaitReason_ShippedOn", table: "DhlParcels");

            migrationBuilder.CreateIndex(
                name: "IX_DhlParcels_TenantId_WaitReason_ShippedOn",
                table: "DhlParcels",
                columns: new[] { "TenantId", "WaitReason", "ShippedOn" }
            );
        }
    }
}
