using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

/// <summary>Bố cục Dashboard dạng widget: của riêng một người dùng (UserId), hoặc mặc định của một vai trò (Role) do quản trị đặt</summary>
public class DashboardLayout
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    [StringLength(20)] public string? Role { get; set; }
    /// <summary>Pháp nhân áp dụng; 0 = mọi pháp nhân. Không phải IEntityScoped: cần đọc được cả bố cục dùng chung</summary>
    public int CompanyId { get; set; }
    [Required] public string Json { get; set; } = "[]";
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public int? UpdatedById { get; set; }
}
