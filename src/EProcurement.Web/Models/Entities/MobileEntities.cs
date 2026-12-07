using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

/// <summary>Phiên đăng nhập của ứng dụng điện thoại. Chỉ lưu bản băm của mã truy cập; mã thật chỉ nằm trên máy người dùng</summary>
public class MobileSession
{
    public int Id { get; set; }
    public int UserId { get; set; }
    [Required, StringLength(64)] public string TokenHash { get; set; } = string.Empty;
    [StringLength(100)] public string? Device { get; set; }
    /// <summary>Đã qua xác thực hai lớp khi đăng nhập</summary>
    public bool Mfa { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime LastUsedAt { get; set; } = DateTime.Now;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
