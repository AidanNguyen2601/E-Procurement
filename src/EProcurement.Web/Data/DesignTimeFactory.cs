using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EProcurement.Web.Data;

/// <summary>Chỉ dùng cho công cụ dotnet-ef (tạo migration): dựng DbContext mà không chạy ứng dụng / nạp dữ liệu.</summary>
public class DesignTimeFactory : IDesignTimeDbContextFactory<EProcDbContext>
{
    public EProcDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<EProcDbContext>().UseSqlServer("Server=.;Database=EPROC_DESIGN;Trusted_Connection=True;TrustServerCertificate=True").Options);
}
