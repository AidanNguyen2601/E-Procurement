using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

public enum ComplaintType
{
    [Display(Name = "Chất lượng hàng hóa")] Quality = 1,
    [Display(Name = "Thiếu / sai số lượng")] Quantity = 2,
    [Display(Name = "Giao hàng trễ / sai hẹn")] Delivery = 3,
    [Display(Name = "Chứng từ / hóa đơn")] Documentation = 4,
    [Display(Name = "Bảo hành")] Warranty = 5,
    [Display(Name = "Khác")] Other = 9
}

public enum ComplaintSeverity
{
    [Display(Name = "Nhẹ")] Minor = 1,
    [Display(Name = "Nghiêm trọng")] Major = 2,
    [Display(Name = "Rất nghiêm trọng")] Critical = 3
}

public enum ComplaintStatus
{
    [Display(Name = "Mới lập")] Open = 1,
    [Display(Name = "Đã gửi NCC")] Sent = 2,
    [Display(Name = "NCC đã phản hồi")] Responded = 3,
    [Display(Name = "Đã đóng")] Closed = 4,
    [Display(Name = "Đã hủy")] Cancelled = 5
}

/// <summary>
/// Khiếu nại nhà cung cấp (chất lượng, thiếu hàng, bảo hành...): có hạn phản hồi theo mức độ, NCC trả lời qua cổng bằng
/// nguyên nhân gốc + hành động khắc phục / phòng ngừa (CAPA); bên mua chấp nhận (đóng) hoặc yêu cầu bổ sung (gửi lại).
/// </summary>
public class VendorComplaint : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số khiếu nại")] public string Number { get; set; } = string.Empty;
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public int? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int? GoodsReceiptId { get; set; }
    public GoodsReceipt? GoodsReceipt { get; set; }
    public int? GoodsReceiptLineId { get; set; }
    public GoodsReceiptLine? GoodsReceiptLine { get; set; }
    public int? QualityInspectionId { get; set; }
    public QualityInspection? QualityInspection { get; set; }
    [Display(Name = "Loại")] public ComplaintType Type { get; set; } = ComplaintType.Quality;
    [Display(Name = "Mức độ")] public ComplaintSeverity Severity { get; set; } = ComplaintSeverity.Minor;
    public ComplaintStatus Status { get; set; } = ComplaintStatus.Open;
    [Required, StringLength(200)][Display(Name = "Tiêu đề")] public string Title { get; set; } = string.Empty;
    [Required, StringLength(2000)][Display(Name = "Mô tả")] public string Description { get; set; } = string.Empty;
    [StringLength(500)][Display(Name = "Yêu cầu xử lý")] public string? DesiredResolution { get; set; }
    [Display(Name = "Hạn phản hồi")] public DateTime? ResponseDueDate { get; set; }
    // CAPA do NCC nhập
    [StringLength(1500)][Display(Name = "Nguyên nhân gốc")] public string? RootCause { get; set; }
    [StringLength(1500)][Display(Name = "Hành động khắc phục")] public string? CorrectiveAction { get; set; }
    [StringLength(1500)][Display(Name = "Hành động phòng ngừa")] public string? PreventiveAction { get; set; }
    [Display(Name = "Dự kiến hoàn thành")] public DateTime? ExpectedCompletion { get; set; }
    public int ResponseRound { get; set; }
    public DateTime? RespondedAt { get; set; }
    public int? RespondedByVendorUserId { get; set; }
    [StringLength(500)][Display(Name = "Yêu cầu bổ sung")] public string? MoreInfoRequest { get; set; }
    [StringLength(1000)][Display(Name = "Kết luận")] public string? Resolution { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int? ClosedById { get; set; }
    public AppUser? ClosedBy { get; set; }
    public int? CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SentAt { get; set; }
}
