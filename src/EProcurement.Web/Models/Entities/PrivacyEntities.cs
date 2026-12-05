using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

public enum PrivacySubject
{
    [Display(Name = "Người dùng nội bộ")] User = 1,
    [Display(Name = "Tài khoản cổng NCC")] VendorUser = 2,
    [Display(Name = "Đầu mối liên hệ của NCC")] VendorContact = 3
}

public enum LegalBasis
{
    [Display(Name = "Có sự đồng ý của chủ thể")] Consent = 1,
    [Display(Name = "Thực hiện hợp đồng")] Contract = 2,
    [Display(Name = "Nghĩa vụ pháp lý")] LegalObligation = 3,
    [Display(Name = "Lợi ích hợp pháp")] LegitimateInterest = 4
}

public enum DsrKind
{
    [Display(Name = "Truy cập / xem dữ liệu")] Access = 1,
    [Display(Name = "Chỉnh sửa dữ liệu")] Correct = 2,
    [Display(Name = "Xóa / ẩn danh dữ liệu")] Delete = 3,
    [Display(Name = "Rút lại sự đồng ý")] WithdrawConsent = 4,
    [Display(Name = "Hạn chế xử lý")] Restrict = 5,
    [Display(Name = "Phản đối xử lý")] Object = 6
}

public enum DsrStatus
{
    [Display(Name = "Mới tiếp nhận")] Received = 1,
    [Display(Name = "Đang xử lý")] Processing = 2,
    [Display(Name = "Đã hoàn thành")] Completed = 3,
    [Display(Name = "Từ chối")] Rejected = 4
}

public enum BreachStatus
{
    [Display(Name = "Đang xử lý")] Open = 1,
    [Display(Name = "Đã thông báo cơ quan chức năng")] Notified = 2,
    [Display(Name = "Đã đóng")] Closed = 3
}

/// <summary>Sổ hoạt động xử lý dữ liệu cá nhân (căn cứ hồ sơ đánh giá tác động xử lý dữ liệu theo Nghị định 13/2023/NĐ-CP)</summary>
public class DataProcessingActivity
{
    public int Id { get; set; }
    [Required, StringLength(150)] public string Name { get; set; } = string.Empty;
    [Required, StringLength(500)] public string Purpose { get; set; } = string.Empty;
    [Required, StringLength(500)] public string DataCategories { get; set; } = string.Empty;
    [StringLength(300)] public string? Subjects { get; set; }
    public LegalBasis Basis { get; set; } = LegalBasis.Contract;
    /// <summary>Số tháng lưu trữ tối đa sau khi hết mục đích; 0 = theo quy định pháp luật, không tự xóa</summary>
    public int RetentionMonths { get; set; }
    [StringLength(300)] public string? Recipients { get; set; }
    /// <summary>Có chuyển dữ liệu ra nước ngoài (cần hồ sơ đánh giá tác động chuyển dữ liệu)</summary>
    public bool CrossBorder { get; set; }
    /// <summary>Có dữ liệu cá nhân nhạy cảm</summary>
    public bool Sensitive { get; set; }
    [StringLength(100)] public string? Owner { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Bản ghi sự đồng ý (hoặc rút lại) của chủ thể dữ liệu theo từng mục đích</summary>
public class ConsentRecord
{
    public int Id { get; set; }
    public PrivacySubject SubjectType { get; set; }
    public int SubjectId { get; set; }
    [Required, StringLength(200)] public string Purpose { get; set; } = string.Empty;
    public bool Granted { get; set; } = true;
    [StringLength(100)] public string? Source { get; set; }
    [StringLength(300)] public string? Note { get; set; }
    public int RecordedById { get; set; }
    public AppUser? RecordedBy { get; set; }
    public DateTime RecordedAt { get; set; } = DateTime.Now;
}

/// <summary>Yêu cầu của chủ thể dữ liệu (xử lý trong 72 giờ theo Điều 9 Nghị định 13)</summary>
public class DataSubjectRequest
{
    public int Id { get; set; }
    [Required, StringLength(30)] public string Number { get; set; } = string.Empty;
    public PrivacySubject SubjectType { get; set; }
    public int SubjectId { get; set; }
    [StringLength(150)] public string SubjectName { get; set; } = string.Empty;
    public DsrKind Kind { get; set; }
    [StringLength(1000)] public string? Description { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.Now;
    public DateTime DueAt { get; set; }
    public DsrStatus Status { get; set; } = DsrStatus.Received;
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public int? HandledById { get; set; }
    public AppUser? HandledBy { get; set; }
    public DateTime? CompletedAt { get; set; }
    [StringLength(1000)] public string? ResultNote { get; set; }
}

/// <summary>Sự cố vi phạm dữ liệu cá nhân (thông báo cơ quan chuyên trách trong 72 giờ theo Điều 23 Nghị định 13)</summary>
public class DataBreach
{
    public int Id { get; set; }
    [Required, StringLength(30)] public string Number { get; set; } = string.Empty;
    public DateTime DetectedAt { get; set; } = DateTime.Now;
    public DateTime DueAt { get; set; }
    [Required, StringLength(1000)] public string Description { get; set; } = string.Empty;
    [StringLength(500)] public string? DataAffected { get; set; }
    public int AffectedCount { get; set; }
    [StringLength(1000)] public string? Measures { get; set; }
    public bool SubjectsNotified { get; set; }
    public DateTime? AuthorityNotifiedAt { get; set; }
    public BreachStatus Status { get; set; } = BreachStatus.Open;
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
