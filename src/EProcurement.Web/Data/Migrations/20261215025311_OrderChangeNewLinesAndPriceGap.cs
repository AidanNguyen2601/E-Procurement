using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderChangeNewLinesAndPriceGap : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AppliedAt",
                table: "PurchaseOrderChanges",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "PurchaseOrderLineId",
                table: "PurchaseOrderChangeLines",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<bool>(
                name: "IsNew",
                table: "PurchaseOrderChangeLines",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ItemId",
                table: "PurchaseOrderChangeLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPriceAdjustment",
                table: "Invoices",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AppliedAt",
                table: "PurchaseOrderChanges");

            migrationBuilder.DropColumn(
                name: "IsNew",
                table: "PurchaseOrderChangeLines");

            migrationBuilder.DropColumn(
                name: "ItemId",
                table: "PurchaseOrderChangeLines");

            migrationBuilder.DropColumn(
                name: "IsPriceAdjustment",
                table: "Invoices");

            migrationBuilder.AlterColumn<int>(
                name: "PurchaseOrderLineId",
                table: "PurchaseOrderChangeLines",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
