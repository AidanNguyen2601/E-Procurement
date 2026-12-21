using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class BafoExtensionRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "OriginalUnitPrice",
                table: "VendorQuoteLines",
                type: "decimal(18,0)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BafoAt",
                table: "RfqVendors",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "BafoInvited",
                table: "RfqVendors",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "BafoResponded",
                table: "RfqVendors",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ExtensionNote",
                table: "RfqVendors",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExtensionRequestedAt",
                table: "RfqVendors",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExtensionRequestedUntil",
                table: "RfqVendors",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTotalAmount",
                table: "RfqVendors",
                type: "decimal(18,0)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BafoDeadline",
                table: "Rfqs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BafoNote",
                table: "Rfqs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BafoOpenedAt",
                table: "Rfqs",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OriginalUnitPrice",
                table: "VendorQuoteLines");

            migrationBuilder.DropColumn(
                name: "BafoAt",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "BafoInvited",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "BafoResponded",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "ExtensionNote",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "ExtensionRequestedAt",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "ExtensionRequestedUntil",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "OriginalTotalAmount",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "BafoDeadline",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "BafoNote",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "BafoOpenedAt",
                table: "Rfqs");
        }
    }
}
