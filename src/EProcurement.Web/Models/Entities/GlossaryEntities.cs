using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

public enum GlossaryKind { Term = 1, Process = 2 }
public enum GlossaryAction { Add = 1, Edit = 2, Hide = 3, Show = 4, Restore = 5, Delete = 6 }

/// <summary>Lịch sử thay đổi nội dung từ điển: ai, lúc nào, thay đổi gì; giữ trạng thái trước và sau để xem chi tiết và khôi phục</summary>
public class GlossaryChange
{
    public int Id { get; set; }
    public DateTime At { get; set; } = DateTime.Now;
    public int? UserId { get; set; }
    [StringLength(150)] public string UserName { get; set; } = string.Empty;
    public GlossaryKind Kind { get; set; }
    /// <summary>Mã thuật ngữ hoặc khóa quy trình</summary>
    [Required, StringLength(80)] public string Key { get; set; } = string.Empty;
    [StringLength(200)] public string? Label { get; set; }
    public GlossaryAction Action { get; set; }
    [StringLength(500)] public string? Summary { get; set; }
    /// <summary>JSON trạng thái trước (null khi vừa thêm)</summary>
    public string? OldJson { get; set; }
    /// <summary>JSON trạng thái sau (null khi vừa xóa)</summary>
    public string? NewJson { get; set; }
    [StringLength(300)] public string? Note { get; set; }
}
