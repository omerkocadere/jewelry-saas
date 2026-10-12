using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFreezeListScreening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FreezeListEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    SourceNumber = table.Column<int>(type: "int", nullable: false),
                    Section = table.Column<int>(type: "int", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    OtherNames = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IdentityText = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Nationality = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OtherNationality = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BirthDate = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BirthPlace = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    MotherName = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FatherName = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Organization = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Decision = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreezeListEntries", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "FreezeListMatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CounterpartyId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    CardFingerprint = table.Column<string>(
                        type: "varchar(64)",
                        unicode: false,
                        maxLength: 64,
                        nullable: false
                    ),
                    EntryFingerprint = table.Column<string>(
                        type: "varchar(64)",
                        unicode: false,
                        maxLength: 64,
                        nullable: false
                    ),
                    EntrySourceNumber = table.Column<int>(type: "int", nullable: false),
                    EntrySection = table.Column<int>(type: "int", nullable: false),
                    EntryFullName = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    EntryOtherNames = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    EntryIdentityText = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    EntryNationality = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EntryBirthDate = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EntryBirthPlace = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    EntryMotherName = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EntryFatherName = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EntryOrganization = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    EntryDecision = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    FirstSeenAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DecidedByUserId = table.Column<int>(type: "int", nullable: true),
                    DecidedByFullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DecisionReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreezeListMatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FreezeListMatches_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "FreezeListVersions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    FetchedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ContentHash = table.Column<string>(
                        type: "varchar(64)",
                        unicode: false,
                        maxLength: 64,
                        nullable: false
                    ),
                    EntryCount = table.Column<int>(type: "int", nullable: false),
                    UnSecurityCouncilCount = table.Column<int>(type: "int", nullable: false),
                    ForeignRequestCount = table.Column<int>(type: "int", nullable: false),
                    DomesticCount = table.Column<int>(type: "int", nullable: false),
                    WeaponsOfMassDestructionCount = table.Column<int>(type: "int", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreezeListVersions", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "FreezeListScreenings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CounterpartyId = table.Column<int>(type: "int", nullable: false),
                    VersionId = table.Column<int>(type: "int", nullable: true),
                    ScreenedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Trigger = table.Column<int>(type: "int", nullable: false),
                    Held = table.Column<bool>(type: "bit", nullable: false),
                    ListWasStale = table.Column<bool>(type: "bit", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreezeListScreenings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FreezeListScreenings_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_FreezeListScreenings_FreezeListVersions_VersionId",
                        column: x => x.VersionId,
                        principalTable: "FreezeListVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "FreezeListStatuses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    LastAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastConfirmedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ConsecutiveFailures = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    LastRescannedVersionId = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreezeListStatuses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FreezeListStatuses_FreezeListVersions_LastRescannedVersionId",
                        column: x => x.LastRescannedVersionId,
                        principalTable: "FreezeListVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.InsertData(
                table: "FreezeListStatuses",
                columns: new[]
                {
                    "Id",
                    "ConsecutiveFailures",
                    "LastAttemptAt",
                    "LastConfirmedAt",
                    "LastError",
                    "LastRescannedVersionId",
                },
                values: new object[] { 1, 0, null, null, null, null }
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListEntries_SourceNumber",
                table: "FreezeListEntries",
                column: "SourceNumber",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListMatches_CounterpartyId",
                table: "FreezeListMatches",
                column: "CounterpartyId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListMatches_TenantId_CounterpartyId_EntryFingerprint_CardFingerprint",
                table: "FreezeListMatches",
                columns: new[] { "TenantId", "CounterpartyId", "EntryFingerprint", "CardFingerprint" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListMatches_TenantId_Status_Created",
                table: "FreezeListMatches",
                columns: new[] { "TenantId", "Status", "Created" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListScreenings_CounterpartyId",
                table: "FreezeListScreenings",
                column: "CounterpartyId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListScreenings_TenantId_CounterpartyId_ScreenedAt",
                table: "FreezeListScreenings",
                columns: new[] { "TenantId", "CounterpartyId", "ScreenedAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListScreenings_VersionId",
                table: "FreezeListScreenings",
                column: "VersionId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_FreezeListStatuses_LastRescannedVersionId",
                table: "FreezeListStatuses",
                column: "LastRescannedVersionId"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "FreezeListEntries");

            migrationBuilder.DropTable(name: "FreezeListMatches");

            migrationBuilder.DropTable(name: "FreezeListScreenings");

            migrationBuilder.DropTable(name: "FreezeListStatuses");

            migrationBuilder.DropTable(name: "FreezeListVersions");
        }
    }
}
