using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Narrows <c>Products.Code</c> from nvarchar(20) to nvarchar(9) — the longest code this system
    /// has ever generated (the retired <c>{3 letters}-{5 digits}</c> format; current ones are eight).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The index drop/recreate around the ALTER is required, not defensive. SQL Server: <em>"You can't
    /// change the data type of columns included in an index unless the column is a varchar, nvarchar,
    /// or varbinary data type, and the new size is equal to or larger than the old size."</em>
    /// <c>Code</c> carries two indexes, so the scaffolded bare <c>AlterColumn</c> fails with error 5074
    /// on every database regardless of what the rows contain.
    /// </para>
    /// <para>
    /// It still fails on data if any row is longer than nine. Check before deploying:
    /// <c>SELECT COUNT(*) FROM Products WHERE LEN(Code) > 9</c> — hand-typed codes were free up to
    /// twenty until now, so this is not hypothetical on a database with history.
    /// </para>
    /// </remarks>
    public partial class NarrowProductCodeToNineChars : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Products_Code", table: "Products");

            migrationBuilder.DropIndex(name: "IX_Products_TenantId_Code", table: "Products");

            migrationBuilder.AlterColumn<string>(
                name: "Code",
                table: "Products",
                type: "nvarchar(9)",
                maxLength: 9,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20
            );

            migrationBuilder.CreateIndex(name: "IX_Products_Code", table: "Products", column: "Code");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Code",
                table: "Products",
                columns: new[] { "TenantId", "Code" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Products_Code", table: "Products");

            migrationBuilder.DropIndex(name: "IX_Products_TenantId_Code", table: "Products");

            migrationBuilder.AlterColumn<string>(
                name: "Code",
                table: "Products",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(9)",
                oldMaxLength: 9
            );

            migrationBuilder.CreateIndex(name: "IX_Products_Code", table: "Products", column: "Code");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Code",
                table: "Products",
                columns: new[] { "TenantId", "Code" },
                unique: true
            );
        }
    }
}
