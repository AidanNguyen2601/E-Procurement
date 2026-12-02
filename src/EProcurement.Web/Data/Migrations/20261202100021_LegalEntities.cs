using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class LegalEntities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProcurementPlans_Year_Department",
                table: "ProcurementPlans");

            migrationBuilder.DropIndex(
                name: "IX_OrgUnits_Code",
                table: "OrgUnits");

            migrationBuilder.DropIndex(
                name: "IX_OrgUnits_Name",
                table: "OrgUnits");

            migrationBuilder.DropIndex(
                name: "IX_ItemStockPolicies_ItemId",
                table: "ItemStockPolicies");

            migrationBuilder.DropIndex(
                name: "IX_Budgets_Year_Department_CategoryId",
                table: "Budgets");

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "VendorEvaluations",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "IsGroupLevel",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Tenders",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "StockMovements",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "StandardPriceLists",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "SourcingEvents",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "SelectionPlans",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "SavingsEntries",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Rfqs",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "PurchaseRequests",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "PurchaseOrders",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "ProcurementPlans",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "ProcurementPackages",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Prequalifications",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Payments",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "OrgUnits",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "ItemStockPolicies",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Invoices",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "GoodsReceipts",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "DirectAwards",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "ContractSettlements",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Contracts",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Budgets",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "BoqAcceptances",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Auctions",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "ApprovalLimits",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "LegalEntities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TaxCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Representative = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsHolding = table.Column<bool>(type: "bit", nullable: false),
                    UseCodeInNumber = table.Column<bool>(type: "bit", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalEntities", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserEntities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserEntities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserEntities_LegalEntities_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "LegalEntities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserEntities_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Pháp nhân gốc và liên kết người dùng (nâng cấp từ bản một pháp nhân)
            migrationBuilder.Sql(@"SET IDENTITY_INSERT LegalEntities ON;
INSERT INTO LegalEntities (Id, Code, Name, IsActive, IsHolding, UseCodeInNumber, CreatedAt) VALUES (1, N'HQ', N'Công ty mẹ (pháp nhân gốc)', 1, 1, 0, GETDATE());
SET IDENTITY_INSERT LegalEntities OFF;
INSERT INTO UserEntities (UserId, CompanyId, IsDefault) SELECT Id, 1, 1 FROM Users;
UPDATE Users SET IsGroupLevel = 1 WHERE Username IN (N'admin', N'director');");

            migrationBuilder.CreateIndex(
                name: "IX_ProcurementPlans_CompanyId_Year_Department",
                table: "ProcurementPlans",
                columns: new[] { "CompanyId", "Year", "Department" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrgUnits_CompanyId_Code",
                table: "OrgUnits",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrgUnits_CompanyId_Name",
                table: "OrgUnits",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ItemStockPolicies_CompanyId_ItemId",
                table: "ItemStockPolicies",
                columns: new[] { "CompanyId", "ItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ItemStockPolicies_ItemId",
                table: "ItemStockPolicies",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_CompanyId_Year_Department_CategoryId",
                table: "Budgets",
                columns: new[] { "CompanyId", "Year", "Department", "CategoryId" },
                unique: true,
                filter: "[CategoryId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalLimits_CompanyId_Type_Department",
                table: "ApprovalLimits",
                columns: new[] { "CompanyId", "Type", "Department" });

            migrationBuilder.CreateIndex(
                name: "IX_LegalEntities_Code",
                table: "LegalEntities",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserEntities_CompanyId",
                table: "UserEntities",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_UserEntities_UserId_CompanyId",
                table: "UserEntities",
                columns: new[] { "UserId", "CompanyId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserEntities");

            migrationBuilder.DropTable(
                name: "LegalEntities");

            migrationBuilder.DropIndex(
                name: "IX_ProcurementPlans_CompanyId_Year_Department",
                table: "ProcurementPlans");

            migrationBuilder.DropIndex(
                name: "IX_OrgUnits_CompanyId_Code",
                table: "OrgUnits");

            migrationBuilder.DropIndex(
                name: "IX_OrgUnits_CompanyId_Name",
                table: "OrgUnits");

            migrationBuilder.DropIndex(
                name: "IX_ItemStockPolicies_CompanyId_ItemId",
                table: "ItemStockPolicies");

            migrationBuilder.DropIndex(
                name: "IX_ItemStockPolicies_ItemId",
                table: "ItemStockPolicies");

            migrationBuilder.DropIndex(
                name: "IX_Budgets_CompanyId_Year_Department_CategoryId",
                table: "Budgets");

            migrationBuilder.DropIndex(
                name: "IX_ApprovalLimits_CompanyId_Type_Department",
                table: "ApprovalLimits");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "VendorEvaluations");

            migrationBuilder.DropColumn(
                name: "IsGroupLevel",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Tenders");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "StandardPriceLists");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "SourcingEvents");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "SelectionPlans");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "SavingsEntries");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Rfqs");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "PurchaseRequests");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "ProcurementPlans");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "ProcurementPackages");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Prequalifications");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "OrgUnits");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "ItemStockPolicies");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "DirectAwards");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "ContractSettlements");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "BoqAcceptances");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Auctions");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "ApprovalLimits");

            migrationBuilder.CreateIndex(
                name: "IX_ProcurementPlans_Year_Department",
                table: "ProcurementPlans",
                columns: new[] { "Year", "Department" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrgUnits_Code",
                table: "OrgUnits",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrgUnits_Name",
                table: "OrgUnits",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ItemStockPolicies_ItemId",
                table: "ItemStockPolicies",
                column: "ItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_Year_Department_CategoryId",
                table: "Budgets",
                columns: new[] { "Year", "Department", "CategoryId" },
                unique: true,
                filter: "[CategoryId] IS NOT NULL");
        }
    }
}
