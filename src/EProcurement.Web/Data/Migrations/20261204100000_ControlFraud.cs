using System;
using EProcurement.Web.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <summary>Kiểm soát gian lận: đổi tài khoản ngân hàng NCC có xác minh, sổ khai báo quan hệ lợi ích, loại thành viên xung đột khỏi chấm thầu</summary>
    [DbContext(typeof(EProcDbContext))]
    [Migration("20261204100000_ControlFraud")]
    public partial class ControlFraud : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(name: "BankChangedAt", table: "Vendors", type: "datetime2", nullable: true);
            migrationBuilder.AddColumn<string>(name: "RecusedMemberIds", table: "TenderBidders", type: "nvarchar(200)", maxLength: 200, nullable: true);

            migrationBuilder.CreateTable(
                name: "AnomalyReviews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Rule = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Outcome = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ReviewedById = table.Column<int>(type: "int", nullable: false),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnomalyReviews", x => x.Id);
                    table.ForeignKey("FK_AnomalyReviews_Users_ReviewedById", x => x.ReviewedById, "Users", "Id");
                });
            migrationBuilder.CreateIndex("IX_AnomalyReviews_Key", "AnomalyReviews", "Key", unique: true);
            migrationBuilder.CreateIndex("IX_AnomalyReviews_ReviewedById", "AnomalyReviews", "ReviewedById");

            migrationBuilder.CreateTable(
                name: "ConflictInterests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    Relation = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DeclaredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DeclaredById = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndedById = table.Column<int>(type: "int", nullable: true),
                    EndedNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConflictInterests", x => x.Id);
                    table.ForeignKey("FK_ConflictInterests_Users_DeclaredById", x => x.DeclaredById, "Users", "Id");
                    table.ForeignKey("FK_ConflictInterests_Users_EndedById", x => x.EndedById, "Users", "Id");
                    table.ForeignKey("FK_ConflictInterests_Users_UserId", x => x.UserId, "Users", "Id");
                    table.ForeignKey("FK_ConflictInterests_Vendors_VendorId", x => x.VendorId, "Vendors", "Id");
                });

            migrationBuilder.CreateTable(
                name: "VendorBankChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    OldBankName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    OldBankAccount = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    NewBankName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NewBankAccount = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RequestedByVendorUserId = table.Column<int>(type: "int", nullable: true),
                    RequestedById = table.Column<int>(type: "int", nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    Data = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    DuplicateWarning = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    VerifiedById = table.Column<int>(type: "int", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VerifyNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DecidedById = table.Column<int>(type: "int", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VendorBankChanges", x => x.Id);
                    table.ForeignKey("FK_VendorBankChanges_Users_DecidedById", x => x.DecidedById, "Users", "Id");
                    table.ForeignKey("FK_VendorBankChanges_Users_RequestedById", x => x.RequestedById, "Users", "Id");
                    table.ForeignKey("FK_VendorBankChanges_Users_VerifiedById", x => x.VerifiedById, "Users", "Id");
                    table.ForeignKey("FK_VendorBankChanges_VendorUsers_RequestedByVendorUserId", x => x.RequestedByVendorUserId, "VendorUsers", "Id");
                    table.ForeignKey("FK_VendorBankChanges_Vendors_VendorId", x => x.VendorId, "Vendors", "Id");
                });

            migrationBuilder.CreateIndex("IX_ConflictInterests_DeclaredById", "ConflictInterests", "DeclaredById");
            migrationBuilder.CreateIndex("IX_ConflictInterests_EndedById", "ConflictInterests", "EndedById");
            migrationBuilder.CreateIndex("IX_ConflictInterests_VendorId", "ConflictInterests", "VendorId");
            migrationBuilder.CreateIndex("IX_ConflictInterests_UserId_VendorId_IsActive", "ConflictInterests", new[] { "UserId", "VendorId", "IsActive" });
            migrationBuilder.CreateIndex("IX_VendorBankChanges_DecidedById", "VendorBankChanges", "DecidedById");
            migrationBuilder.CreateIndex("IX_VendorBankChanges_RequestedById", "VendorBankChanges", "RequestedById");
            migrationBuilder.CreateIndex("IX_VendorBankChanges_RequestedByVendorUserId", "VendorBankChanges", "RequestedByVendorUserId");
            migrationBuilder.CreateIndex("IX_VendorBankChanges_VerifiedById", "VendorBankChanges", "VerifiedById");
            migrationBuilder.CreateIndex("IX_VendorBankChanges_VendorId_Status", "VendorBankChanges", new[] { "VendorId", "Status" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AnomalyReviews");
            migrationBuilder.DropTable(name: "ConflictInterests");
            migrationBuilder.DropTable(name: "VendorBankChanges");
            migrationBuilder.DropColumn(name: "BankChangedAt", table: "Vendors");
            migrationBuilder.DropColumn(name: "RecusedMemberIds", table: "TenderBidders");
        }
    }
}
