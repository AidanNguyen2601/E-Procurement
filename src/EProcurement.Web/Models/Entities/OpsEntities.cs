using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

/// <summary>Thực thể có khóa phiên bản (SQL Server rowversion): phát hiện hai người cùng sửa một chứng từ, tránh ghi đè âm thầm</summary>
public interface IVersioned { byte[]? RowVersion { get; set; } }

public enum AuditAction { Insert = 1, Update = 2, Delete = 3 }

/// <summary>Nhật ký thay đổi dữ liệu: mỗi trường thay đổi một dòng (giá trị trước / sau), ai làm, lúc nào</summary>
public class AuditLog
{
    public long Id { get; set; }
    public DateTime At { get; set; } = DateTime.Now;
    public int? UserId { get; set; }
    [StringLength(150)] public string UserName { get; set; } = string.Empty;
    [Required, StringLength(60)] public string EntityType { get; set; } = string.Empty;
    public int EntityId { get; set; }
    /// <summary>Số / tên dễ đọc của đối tượng (số chứng từ, tên…) tại thời điểm thay đổi</summary>
    [StringLength(200)] public string? EntityLabel { get; set; }
    public AuditAction Action { get; set; }
    [StringLength(80)] public string? Field { get; set; }
    [StringLength(500)] public string? OldValue { get; set; }
    [StringLength(500)] public string? NewValue { get; set; }
    [StringLength(60)] public string? CorrelationId { get; set; }
}

public enum BackupKind { Manual = 1, Scheduled = 2, PreMigration = 3 }

/// <summary>Lịch sử sao lưu cơ sở dữ liệu và kết quả diễn tập phục hồi</summary>
public class BackupLog
{
    public int Id { get; set; }
    public DateTime At { get; set; } = DateTime.Now;
    public BackupKind Kind { get; set; }
    [StringLength(400)] public string File { get; set; } = string.Empty;
    public long Bytes { get; set; }
    public int Seconds { get; set; }
    public bool Ok { get; set; }
    [StringLength(1000)] public string? Error { get; set; }
    /// <summary>Số dòng các bảng chính tại thời điểm sao lưu (JSON) – đối chiếu khi diễn tập phục hồi</summary>
    public string? Counts { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? DrillAt { get; set; }
    public bool? DrillOk { get; set; }
    [StringLength(1000)] public string? DrillNote { get; set; }
}
