using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class QuoteEvaluatedPriceValidity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExtraCostNote",
                table: "RfqVendors",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExtraCosts",
                table: "RfqVendors",
                type: "decimal(18,0)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "PaymentDays",
                table: "RfqVendors",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ValidUntil",
                table: "RfqVendors",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WarrantyMonths",
                table: "RfqVendors",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CostOfFundsPercent",
                table: "Rfqs",
                type: "decimal(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "MinValidityDays",
                table: "Rfqs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequiredWarrantyMonths",
                table: "Rfqs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UseEvaluatedPrice",
                table: "Rfqs",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "WarrantyPenaltyPercent",
                table: "Rfqs",
                type: "decimal(5,2)",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExtraCostNote",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "ExtraCosts",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "PaymentDays",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "ValidUntil",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "WarrantyMonths",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "CostOfFundsPercent",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "MinValidityDays",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "RequiredWarrantyMonths",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "UseEvaluatedPrice",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "WarrantyPenaltyPercent",
                table: "Rfqs");
        }
    }
}
