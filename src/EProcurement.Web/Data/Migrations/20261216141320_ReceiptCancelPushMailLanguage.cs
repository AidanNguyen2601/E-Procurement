using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReceiptCancelPushMailLanguage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MailLanguage",
                table: "Vendors",
                type: "nvarchar(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WarehouseId",
                table: "VendorReturns",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PushedAt",
                table: "Notifications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PushToken",
                table: "MobileSessions",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "GoodsReceipts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "GoodsReceipts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CancelledById",
                table: "GoodsReceipts",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_VendorReturns_WarehouseId",
                table: "VendorReturns",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceipts_CancelledById",
                table: "GoodsReceipts",
                column: "CancelledById");

            migrationBuilder.AddForeignKey(
                name: "FK_GoodsReceipts_Users_CancelledById",
                table: "GoodsReceipts",
                column: "CancelledById",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_VendorReturns_Warehouses_WarehouseId",
                table: "VendorReturns",
                column: "WarehouseId",
                principalTable: "Warehouses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GoodsReceipts_Users_CancelledById",
                table: "GoodsReceipts");

            migrationBuilder.DropForeignKey(
                name: "FK_VendorReturns_Warehouses_WarehouseId",
                table: "VendorReturns");

            migrationBuilder.DropIndex(
                name: "IX_VendorReturns_WarehouseId",
                table: "VendorReturns");

            migrationBuilder.DropIndex(
                name: "IX_GoodsReceipts_CancelledById",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "MailLanguage",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "WarehouseId",
                table: "VendorReturns");

            migrationBuilder.DropColumn(
                name: "PushedAt",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "PushToken",
                table: "MobileSessions");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "CancelledById",
                table: "GoodsReceipts");
        }
    }
}
