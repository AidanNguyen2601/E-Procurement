using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EProcurement.Web.Data;

/// <summary>Chỉ dùng cho công cụ dotnet-ef (tạo / áp dụng migration): dựng DbContext mà không chạy ứng dụng / nạp dữ liệu.
/// Chuỗi kết nối lấy từ biến môi trường EPROC_DESIGN_CONNECTION (CI, thử migration trên SQL Server thật); không có thì dùng SQL Server cục bộ.</summary>
public class DesignTimeFactory : IDesignTimeDbContextFactory<EProcDbContext>
{
    public EProcDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<EProcDbContext>().UseSqlServer(
            Environment.GetEnvironmentVariable("EPROC_DESIGN_CONNECTION") ?? "Server=.;Database=EPROC_DESIGN;Trusted_Connection=True;TrustServerCertificate=True", sql => sql.UseCompatibilityLevel(160)).Options);
}
