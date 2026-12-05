using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

/// <summary>Bình luận trên chứng từ; @tên_đăng_nhập gửi thông báo cho người được nhắc</summary>
public class DocComment : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    public DocType DocumentType { get; set; }
    public int DocumentId { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    [Required, StringLength(1000)] public string Body { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Theo dõi chứng từ: người theo dõi nhận thông báo mỗi khi chứng từ có thao tác mới</summary>
public class DocWatch : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    public int UserId { get; set; }
    public DocType DocumentType { get; set; }
    public int DocumentId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Bộ lọc lưu sẵn của người dùng cho một màn hình danh sách (Area = tên controller)</summary>
public class SavedFilter
{
    public int Id { get; set; }
    public int UserId { get; set; }
    [Required, StringLength(60)] public string Area { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Name { get; set; } = string.Empty;
    [StringLength(1000)] public string Query { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
