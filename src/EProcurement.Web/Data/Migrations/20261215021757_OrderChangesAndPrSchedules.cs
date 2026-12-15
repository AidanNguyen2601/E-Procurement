using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderChangesAndPrSchedules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedShortAt",
                table: "PurchaseOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RevisedAt",
                table: "PurchaseOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "PurchaseOrders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "PrSchedules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    SourceRequestId = table.Column<int>(type: "int", nullable: false),
                    OwnerId = table.Column<int>(type: "int", nullable: false),
                    Frequency = table.Column<int>(type: "int", nullable: false),
                    StartDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NextRunDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LeadDays = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    LastRunAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastRequestId = table.Column<int>(type: "int", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrSchedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrSchedules_PurchaseRequests_LastRequestId",
                        column: x => x.LastRequestId,
                        principalTable: "PurchaseRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PrSchedules_PurchaseRequests_SourceRequestId",
                        column: x => x.SourceRequestId,
                        principalTable: "PurchaseRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PrSchedules_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseOrderChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ApprovalReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    OldDeliveryDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NewDeliveryDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OldDeliveryAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    NewDeliveryAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    OldTotal = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    NewTotal = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    RequestedById = table.Column<int>(type: "int", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedById = table.Column<int>(type: "int", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrderChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderChanges_PurchaseOrders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalTable: "PurchaseOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderChanges_Users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderChanges_Users_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseOrderChangeLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PurchaseOrderChangeId = table.Column<int>(type: "int", nullable: false),
                    PurchaseOrderLineId = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    OldQuantity = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    NewQuantity = table.Column<decimal>(type: "decimal(18,3)", nullable: false),
                    OldPrice = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    NewPrice = table.Column<decimal>(type: "decimal(18,0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrderChangeLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderChangeLines_PurchaseOrderChanges_PurchaseOrderChangeId",
                        column: x => x.PurchaseOrderChangeId,
                        principalTable: "PurchaseOrderChanges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderChangeLines_PurchaseOrderLines_PurchaseOrderLineId",
                        column: x => x.PurchaseOrderLineId,
                        principalTable: "PurchaseOrderLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PrSchedules_IsActive_NextRunDate",
                table: "PrSchedules",
                columns: new[] { "IsActive", "NextRunDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PrSchedules_LastRequestId",
                table: "PrSchedules",
                column: "LastRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_PrSchedules_OwnerId",
                table: "PrSchedules",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_PrSchedules_SourceRequestId",
                table: "PrSchedules",
                column: "SourceRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderChangeLines_PurchaseOrderChangeId",
                table: "PurchaseOrderChangeLines",
                column: "PurchaseOrderChangeId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderChangeLines_PurchaseOrderLineId",
                table: "PurchaseOrderChangeLines",
                column: "PurchaseOrderLineId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderChanges_DecidedById",
                table: "PurchaseOrderChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderChanges_OnePending",
                table: "PurchaseOrderChanges",
                column: "PurchaseOrderId",
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderChanges_PurchaseOrderId_Revision",
                table: "PurchaseOrderChanges",
                columns: new[] { "PurchaseOrderId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderChanges_RequestedById",
                table: "PurchaseOrderChanges",
                column: "RequestedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PrSchedules");

            migrationBuilder.DropTable(
                name: "PurchaseOrderChangeLines");

            migrationBuilder.DropTable(
                name: "PurchaseOrderChanges");

            migrationBuilder.DropColumn(
                name: "ClosedShortAt",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "RevisedAt",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "PurchaseOrders");
        }
    }
}
