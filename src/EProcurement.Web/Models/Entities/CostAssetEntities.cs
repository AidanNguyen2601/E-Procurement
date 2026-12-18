using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

public enum LandedCostKind
{
    [Display(Name = "Vận chuyển")] Freight = 1,
    [Display(Name = "Bảo hiểm")] Insurance = 2,
    [Display(Name = "Thuế nhập khẩu")] ImportDuty = 3,
    [Display(Name = "Phí hải quan / bốc xếp")] Handling = 4,
    [Display(Name = "Khác")] Other = 9
}

public enum AllocationMethod
{
    [Display(Name = "Theo giá trị hàng")] ByValue = 1,
    [Display(Name = "Theo số lượng")] ByQuantity = 2
}

/// <summary>
/// Chi phí mua hàng (vận chuyển, bảo hiểm, thuế nhập khẩu…) phân bổ vào giá vốn hàng của một phiếu nhận.
/// Số tiền trước VAT cộng vào giá trị tồn tại ngày chứng từ (giá bình quân tăng); VAT đầu vào hạch toán riêng.
/// </summary>
public class LandedCost : IVersioned, IEntityScoped
{
    public int CompanyId { get; set; }
    /// <summary>Đợt xuất bút toán kế toán đã đưa chứng từ này đi (null = chưa xuất)</summary>
    public int? AccountingBatchId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số chứng từ")] public string Number { get; set; } = string.Empty;
    [Display(Name = "Phiếu nhận hàng")] public int GoodsReceiptId { get; set; }
    public GoodsReceipt? GoodsReceipt { get; set; }
    [Display(Name = "Loại chi phí")] public LandedCostKind Kind { get; set; } = LandedCostKind.Freight;
    [Display(Name = "Cách phân bổ")] public AllocationMethod Method { get; set; } = AllocationMethod.ByValue;
    [DataType(DataType.Date)][Display(Name = "Ngày chứng từ")] public DateTime Date { get; set; } = DateTime.Today;
    /// <summary>Nhà cung cấp dịch vụ có trong danh mục (tùy chọn); không có thì ghi tên</summary>
    public int? VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [StringLength(200)][Display(Name = "Đơn vị cung cấp dịch vụ")] public string? ProviderName { get; set; }
    [StringLength(50)][Display(Name = "Số hóa đơn chi phí")] public string? InvoiceRef { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Số tiền (trước VAT)")] public decimal Amount { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Thuế GTGT")] public decimal VatAmount { get; set; }
    [StringLength(500)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? CancelledAt { get; set; }
    public int? CancelledById { get; set; }
    public AppUser? CancelledBy { get; set; }
    [StringLength(500)] public string? CancelReason { get; set; }
    public ICollection<LandedCostLine> Lines { get; set; } = new List<LandedCostLine>();
}

public class LandedCostLine
{
    public int Id { get; set; }
    public int LandedCostId { get; set; }
    public LandedCost? LandedCost { get; set; }
    public int GoodsReceiptLineId { get; set; }
    public GoodsReceiptLine? GoodsReceiptLine { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Amount { get; set; }
}

public enum AssetKind
{
    [Display(Name = "Tài sản cố định")] FixedAsset = 1,
    [Display(Name = "Công cụ dụng cụ")] Tool = 2
}

public enum AssetStatus
{
    [Display(Name = "Đang sử dụng")] InUse = 1,
    [Display(Name = "Trong kho / chưa giao")] InStorage = 2,
    [Display(Name = "Hỏng / chờ sửa")] Broken = 3,
    [Display(Name = "Đã thanh lý")] Disposed = 9
}

/// <summary>Tài sản cố định / công cụ dụng cụ: ghi tăng từ phiếu nhận hàng hoặc nhập tay; khấu hao / phân bổ đường thẳng theo tháng</summary>
public class FixedAsset : IVersioned, IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Mã tài sản")] public string Code { get; set; } = string.Empty;
    [Required, StringLength(300)][Display(Name = "Tên tài sản")] public string Name { get; set; } = string.Empty;
    [Display(Name = "Loại")] public AssetKind Kind { get; set; } = AssetKind.FixedAsset;
    public int? ItemId { get; set; }
    public Item? Item { get; set; }
    /// <summary>Dòng phiếu nhận đã ghi tăng tài sản này (null = nhập tay)</summary>
    public int? GoodsReceiptLineId { get; set; }
    public GoodsReceiptLine? GoodsReceiptLine { get; set; }
    [StringLength(100)][Display(Name = "Số serial")] public string? SerialNo { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Nguyên giá")] public decimal Cost { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày ghi tăng")] public DateTime AcquiredDate { get; set; } = DateTime.Today;
    [DataType(DataType.Date)][Display(Name = "Bắt đầu khấu hao")] public DateTime DepreciationStart { get; set; } = DateTime.Today;
    [Range(1, 600)][Display(Name = "Thời gian sử dụng (tháng)")] public int UsefulLifeMonths { get; set; } = 36;
    [StringLength(100)][Display(Name = "Phòng ban sử dụng")] public string? Department { get; set; }
    [StringLength(200)][Display(Name = "Vị trí")] public string? Location { get; set; }
    [Display(Name = "Người giữ")] public int? HolderId { get; set; }
    public AppUser? Holder { get; set; }
    [Display(Name = "Tình trạng")] public AssetStatus Status { get; set; } = AssetStatus.InStorage;
    [DataType(DataType.Date)][Display(Name = "Ngày thanh lý")] public DateTime? DisposedDate { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Giá trị thu hồi")] public decimal? DisposalValue { get; set; }
    [StringLength(1000)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ICollection<FixedAssetEvent> Events { get; set; } = new List<FixedAssetEvent>();
}

public enum AssetEventKind
{
    [Display(Name = "Ghi tăng")] Acquire = 1,
    [Display(Name = "Bàn giao")] Handover = 2,
    [Display(Name = "Thu hồi về kho")] Return = 3,
    [Display(Name = "Báo hỏng")] Broken = 4,
    [Display(Name = "Sửa xong")] Repaired = 5,
    [Display(Name = "Thanh lý")] Dispose = 9
}

/// <summary>Lịch sử bàn giao / thu hồi / thanh lý của một tài sản</summary>
public class FixedAssetEvent
{
    public int Id { get; set; }
    public int FixedAssetId { get; set; }
    public FixedAsset? FixedAsset { get; set; }
    [DataType(DataType.Date)] public DateTime Date { get; set; } = DateTime.Today;
    public AssetEventKind Kind { get; set; }
    public int? HolderId { get; set; }
    public AppUser? Holder { get; set; }
    [StringLength(100)] public string? Department { get; set; }
    [StringLength(200)] public string? Location { get; set; }
    [StringLength(500)] public string? Note { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
