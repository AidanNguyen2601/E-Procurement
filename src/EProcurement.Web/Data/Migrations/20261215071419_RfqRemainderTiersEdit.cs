using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class RfqRemainderTiersEdit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RfqAwards_RfqId_RfqLineId_VendorId",
                table: "RfqAwards");

            migrationBuilder.AddColumn<int>(
                name: "ParentRfqId",
                table: "Rfqs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RemainderChangedAt",
                table: "Rfqs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Round",
                table: "Rfqs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PurchaseOrderId",
                table: "RfqAwards",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Round",
                table: "RfqAwards",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "State",
                table: "RfqAwards",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "RfqRemainders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RfqId = table.Column<int>(type: "int", nullable: false),
                    RfqLineId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    FollowUpRfqId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RfqRemainders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RfqRemainders_RfqLines_RfqLineId",
                        column: x => x.RfqLineId,
                        principalTable: "RfqLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RfqRemainders_Rfqs_FollowUpRfqId",
                        column: x => x.FollowUpRfqId,
                        principalTable: "Rfqs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RfqRemainders_Rfqs_RfqId",
                        column: x => x.RfqId,
                        principalTable: "Rfqs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VendorQuoteTiers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VendorQuoteLineId = table.Column<int>(type: "int", nullable: false),
                    MinQuantity = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VendorQuoteTiers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VendorQuoteTiers_VendorQuoteLines_VendorQuoteLineId",
                        column: x => x.VendorQuoteLineId,
                        principalTable: "VendorQuoteLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rfqs_ParentRfqId",
                table: "Rfqs",
                column: "ParentRfqId");

            migrationBuilder.CreateIndex(
                name: "IX_RfqAwards_PurchaseOrderId",
                table: "RfqAwards",
                column: "PurchaseOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_RfqAwards_RfqId_Round_RfqLineId_VendorId",
                table: "RfqAwards",
                columns: new[] { "RfqId", "Round", "RfqLineId", "VendorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RfqRemainders_FollowUpRfqId",
                table: "RfqRemainders",
                column: "FollowUpRfqId");

            migrationBuilder.CreateIndex(
                name: "IX_RfqRemainders_RfqId",
                table: "RfqRemainders",
                column: "RfqId");

            migrationBuilder.CreateIndex(
                name: "IX_RfqRemainders_RfqLineId",
                table: "RfqRemainders",
                column: "RfqLineId");

            migrationBuilder.CreateIndex(
                name: "IX_VendorQuoteTiers_VendorQuoteLineId_MinQuantity",
                table: "VendorQuoteTiers",
                columns: new[] { "VendorQuoteLineId", "MinQuantity" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_RfqAwards_PurchaseOrders_PurchaseOrderId",
                table: "RfqAwards",
                column: "PurchaseOrderId",
                principalTable: "PurchaseOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Rfqs_Rfqs_ParentRfqId",
                table: "Rfqs",
                column: "ParentRfqId",
                principalTable: "Rfqs",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            // Kết quả chia đã có: 1 = hiệu lực; đang chờ duyệt → 2 (đề xuất). Gắn đơn hàng đã sinh; đơn đã hủy → 3 để phần hàng xử lý tiếp được
            migrationBuilder.Sql("EXEC(N'UPDATE a SET State = 2 FROM RfqAwards a JOIN Rfqs r ON r.Id = a.RfqId WHERE r.Status = 6')");
            migrationBuilder.Sql("EXEC(N'UPDATE a SET PurchaseOrderId = (SELECT MAX(p.Id) FROM PurchaseOrders p WHERE p.RfqId = a.RfqId AND p.VendorId = a.VendorId) FROM RfqAwards a WHERE a.State = 1')");
            migrationBuilder.Sql("EXEC(N'UPDATE a SET State = 3 FROM RfqAwards a JOIN PurchaseOrders p ON p.Id = a.PurchaseOrderId WHERE a.State = 1 AND p.Status = 7')");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RfqAwards_PurchaseOrders_PurchaseOrderId",
                table: "RfqAwards");

            migrationBuilder.DropForeignKey(
                name: "FK_Rfqs_Rfqs_ParentRfqId",
                table: "Rfqs");

            migrationBuilder.DropTable(
                name: "RfqRemainders");

            migrationBuilder.DropTable(
                name: "VendorQuoteTiers");

            migrationBuilder.DropIndex(
                name: "IX_Rfqs_ParentRfqId",
                table: "Rfqs");

            migrationBuilder.DropIndex(
                name: "IX_RfqAwards_PurchaseOrderId",
                table: "RfqAwards");

            migrationBuilder.DropIndex(
                name: "IX_RfqAwards_RfqId_Round_RfqLineId_VendorId",
                table: "RfqAwards");

            migrationBuilder.DropColumn(
                name: "ParentRfqId",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "RemainderChangedAt",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "Round",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "PurchaseOrderId",
                table: "RfqAwards");

            migrationBuilder.DropColumn(
                name: "Round",
                table: "RfqAwards");

            migrationBuilder.DropColumn(
                name: "State",
                table: "RfqAwards");

            migrationBuilder.CreateIndex(
                name: "IX_RfqAwards_RfqId_RfqLineId_VendorId",
                table: "RfqAwards",
                columns: new[] { "RfqId", "RfqLineId", "VendorId" },
                unique: true);
        }
    }
}
