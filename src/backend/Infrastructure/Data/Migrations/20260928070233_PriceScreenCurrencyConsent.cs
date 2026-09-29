using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PriceScreenCurrencyConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PriceScreenCurrencyConsentAt",
                table: "TenantSettings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PriceScreenCurrencyConsentBy",
                table: "TenantSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ShowCurrenciesOnPriceScreens",
                table: "TenantSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PriceScreenCurrencyConsentAt",
                table: "TenantSettings");

            migrationBuilder.DropColumn(
                name: "PriceScreenCurrencyConsentBy",
                table: "TenantSettings");

            migrationBuilder.DropColumn(
                name: "ShowCurrenciesOnPriceScreens",
                table: "TenantSettings");
        }
    }
}
