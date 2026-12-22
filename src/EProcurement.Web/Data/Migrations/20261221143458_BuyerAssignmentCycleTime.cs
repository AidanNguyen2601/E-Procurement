using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class BuyerAssignmentCycleTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "PurchaseRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AssignedAt",
                table: "PurchaseRequests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AssignedBuyerId",
                table: "PurchaseRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefaultBuyerId",
                table: "Categories",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRequests_AssignedBuyerId",
                table: "PurchaseRequests",
                column: "AssignedBuyerId");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_DefaultBuyerId",
                table: "Categories",
                column: "DefaultBuyerId");

            migrationBuilder.AddForeignKey(
                name: "FK_Categories_Users_DefaultBuyerId",
                table: "Categories",
                column: "DefaultBuyerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseRequests_Users_AssignedBuyerId",
                table: "PurchaseRequests",
                column: "AssignedBuyerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Categories_Users_DefaultBuyerId",
                table: "Categories");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseRequests_Users_AssignedBuyerId",
                table: "PurchaseRequests");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseRequests_AssignedBuyerId",
                table: "PurchaseRequests");

            migrationBuilder.DropIndex(
                name: "IX_Categories_DefaultBuyerId",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "PurchaseRequests");

            migrationBuilder.DropColumn(
                name: "AssignedAt",
                table: "PurchaseRequests");

            migrationBuilder.DropColumn(
                name: "AssignedBuyerId",
                table: "PurchaseRequests");

            migrationBuilder.DropColumn(
                name: "DefaultBuyerId",
                table: "Categories");
        }
    }
}
