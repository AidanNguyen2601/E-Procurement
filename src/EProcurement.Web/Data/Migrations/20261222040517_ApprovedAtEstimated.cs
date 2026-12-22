using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EProcurement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ApprovedAtEstimated : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ApprovedAtEstimated",
                table: "PurchaseRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Đề nghị đã duyệt trước khi hệ thống ghi mốc duyệt: lấy gần đúng từ bước duyệt cuối cùng trong nhật ký và đánh dấu là ước tính
            migrationBuilder.Sql(@"UPDATE p SET ApprovedAt = COALESCE(p.ApprovedAt, h.At), ApprovedAtEstimated = 1 FROM PurchaseRequests p
CROSS APPLY (SELECT MAX(CreatedAt) AS At FROM ApprovalHistories WHERE DocumentType = 1 AND DocumentId = p.Id AND Action LIKE N'%duyệt%' AND Action NOT LIKE N'Gửi%' AND Action NOT LIKE N'Trình%') h
WHERE p.Status IN (4, 5, 6) AND h.At IS NOT NULL AND (p.ApprovedAt IS NULL OR p.ApprovedAt = h.At)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovedAtEstimated",
                table: "PurchaseRequests");
        }
    }
}
