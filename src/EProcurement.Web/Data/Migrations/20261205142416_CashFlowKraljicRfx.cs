using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class CashFlowKraljicRfx : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EarlyDiscountDays",
                table: "Vendors",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "EarlyDiscountPercent",
                table: "Vendors",
                type: "decimal(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "EarlyDiscountDays",
                table: "Invoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EarlyDiscountPercent",
                table: "Invoices",
                type: "decimal(5,2)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "KraljicOverrides",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CategoryName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Quadrant = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SetById = table.Column<int>(type: "int", nullable: false),
                    SetAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KraljicOverrides", x => x.Id);
                    table.ForeignKey(
                        name: "FK_KraljicOverrides_Users_SetById",
                        column: x => x.SetById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RfxTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    CategoryId = table.Column<int>(type: "int", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Terms = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedById = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RfxTemplates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RfxTemplates_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RfxTemplates_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RfxTemplateItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TemplateId = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Section = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Text = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    AnswerType = table.Column<int>(type: "int", nullable: false),
                    Required = table.Column<bool>(type: "bit", nullable: false),
                    Weight = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RfxTemplateItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RfxTemplateItems_RfxTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "RfxTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KraljicOverrides_CategoryName",
                table: "KraljicOverrides",
                column: "CategoryName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_KraljicOverrides_SetById",
                table: "KraljicOverrides",
                column: "SetById");

            migrationBuilder.CreateIndex(
                name: "IX_RfxTemplateItems_TemplateId",
                table: "RfxTemplateItems",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_RfxTemplates_CategoryId",
                table: "RfxTemplates",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_RfxTemplates_CreatedById",
                table: "RfxTemplates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RfxTemplates_Kind_Name",
                table: "RfxTemplates",
                columns: new[] { "Kind", "Name" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KraljicOverrides");

            migrationBuilder.DropTable(
                name: "RfxTemplateItems");

            migrationBuilder.DropTable(
                name: "RfxTemplates");

            migrationBuilder.DropColumn(
                name: "EarlyDiscountDays",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "EarlyDiscountPercent",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "EarlyDiscountDays",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "EarlyDiscountPercent",
                table: "Invoices");
        }
    }
}
