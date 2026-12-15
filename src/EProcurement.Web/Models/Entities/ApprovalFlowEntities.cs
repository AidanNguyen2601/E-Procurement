using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

/// <summary>
/// Luồng duyệt do Quản trị cấu hình cho đề nghị mua hàng / đơn mua hàng. Chứng từ không khớp luồng nào thì theo quy tắc mặc định
/// (Trưởng bộ phận → Giám đốc theo hạn mức). Phạm vi để trống = mọi giá trị.
/// </summary>
public class ApprovalFlow : IVersioned
{
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    /// <summary>0 = mọi pháp nhân</summary>
    public int CompanyId { get; set; }
    [Required(ErrorMessage = "Nhập tên luồng"), StringLength(150)] public string Name { get; set; } = "";
    /// <summary>PR hoặc PO</summary>
    public DocType DocumentType { get; set; } = DocType.PR;
    [StringLength(100)] public string? Department { get; set; }
    /// <summary>Áp dụng khi chứng từ có ít nhất một dòng thuộc nhóm hàng này (hoặc nhóm con)</summary>
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal MinAmount { get; set; }
    /// <summary>Giá trị phải nhỏ hơn mức này; null = không giới hạn</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal? MaxAmount { get; set; }
    /// <summary>Hạn duyệt không tính thứ Bảy, Chủ nhật</summary>
    public bool SkipWeekend { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public int? UpdatedById { get; set; }
    public ICollection<ApprovalFlowStep> Steps { get; set; } = new List<ApprovalFlowStep>();
}

/// <summary>Một bước duyệt. Các bước cùng <see cref="Order"/> chạy song song.</summary>
public class ApprovalFlowStep
{
    public int Id { get; set; }
    public int ApprovalFlowId { get; set; }
    public ApprovalFlow? ApprovalFlow { get; set; }
    public int Order { get; set; } = 1;
    [Required, StringLength(100)] public string Name { get; set; } = "";
    /// <summary>Người duyệt: dept | parent | role:Vai trò | user:Id</summary>
    [Required, StringLength(120)] public string Approver { get; set; } = "dept";
    /// <summary>Khi nhiều bước song song: true = tất cả phải duyệt; false = chỉ cần một</summary>
    public bool RequireAll { get; set; } = true;
    /// <summary>Bước chỉ áp dụng khi giá trị chứng từ lớn hơn mức này</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal MinAmount { get; set; }
    /// <summary>Hạn duyệt (giờ); 0 = không đặt hạn</summary>
    public int SlaHours { get; set; }
    /// <summary>Quá hạn thì giao thêm cho người này; null = không chuyển cấp</summary>
    [StringLength(120)] public string? EscalateTo { get; set; }
}

public enum ApprovalTaskStatus
{
    [Display(Name = "Chưa tới lượt")] Waiting = 0,
    [Display(Name = "Đang chờ duyệt")] Pending = 1,
    [Display(Name = "Đã duyệt")] Approved = 2,
    [Display(Name = "Từ chối")] Rejected = 3,
    [Display(Name = "Bỏ qua")] Skipped = 4,
    [Display(Name = "Đã hủy")] Cancelled = 5
}

/// <summary>Việc duyệt của một chứng từ, chụp từ luồng lúc gửi duyệt: sửa luồng sau đó không ảnh hưởng chứng từ đang chờ</summary>
public class ApprovalTask : IVersioned, IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    public DocType DocumentType { get; set; }
    public int DocumentId { get; set; }
    /// <summary>Lần trình (bị từ chối rồi gửi lại = lần mới)</summary>
    public int Round { get; set; } = 1;
    [StringLength(150)] public string FlowName { get; set; } = "";
    public int Order { get; set; }
    [StringLength(100)] public string Name { get; set; } = "";
    /// <summary>Người duyệt đã xác định: dept:Phòng | role:Vai trò | user:Id</summary>
    [StringLength(120)] public string Approver { get; set; } = "";
    public bool RequireAll { get; set; } = true;
    /// <summary>Người lập chứng từ – không được tự duyệt</summary>
    public int OwnerId { get; set; }
    public ApprovalTaskStatus Status { get; set; }
    public int SlaHours { get; set; }
    public bool SkipWeekend { get; set; }
    public DateTime? ActivatedAt { get; set; }
    public DateTime? DueAt { get; set; }
    [StringLength(120)] public string? EscalateTo { get; set; }
    /// <summary>Đã chuyển cấp: cả người duyệt ban đầu lẫn người được chuyển đều duyệt được</summary>
    public DateTime? EscalatedAt { get; set; }
    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(300)] public string? Note { get; set; }
}
