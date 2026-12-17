using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class InventoryAccountingOffline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AccountingBatchId",
                table: "StockMovements",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "ReportSubscriptions",
                type: "nvarchar(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StockMovementCount",
                table: "AccountingBatches",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "MobileRequestLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Path = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Response = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MobileRequestLogs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MobileRequestLogs_CreatedAt",
                table: "MobileRequestLogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_MobileRequestLogs_UserId_Key",
                table: "MobileRequestLogs",
                columns: new[] { "UserId", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MobileRequestLogs");

            migrationBuilder.DropColumn(
                name: "AccountingBatchId",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "Language",
                table: "ReportSubscriptions");

            migrationBuilder.DropColumn(
                name: "StockMovementCount",
                table: "AccountingBatches");
        }
    }
}
