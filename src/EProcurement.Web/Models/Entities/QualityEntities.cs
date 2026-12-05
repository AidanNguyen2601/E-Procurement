using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

public enum InspectionStatus
{
    [Display(Name = "Chờ kiểm tra")] Pending = 1,
    [Display(Name = "Đạt")] Passed = 2,
    [Display(Name = "Đạt có điều kiện")] Conditional = 3,
    [Display(Name = "Không đạt")] Failed = 4
}

/// <summary>
/// Phiếu kiểm tra chất lượng đầu vào (IQC) cho một phiếu nhận hàng: tự lập khi mặt hàng bắt buộc kiểm tra (hoặc cấu hình kiểm tra mọi lô),
/// người kiểm tra ghi số lượng lỗi từng dòng kèm ảnh chứng cứ. Kết quả cộng vào điểm rủi ro của NCC.
/// </summary>
public class QualityInspection : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số phiếu kiểm tra")] public string Number { get; set; } = string.Empty;
    public int GoodsReceiptId { get; set; }
    public GoodsReceipt? GoodsReceipt { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Display(Name = "Kết quả")] public InspectionStatus Status { get; set; } = InspectionStatus.Pending;
    [StringLength(1000)][Display(Name = "Nhận xét")] public string? Note { get; set; }
    public int? InspectorId { get; set; }
    public AppUser? Inspector { get; set; }
    public DateTime? InspectedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ICollection<QualityInspectionLine> Lines { get; set; } = new List<QualityInspectionLine>();
    public ICollection<QualityInspectionPhoto> Photos { get; set; } = new List<QualityInspectionPhoto>();
}

public class QualityInspectionLine
{
    public int Id { get; set; }
    public int QualityInspectionId { get; set; }
    public QualityInspection? QualityInspection { get; set; }
    public int GoodsReceiptLineId { get; set; }
    public GoodsReceiptLine? GoodsReceiptLine { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal QuantityInspected { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal QuantityDefect { get; set; }
    [StringLength(300)] public string? DefectReason { get; set; }
}

public class QualityInspectionPhoto
{
    public int Id { get; set; }
    public int QualityInspectionId { get; set; }
    public QualityInspection? QualityInspection { get; set; }
    [StringLength(260)] public string FileName { get; set; } = string.Empty;
    [StringLength(100)] public string ContentType { get; set; } = "image/jpeg";
    public long Size { get; set; }
    [StringLength(200)] public string? Caption { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
}
