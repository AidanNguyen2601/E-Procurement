using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

public enum BankChangeStatus
{
    [Display(Name = "Chờ xác minh")] Requested = 1,
    [Display(Name = "Chờ phê duyệt")] Verified = 2,
    [Display(Name = "Đã áp dụng")] Approved = 3,
    [Display(Name = "Từ chối")] Rejected = 4,
    [Display(Name = "Đã hủy")] Cancelled = 5
}

/// <summary>
/// Yêu cầu đổi tài khoản ngân hàng của nhà cung cấp. Tài khoản chỉ được đổi qua 3 bước độc lập (đề nghị → xác minh gọi lại → phê duyệt)
/// để chặn gian lận giả mạo NCC đổi số tài khoản nhận tiền.
/// </summary>
public class VendorBankChange
{
    public int Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }

    [StringLength(100)][Display(Name = "Ngân hàng hiện tại")] public string? OldBankName { get; set; }
    [StringLength(30)][Display(Name = "Số tài khoản hiện tại")] public string? OldBankAccount { get; set; }
    [Required, StringLength(100)][Display(Name = "Ngân hàng mới")] public string NewBankName { get; set; } = string.Empty;
    [Required, StringLength(30)][Display(Name = "Số tài khoản mới")] public string NewBankAccount { get; set; } = string.Empty;
    [StringLength(500)][Display(Name = "Lý do thay đổi")] public string? Reason { get; set; }

    [Display(Name = "Trạng thái")] public BankChangeStatus Status { get; set; } = BankChangeStatus.Requested;

    /// <summary>Người đề nghị: tài khoản cổng NCC hoặc nhân viên nội bộ (đúng một trong hai)</summary>
    public int? RequestedByVendorUserId { get; set; }
    public VendorUser? RequestedByVendorUser { get; set; }
    public int? RequestedById { get; set; }
    public AppUser? RequestedBy { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.Now;

    /// <summary>Giấy xác nhận tài khoản của ngân hàng (hoặc mẫu ủy nhiệm chi có dấu ngân hàng)</summary>
    [StringLength(260)] public string FileName { get; set; } = string.Empty;
    [StringLength(100)] public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();

    /// <summary>Cảnh báo tài khoản mới đang được NCC khác dùng (ghi lúc đề nghị)</summary>
    [StringLength(500)] public string? DuplicateWarning { get; set; }

    public int? VerifiedById { get; set; }
    public AppUser? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
    [StringLength(500)][Display(Name = "Kết quả gọi lại xác minh")] public string? VerifyNote { get; set; }

    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(500)][Display(Name = "Ý kiến quyết định")] public string? DecisionNote { get; set; }
}

public enum ConflictRelation
{
    [Display(Name = "Người thân (vợ chồng, cha mẹ, con, anh chị em ruột…)")] Family = 1,
    [Display(Name = "Sở hữu / góp vốn / cổ phần")] Shareholder = 2,
    [Display(Name = "Đang hoặc từng làm việc (trong 12 tháng)")] Employment = 3,
    [Display(Name = "Có lợi ích tài chính khác (vay, hợp tác kinh doanh…)")] Financial = 4,
    [Display(Name = "Quan hệ khác")] Other = 9
}

/// <summary>Sổ khai báo quan hệ lợi ích giữa nhân sự nội bộ và nhà cung cấp. Người có khai báo đang hiệu lực không được xử lý chứng từ của NCC đó.</summary>
public class ConflictInterest
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Display(Name = "Quan hệ")] public ConflictRelation Relation { get; set; }
    [Required, StringLength(500)][Display(Name = "Mô tả quan hệ")] public string Description { get; set; } = string.Empty;
    /// <summary>Khai báo phát sinh từ đâu (tự khai báo / gói thầu cụ thể)</summary>
    [StringLength(200)] public string? Source { get; set; }
    public DateTime DeclaredAt { get; set; } = DateTime.Now;
    public int? DeclaredById { get; set; }
    public AppUser? DeclaredBy { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? EndedAt { get; set; }
    public int? EndedById { get; set; }
    public AppUser? EndedBy { get; set; }
    [StringLength(500)] public string? EndedNote { get; set; }
}

public enum AnomalyOutcome
{
    [Display(Name = "Đã rà soát – không vi phạm")] FalsePositive = 1,
    [Display(Name = "Xác nhận có vi phạm – đã chuyển xử lý")] Confirmed = 2
}

/// <summary>Kết quả rà soát một dấu hiệu bất thường (khóa ổn định theo loại + nội dung) – dấu hiệu đã rà soát không báo lại</summary>
public class AnomalyReview
{
    public int Id { get; set; }
    [Required, StringLength(40)] public string Key { get; set; } = string.Empty;
    [StringLength(60)] public string Rule { get; set; } = string.Empty;
    [StringLength(300)] public string Title { get; set; } = string.Empty;
    public AnomalyOutcome Outcome { get; set; }
    [Required, StringLength(500)] public string Note { get; set; } = string.Empty;
    public int ReviewedById { get; set; }
    public AppUser? ReviewedBy { get; set; }
    public DateTime ReviewedAt { get; set; } = DateTime.Now;
}
