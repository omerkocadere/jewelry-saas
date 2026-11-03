using System;
using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// The Kargolar page as a table: an upload's journal line keeps the days its report covered
    /// (<c>DhlUpload.RangeFrom</c>, <c>RangeTo</c> — both or neither, the first not after the last), and a parcel keeps its
    /// recipient and province folded for the search box (<c>DhlParcel.SearchKey</c>). The parcels already kept are folded
    /// here by <see cref="TurkishNameKeys.Map"/>, the app's own fold letter by letter, or the migration stops before any key
    /// is kept if one holds a letter the map cannot fold. Uploads made before keep no days: their files are gone.
    /// </summary>
    public partial class DhlUploadRanges : Migration
    {
        /// <summary>How many parcels the message of <see cref="GuardFoldableSql"/> names; it counts the rest.</summary>
        internal const int ListedRows = 20;

        /// <summary>
        /// No parcel of <paramref name="parcels"/> holds a recipient or province with a letter <see cref="TurkishNameKeys.Map"/>
        /// cannot fold, or the migration stops here and names the parcels: a key folded otherwise than the app folds a typed
        /// term is a parcel the search box never finds.
        /// </summary>
        internal static string GuardFoldableSql(string parcels)
        {
            var unfoldable =
                $"({TurkishNameKeys.UnfoldableSql("RecipientName")} OR {TurkishNameKeys.UnfoldableSql("City")})";
            return $"""
                DECLARE @rows int = (SELECT COUNT(*) FROM {parcels} WHERE {unfoldable});
                IF @rows > 0
                BEGIN
                    DECLARE @listed nvarchar(max) = (
                        SELECT STRING_AGG(CONVERT(nvarchar(max), CONCAT(N'tenant ', f.TenantId, N' #', f.Id)), N', ')
                                   WITHIN GROUP (ORDER BY f.TenantId, f.Id)
                        FROM (SELECT TOP ({ListedRows}) TenantId, Id FROM {parcels} WHERE {unfoldable} ORDER BY TenantId, Id) f);
                    DECLARE @message nvarchar(2048) = CONCAT(
                        N'DhlUploadRanges: ', @rows, N' DHL parcels hold a letter in the recipient or the province that ',
                        N'folds into more than one (', @listed,
                        CASE WHEN @rows > {ListedRows} THEN CONCAT(N'; ', @rows - {ListedRows}, N' more') ELSE N'' END,
                        N'); no search key is kept.');
                    THROW 50000, @message, 1;
                END
                """;
        }

        /// <summary>Every parcel's key: its recipient and its province folded by <see cref="TurkishNameKeys.Map"/>, apart.</summary>
        internal static string FillSearchKeysSql(string parcels) =>
            $"""
                DECLARE @from nvarchar(4000) = {TurkishNameKeys.Hex(TurkishNameKeys.Map.From)},
                        @to nvarchar(4000) = {TurkishNameKeys.Hex(TurkishNameKeys.Map.To)};
                UPDATE {parcels} SET SearchKey = LEFT(
                    CONCAT({TurkishNameKeys.Folded("RecipientName")}, NCHAR({(int)
                    DhlParcel.SearchKeySeparator}), {TurkishNameKeys.Folded("City")}),
                    {DhlParcel.SearchKeyMaxLength});
                """;

        /// <summary>
        /// A step wrapped in <c>EXEC</c>, as <see cref="TurkishNameKeys"/>' are: the idempotent script puts every step inside
        /// <c>IF … BEGIN … END</c>, and the column it fills is added by the step before.
        /// </summary>
        private static void Exec(MigrationBuilder migrationBuilder, string sql) =>
            migrationBuilder.Sql($"EXEC(N'{sql.Replace("'", "''")}')");

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(name: "RangeFrom", table: "DhlUploads", type: "date", nullable: true);

            migrationBuilder.AddColumn<DateOnly>(name: "RangeTo", table: "DhlUploads", type: "date", nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DhlUploads_Range",
                table: "DhlUploads",
                sql: "([RangeFrom] IS NULL AND [RangeTo] IS NULL) OR ([RangeFrom] IS NOT NULL AND [RangeTo] IS NOT NULL AND [RangeFrom] <= [RangeTo])"
            );

            // The key, empty; every parcel's folded, or none if one cannot be — before the column is made NOT NULL, so
            // nothing is left half done.
            migrationBuilder.AddColumn<string>(
                name: "SearchKey",
                table: "DhlParcels",
                type: "nvarchar(301)",
                maxLength: 301,
                nullable: true,
                collation: "Latin1_General_100_BIN2"
            );

            Exec(migrationBuilder, GuardFoldableSql("[DhlParcels]"));
            Exec(migrationBuilder, FillSearchKeysSql("[DhlParcels]"));

            migrationBuilder.AlterColumn<string>(
                name: "SearchKey",
                table: "DhlParcels",
                type: "nvarchar(301)",
                maxLength: 301,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(301)",
                oldMaxLength: 301,
                oldNullable: true,
                oldCollation: "Latin1_General_100_BIN2"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "CK_DhlUploads_Range", table: "DhlUploads");

            migrationBuilder.DropColumn(name: "RangeFrom", table: "DhlUploads");

            migrationBuilder.DropColumn(name: "RangeTo", table: "DhlUploads");

            migrationBuilder.DropColumn(name: "SearchKey", table: "DhlParcels");
        }
    }
}
