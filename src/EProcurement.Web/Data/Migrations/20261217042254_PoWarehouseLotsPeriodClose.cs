using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PoWarehouseLotsPeriodClose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StocktakeLines_StocktakeId_ItemId",
                table: "StocktakeLines");

            migrationBuilder.AddColumn<DateTime>(
                name: "LotExpiry",
                table: "VendorReturnLines",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LotNo",
                table: "VendorReturnLines",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LotExpiry",
                table: "StocktakeLines",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LotNo",
                table: "StocktakeLines",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WarehouseId",
                table: "PurchaseOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitCost",
                table: "GoodsReceiptLines",
                type: "decimal(18,2)",
                nullable: true);

            // phiếu nhận cũ: chốt đơn giá nhập theo đơn giá PO hiện tại, để điều chỉnh giá về sau không đổi giá vốn đã ghi
            migrationBuilder.Sql("UPDATE gl SET gl.UnitCost = pl.UnitPrice FROM GoodsReceiptLines gl JOIN PurchaseOrderLines pl ON pl.Id = gl.PurchaseOrderLineId WHERE gl.UnitCost IS NULL");

            migrationBuilder.CreateTable(
                name: "InventoryCloses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    PeriodEnd = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TotalValue = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    ClosedById = table.Column<int>(type: "int", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ReopenedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReopenedById = table.Column<int>(type: "int", nullable: true),
                    ReopenReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryCloses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryCloses_Users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryCloses_Users_ReopenedById",
                        column: x => x.ReopenedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InventoryCloseLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InventoryCloseId = table.Column<int>(type: "int", nullable: false),
                    ItemId = table.Column<int>(type: "int", nullable: false),
                    Qty = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    AvgCost = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(18,0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryCloseLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryCloseLines_InventoryCloses_InventoryCloseId",
                        column: x => x.InventoryCloseId,
                        principalTable: "InventoryCloses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryCloseLines_Items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StocktakeLines_StocktakeId_ItemId_LotNo_LotExpiry",
                table: "StocktakeLines",
                columns: new[] { "StocktakeId", "ItemId", "LotNo", "LotExpiry" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_WarehouseId",
                table: "PurchaseOrders",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCloseLines_InventoryCloseId_ItemId",
                table: "InventoryCloseLines",
                columns: new[] { "InventoryCloseId", "ItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCloseLines_ItemId",
                table: "InventoryCloseLines",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCloses_ClosedById",
                table: "InventoryCloses",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCloses_CompanyId_PeriodEnd",
                table: "InventoryCloses",
                columns: new[] { "CompanyId", "PeriodEnd" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCloses_ReopenedById",
                table: "InventoryCloses",
                column: "ReopenedById");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseOrders_Warehouses_WarehouseId",
                table: "PurchaseOrders",
                column: "WarehouseId",
                principalTable: "Warehouses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseOrders_Warehouses_WarehouseId",
                table: "PurchaseOrders");

            migrationBuilder.DropTable(
                name: "InventoryCloseLines");

            migrationBuilder.DropTable(
                name: "InventoryCloses");

            migrationBuilder.DropIndex(
                name: "IX_StocktakeLines_StocktakeId_ItemId_LotNo_LotExpiry",
                table: "StocktakeLines");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrders_WarehouseId",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "LotExpiry",
                table: "VendorReturnLines");

            migrationBuilder.DropColumn(
                name: "LotNo",
                table: "VendorReturnLines");

            migrationBuilder.DropColumn(
                name: "LotExpiry",
                table: "StocktakeLines");

            migrationBuilder.DropColumn(
                name: "LotNo",
                table: "StocktakeLines");

            migrationBuilder.DropColumn(
                name: "WarehouseId",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "UnitCost",
                table: "GoodsReceiptLines");

            migrationBuilder.CreateIndex(
                name: "IX_StocktakeLines_StocktakeId_ItemId",
                table: "StocktakeLines",
                columns: new[] { "StocktakeId", "ItemId" },
                unique: true);
        }
    }
}
