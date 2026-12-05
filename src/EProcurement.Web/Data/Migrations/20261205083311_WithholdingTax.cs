using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class WithholdingTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SupplyKind",
                table: "Vendors",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TaxProfile",
                table: "Vendors",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "FctCitAmount",
                table: "Payments",
                type: "decimal(18,0)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "FctVatAmount",
                table: "Payments",
                type: "decimal(18,0)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PitAmount",
                table: "Payments",
                type: "decimal(18,0)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "WithholdingNote",
                table: "Payments",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WithholdingRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    Profile = table.Column<int>(type: "int", nullable: false),
                    Supply = table.Column<int>(type: "int", nullable: true),
                    VatRate = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    IncomeTaxRate = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    Threshold = table.Column<decimal>(type: "decimal(18,0)", nullable: false),
                    VatAccount = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    IncomeTaxAccount = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WithholdingRules", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WithholdingRules");

            migrationBuilder.DropColumn(
                name: "SupplyKind",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "TaxProfile",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "FctCitAmount",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "FctVatAmount",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "PitAmount",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "WithholdingNote",
                table: "Payments");
        }
    }
}
