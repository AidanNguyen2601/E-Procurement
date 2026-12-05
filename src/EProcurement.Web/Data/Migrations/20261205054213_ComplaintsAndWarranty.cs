using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ComplaintsAndWarranty : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VendorComplaints",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    Number = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: true),
                    GoodsReceiptId = table.Column<int>(type: "int", nullable: true),
                    GoodsReceiptLineId = table.Column<int>(type: "int", nullable: true),
                    QualityInspectionId = table.Column<int>(type: "int", nullable: true),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Severity = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    DesiredResolution = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ResponseDueDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RootCause = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: true),
                    CorrectiveAction = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: true),
                    PreventiveAction = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: true),
                    ExpectedCompletion = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResponseRound = table.Column<int>(type: "int", nullable: false),
                    RespondedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RespondedByVendorUserId = table.Column<int>(type: "int", nullable: true),
                    MoreInfoRequest = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Resolution = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedById = table.Column<int>(type: "int", nullable: true),
                    CreatedById = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VendorComplaints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VendorComplaints_GoodsReceiptLines_GoodsReceiptLineId",
                        column: x => x.GoodsReceiptLineId,
                        principalTable: "GoodsReceiptLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VendorComplaints_GoodsReceipts_GoodsReceiptId",
                        column: x => x.GoodsReceiptId,
                        principalTable: "GoodsReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VendorComplaints_PurchaseOrders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalTable: "PurchaseOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VendorComplaints_QualityInspections_QualityInspectionId",
                        column: x => x.QualityInspectionId,
                        principalTable: "QualityInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VendorComplaints_Users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VendorComplaints_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VendorComplaints_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VendorComplaints_ClosedById",
                table: "VendorComplaints",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_VendorComplaints_CreatedById",
                table: "VendorComplaints",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_VendorComplaints_GoodsReceiptId",
                table: "VendorComplaints",
                column: "GoodsReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_VendorComplaints_GoodsReceiptLineId",
                table: "VendorComplaints",
                column: "GoodsReceiptLineId");

            migrationBuilder.CreateIndex(
                name: "IX_VendorComplaints_Number",
                table: "VendorComplaints",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VendorComplaints_PurchaseOrderId",
                table: "VendorComplaints",
                column: "PurchaseOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_VendorComplaints_QualityInspectionId",
                table: "VendorComplaints",
                column: "QualityInspectionId");

            migrationBuilder.CreateIndex(
                name: "IX_VendorComplaints_VendorId_Status",
                table: "VendorComplaints",
                columns: new[] { "VendorId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VendorComplaints");
        }
    }
}
