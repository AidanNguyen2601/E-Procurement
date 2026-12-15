using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

public enum PoChangeKind
{
    [Display(Name = "Điều chỉnh đơn hàng")] Adjust = 1,
    [Display(Name = "Đóng đơn giao thiếu")] CloseShort = 2
}

public enum PoChangeStatus
{
    [Display(Name = "Chờ Giám đốc duyệt")] Pending = 1,
    [Display(Name = "Đã áp dụng")] Applied = 2,
    [Display(Name = "Không duyệt")] Rejected = 3,
    [Display(Name = "Đã rút")] Withdrawn = 4
}

/// <summary>
/// Phiếu điều chỉnh một đơn mua hàng đã gửi NCC: giữ giá trị cũ và mới từng dòng. Đơn hàng chỉ đổi khi phiếu được áp dụng
/// (ngay khi lập nếu không làm tăng nghĩa vụ, hoặc sau khi Giám đốc duyệt).
/// </summary>
public class PurchaseOrderChange : IVersioned, IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    /// <summary>Lần điều chỉnh của đơn (1, 2, …), tính cả phiếu không được duyệt</summary>
    public int Revision { get; set; }
    public PoChangeKind Kind { get; set; } = PoChangeKind.Adjust;
    public PoChangeStatus Status { get; set; } = PoChangeStatus.Pending;
    [Required, StringLength(1000)] public string Reason { get; set; } = "";
    /// <summary>Vì sao phải trình Giám đốc (tăng giá, vượt ngưỡng…); null = được áp dụng ngay</summary>
    [StringLength(1000)] public string? ApprovalReason { get; set; }
    public DateTime OldDeliveryDate { get; set; }
    public DateTime NewDeliveryDate { get; set; }
    [StringLength(300)] public string? OldDeliveryAddress { get; set; }
    [StringLength(300)] public string? NewDeliveryAddress { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal OldTotal { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal NewTotal { get; set; }
    public int RequestedById { get; set; }
    public AppUser? RequestedBy { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.Now;
    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    /// <summary>Lúc điều chỉnh có hiệu lực với đơn hàng</summary>
    public DateTime? AppliedAt { get; set; }
    [StringLength(1000)] public string? DecisionNote { get; set; }
    public ICollection<PurchaseOrderChangeLine> Lines { get; set; } = new List<PurchaseOrderChangeLine>();

    [NotMapped] public string Code => $"DC{Revision:00}";
}

public class PurchaseOrderChangeLine
{
    public int Id { get; set; }
    public int PurchaseOrderChangeId { get; set; }
    public PurchaseOrderChange? PurchaseOrderChange { get; set; }
    /// <summary>Dòng của đơn hàng; null = mặt hàng thêm mới chưa được áp dụng</summary>
    public int? PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine? PurchaseOrderLine { get; set; }
    /// <summary>Mặt hàng thêm mới bởi phiếu này (số lượng và giá cũ = 0)</summary>
    public bool IsNew { get; set; }
    public int? ItemId { get; set; }
    [Required, StringLength(300)] public string Description { get; set; } = "";
    [StringLength(30)] public string? Unit { get; set; }
    [Column(TypeName = "decimal(18,3)")] public decimal OldQuantity { get; set; }
    [Column(TypeName = "decimal(18,3)")] public decimal NewQuantity { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal OldPrice { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal NewPrice { get; set; }
    [NotMapped] public bool Changed => OldQuantity != NewQuantity || OldPrice != NewPrice;
    [NotMapped] public decimal Delta => Math.Round(NewQuantity * NewPrice, 0) - Math.Round(OldQuantity * OldPrice, 0);
}

public enum PrFrequency
{
    [Display(Name = "Hằng tuần")] Weekly = 1,
    [Display(Name = "Hằng tháng")] Monthly = 2,
    [Display(Name = "Hằng quý")] Quarterly = 3,
    [Display(Name = "Hằng năm")] Yearly = 4
}

/// <summary>Đề nghị định kỳ: đến ngày thì hệ thống tạo một đề nghị NHÁP từ đề nghị mẫu; người phụ trách kiểm tra rồi tự gửi duyệt</summary>
public class PrSchedule : IVersioned, IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    public int SourceRequestId { get; set; }
    public PurchaseRequest? SourceRequest { get; set; }
    public int OwnerId { get; set; }
    public AppUser? Owner { get; set; }
    public PrFrequency Frequency { get; set; } = PrFrequency.Monthly;
    /// <summary>Ngày đầu tiên; các kỳ sau tính từ ngày này để giữ đúng ngày trong tháng (31/1 → 28/2 → 31/3)</summary>
    public DateTime StartDate { get; set; }
    public DateTime NextRunDate { get; set; }
    public DateTime? EndDate { get; set; }
    /// <summary>Ngày cần hàng = ngày tạo + số ngày này</summary>
    public int LeadDays { get; set; } = 14;
    public bool IsActive { get; set; } = true;
    public DateTime? LastRunAt { get; set; }
    public int? LastRequestId { get; set; }
    public PurchaseRequest? LastRequest { get; set; }
    [StringLength(500)] public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
