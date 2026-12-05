using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AccountingBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AccountingBatchId",
                table: "VendorCreditNotes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AccountingBatchId",
                table: "Payments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AccountingBatchId",
                table: "Invoices",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AccountingBatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    FromDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ToDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    InvoiceCount = table.Column<int>(type: "int", nullable: false),
                    PaymentCount = table.Column<int>(type: "int", nullable: false),
                    CreditNoteCount = table.Column<int>(type: "int", nullable: false),
                    LineCount = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountingBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccountingBatches_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VendorCreditNotes_AccountingBatchId",
                table: "VendorCreditNotes",
                column: "AccountingBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_AccountingBatchId",
                table: "Payments",
                column: "AccountingBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_AccountingBatchId",
                table: "Invoices",
                column: "AccountingBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountingBatches_CompanyId_Number",
                table: "AccountingBatches",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountingBatches_CreatedById",
                table: "AccountingBatches",
                column: "CreatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_AccountingBatches_AccountingBatchId",
                table: "Invoices",
                column: "AccountingBatchId",
                principalTable: "AccountingBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_AccountingBatches_AccountingBatchId",
                table: "Payments",
                column: "AccountingBatchId",
                principalTable: "AccountingBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_VendorCreditNotes_AccountingBatches_AccountingBatchId",
                table: "VendorCreditNotes",
                column: "AccountingBatchId",
                principalTable: "AccountingBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_AccountingBatches_AccountingBatchId",
                table: "Invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_Payments_AccountingBatches_AccountingBatchId",
                table: "Payments");

            migrationBuilder.DropForeignKey(
                name: "FK_VendorCreditNotes_AccountingBatches_AccountingBatchId",
                table: "VendorCreditNotes");

            migrationBuilder.DropTable(
                name: "AccountingBatches");

            migrationBuilder.DropIndex(
                name: "IX_VendorCreditNotes_AccountingBatchId",
                table: "VendorCreditNotes");

            migrationBuilder.DropIndex(
                name: "IX_Payments_AccountingBatchId",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_AccountingBatchId",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "AccountingBatchId",
                table: "VendorCreditNotes");

            migrationBuilder.DropColumn(
                name: "AccountingBatchId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "AccountingBatchId",
                table: "Invoices");
        }
    }
}
