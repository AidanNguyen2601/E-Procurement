using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class DashboardLayoutCompany : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DashboardLayouts_Role",
                table: "DashboardLayouts");

            migrationBuilder.DropIndex(
                name: "IX_DashboardLayouts_UserId",
                table: "DashboardLayouts");

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "DashboardLayouts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_DashboardLayouts_Role_CompanyId",
                table: "DashboardLayouts",
                columns: new[] { "Role", "CompanyId" },
                unique: true,
                filter: "[Role] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DashboardLayouts_UserId_CompanyId",
                table: "DashboardLayouts",
                columns: new[] { "UserId", "CompanyId" },
                unique: true,
                filter: "[UserId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DashboardLayouts_Role_CompanyId",
                table: "DashboardLayouts");

            migrationBuilder.DropIndex(
                name: "IX_DashboardLayouts_UserId_CompanyId",
                table: "DashboardLayouts");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "DashboardLayouts");

            migrationBuilder.CreateIndex(
                name: "IX_DashboardLayouts_Role",
                table: "DashboardLayouts",
                column: "Role",
                unique: true,
                filter: "[Role] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DashboardLayouts_UserId",
                table: "DashboardLayouts",
                column: "UserId",
                unique: true,
                filter: "[UserId] IS NOT NULL");
        }
    }
}
