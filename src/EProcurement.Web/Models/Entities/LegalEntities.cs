using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

// ===================================================================== Thư viện văn bản, quy chuẩn, quy định pháp lý về đấu thầu
public enum LegalDocType
{
    [Display(Name = "Luật / Bộ luật")] Law = 1,
    [Display(Name = "Nghị quyết")] Resolution = 2,
    [Display(Name = "Nghị định")] Decree = 3,
    [Display(Name = "Thông tư")] Circular = 4,
    [Display(Name = "Quyết định")] Decision = 5,
    [Display(Name = "Công văn hướng dẫn")] Guidance = 6,
    [Display(Name = "Tiêu chuẩn / quy chuẩn")] Standard = 7,
    [Display(Name = "Quy chế, quy định nội bộ")] Internal = 8,
    [Display(Name = "Hồ sơ / biểu mẫu mẫu")] Template = 9,
    [Display(Name = "Khác")] Other = 99
}

public enum LegalStatus
{
    [Display(Name = "Còn hiệu lực")] InForce = 1,
    [Display(Name = "Hết hiệu lực một phần")] PartlyExpired = 2,
    [Display(Name = "Hết hiệu lực")] Expired = 3,
    [Display(Name = "Chưa có hiệu lực")] NotYetEffective = 4
}

public enum LegalRelationKind
{
    [Display(Name = "Thay thế")] Replaces = 1,
    [Display(Name = "Sửa đổi, bổ sung")] Amends = 2,
    [Display(Name = "Hướng dẫn thi hành")] Guides = 3,
    [Display(Name = "Liên quan")] Related = 4
}

/// <summary>Một văn bản pháp lý, quy chuẩn hoặc quy định nội bộ. "Đã đối chiếu nguồn" ghi lại người rà soát nội dung với văn bản gốc.</summary>
public class LegalDocument : IVersioned
{
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required(ErrorMessage = "Nhập số hiệu"), StringLength(60)][Display(Name = "Số hiệu")] public string Number { get; set; } = string.Empty;
    [Required(ErrorMessage = "Nhập trích yếu"), StringLength(500)][Display(Name = "Trích yếu / tên văn bản")] public string Title { get; set; } = string.Empty;
    [Display(Name = "Loại văn bản")] public LegalDocType Type { get; set; } = LegalDocType.Decree;
    [StringLength(150)][Display(Name = "Cơ quan ban hành")] public string? Issuer { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày ban hành")] public DateTime? IssueDate { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày có hiệu lực")] public DateTime? EffectiveDate { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày hết hiệu lực")] public DateTime? ExpiryDate { get; set; }
    [Display(Name = "Tình trạng")] public LegalStatus Status { get; set; } = LegalStatus.InForce;
    [StringLength(2000)][Display(Name = "Tóm tắt nội dung")] public string? Summary { get; set; }
    [StringLength(500)][Display(Name = "Liên kết nguồn")] public string? SourceUrl { get; set; }
    [StringLength(1000)][Display(Name = "Ghi chú áp dụng")] public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public int? VerifiedById { get; set; }
    public AppUser? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    /// <summary>Các lĩnh vực áp dụng (giá trị lấy từ danh mục "Lĩnh vực mua sắm"); để trống = chung mọi lĩnh vực</summary>
    public ICollection<LegalDocumentField> Fields { get; set; } = new List<LegalDocumentField>();
    public ICollection<LegalProvision> Provisions { get; set; } = new List<LegalProvision>();
    public ICollection<LegalFile> Files { get; set; } = new List<LegalFile>();
}

public class LegalDocumentField
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public LegalDocument? Document { get; set; }
    [Required, StringLength(100)] public string Field { get; set; } = string.Empty;
}

/// <summary>Điều / khoản trích dẫn của văn bản để tra cứu nhanh (nhập thủ công từ văn bản gốc)</summary>
public class LegalProvision
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public LegalDocument? Document { get; set; }
    [Required(ErrorMessage = "Nhập điều / khoản"), StringLength(80)][Display(Name = "Điều / khoản")] public string Label { get; set; } = string.Empty;
    [StringLength(300)][Display(Name = "Tiêu đề")] public string? Title { get; set; }
    [Required(ErrorMessage = "Nhập nội dung"), StringLength(8000)][Display(Name = "Nội dung")] public string Content { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}

public class LegalFile
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public LegalDocument? Document { get; set; }
    [Required, StringLength(260)] public string FileName { get; set; } = string.Empty;
    [Required, StringLength(100)] public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public int? UploadedById { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

public class LegalRelation
{
    public int Id { get; set; }
    public int FromId { get; set; }
    public LegalDocument? From { get; set; }
    public int ToId { get; set; }
    public LegalDocument? To { get; set; }
    public LegalRelationKind Kind { get; set; }
}
