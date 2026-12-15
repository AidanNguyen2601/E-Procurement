using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class RfqSplitAwards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "FullAwardOnly",
                table: "RfqVendors",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowSplitAward",
                table: "Rfqs",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsSplitAward",
                table: "Rfqs",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "RfqAwards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RfqId = table.Column<int>(type: "int", nullable: false),
                    RfqLineId = table.Column<int>(type: "int", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RfqAwards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RfqAwards_RfqLines_RfqLineId",
                        column: x => x.RfqLineId,
                        principalTable: "RfqLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RfqAwards_Rfqs_RfqId",
                        column: x => x.RfqId,
                        principalTable: "Rfqs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RfqAwards_Vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "Vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RfqAwards_RfqId_RfqLineId_VendorId",
                table: "RfqAwards",
                columns: new[] { "RfqId", "RfqLineId", "VendorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RfqAwards_RfqLineId",
                table: "RfqAwards",
                column: "RfqLineId");

            migrationBuilder.CreateIndex(
                name: "IX_RfqAwards_VendorId",
                table: "RfqAwards",
                column: "VendorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RfqAwards");

            migrationBuilder.DropColumn(
                name: "FullAwardOnly",
                table: "RfqVendors");

            migrationBuilder.DropColumn(
                name: "AllowSplitAward",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "IsSplitAward",
                table: "Rfqs");
        }
    }
}
