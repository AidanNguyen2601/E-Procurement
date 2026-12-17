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
    /// <summary>Bản băm khóa ký của thiết bị (cấp sau khi nhập mật khẩu ký một lần; máy mở khóa bằng vân tay/khuôn mặt). Thu hồi phiên là mất khóa</summary>
    [StringLength(64)] public string? SignHash { get; set; }
    /// <summary>Mã thiết bị nhận thông báo đẩy (FCM) của phiên này</summary>
    [StringLength(512)] public string? PushToken { get; set; }
}

/// <summary>Lỗi do ứng dụng điện thoại tự gửi về (tự lưu trong hệ thống, không qua dịch vụ ngoài). Không chứa mật khẩu hay nội dung chứng từ</summary>
public class MobileErrorReport
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    [StringLength(30)] public string? AppVersion { get; set; }
    [StringLength(100)] public string? Device { get; set; }
    [Required, StringLength(500)] public string Message { get; set; } = string.Empty;
    [StringLength(4000)] public string? Stack { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Kết quả của một thao tác điện thoại đã xử lý, theo mã định danh ứng dụng gửi kèm (gửi lại sau khi mất mạng không tạo trùng)</summary>
public class MobileRequestLog
{
    public long Id { get; set; }
    public int UserId { get; set; }
    [Required, StringLength(64)] public string Key { get; set; } = string.Empty;
    [Required, StringLength(200)] public string Path { get; set; } = string.Empty;
    public int Status { get; set; }
    public string? Response { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
