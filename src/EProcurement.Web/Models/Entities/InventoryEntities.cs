using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

// ===================================================================== D1. Tồn kho và điểm đặt hàng lại
public enum StockMovementType
{
    [Display(Name = "Xuất kho")] Issue = 1, [Display(Name = "Điều chỉnh kiểm kê")] Adjust = 2,
    [Display(Name = "Chuyển kho (đi)")] TransferOut = 3, [Display(Name = "Chuyển kho (đến)")] TransferIn = 4
}

/// <summary>
/// Kho của một pháp nhân. Mỗi pháp nhân có đúng một kho mặc định (tự tạo khi cần): nhận hàng, xuất kho và tồn đầu kỳ không chọn kho thì vào kho này.
/// Số tồn của toàn công ty (điểm đặt hàng lại, đề nghị bổ sung) vẫn tính trên tổng các kho.
/// </summary>
public class Warehouse : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Required(ErrorMessage = "Nhập mã kho"), StringLength(20)][Display(Name = "Mã kho")] public string Code { get; set; } = string.Empty;
    [Required(ErrorMessage = "Nhập tên kho"), StringLength(150)][Display(Name = "Tên kho")] public string Name { get; set; } = string.Empty;
    [StringLength(300)][Display(Name = "Địa chỉ")] public string? Address { get; set; }
    [Display(Name = "Kho mặc định")] public bool IsDefault { get; set; }
    [Display(Name = "Đang dùng")] public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Phiếu chuyển hàng giữa hai kho (tạo cặp dòng xuất / nhập trong <see cref="StockMovement"/>)</summary>
public class StockTransfer : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Required, StringLength(30)] public string Number { get; set; } = string.Empty;
    public int FromWarehouseId { get; set; }
    public Warehouse? FromWarehouse { get; set; }
    public int ToWarehouseId { get; set; }
    public Warehouse? ToWarehouse { get; set; }
    [DataType(DataType.Date)] public DateTime Date { get; set; } = DateTime.Today;
    [StringLength(300)] public string? Note { get; set; }
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ICollection<StockTransferLine> Lines { get; set; } = new List<StockTransferLine>();
}

public class StockTransferLine
{
    public int Id { get; set; }
    public int StockTransferId { get; set; }
    public StockTransfer? StockTransfer { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; }
}

public enum StocktakeStatus
{
    [Display(Name = "Đang kiểm")] Counting = 1, [Display(Name = "Chờ duyệt")] PendingApproval = 2,
    [Display(Name = "Đã duyệt")] Approved = 3, [Display(Name = "Đã hủy")] Cancelled = 4
}

/// <summary>
/// Đợt kiểm kê một kho: chụp số tồn trên hệ thống, đếm thực tế (nhập hoặc quét mã), chênh lệch được Giám đốc duyệt rồi
/// ghi thành điều chỉnh kiểm kê của kho. Chỉ mặt hàng đang theo dõi tồn kho mới kiểm kê được.
/// </summary>
public class Stocktake : IEntityScoped, IVersioned
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)] public string Number { get; set; } = string.Empty;
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    [DataType(DataType.Date)] public DateTime Date { get; set; } = DateTime.Today;
    [StringLength(300)] public string? Note { get; set; }
    public StocktakeStatus Status { get; set; } = StocktakeStatus.Counting;
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SubmittedAt { get; set; }
    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(500)] public string? DecisionNote { get; set; }
    public ICollection<StocktakeLine> Lines { get; set; } = new List<StocktakeLine>();
}

public class StocktakeLine
{
    public int Id { get; set; }
    public int StocktakeId { get; set; }
    public Stocktake? Stocktake { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    /// <summary>Tồn trên hệ thống lúc bắt đầu kiểm kê</summary>
    [Column(TypeName = "decimal(18,2)")] public decimal SystemQty { get; set; }
    /// <summary>Số đếm thực tế; null = chưa đếm (không điều chỉnh)</summary>
    [Column(TypeName = "decimal(18,2)")] public decimal? CountedQty { get; set; }
    [StringLength(300)] public string? Note { get; set; }
    /// <summary>Lô được đếm (mặt hàng có lô: mỗi lô một dòng, cộng một dòng hàng không ghi lô nếu có); cả hai null = hàng không ghi lô</summary>
    [StringLength(50)] public string? LotNo { get; set; }
    public DateTime? LotExpiry { get; set; }
    [NotMapped] public decimal? Diff => CountedQty - SystemQty;
}

/// <summary>
/// Chính sách tồn kho của một mặt hàng được theo dõi. Nhập kho lấy từ phiếu nhận hàng (số lượng đạt) kể từ ngày bắt đầu theo dõi;
/// xuất kho và điều chỉnh kiểm kê ghi trong <see cref="StockMovement"/>. Một kho chung cho toàn công ty.
/// </summary>
public class ItemStockPolicy : IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    [DataType(DataType.Date)][Display(Name = "Theo dõi từ ngày")] public DateTime TrackFrom { get; set; } = DateTime.Today;
    [Column(TypeName = "decimal(18,2)")][Range(0, 1_000_000_000)][Display(Name = "Tồn đầu kỳ")] public decimal Opening { get; set; }
    /// <summary>Đơn giá của tồn đầu kỳ (VND, trước VAT) để tính giá trị tồn; null = lấy giá tham khảo của mặt hàng</summary>
    [Column(TypeName = "decimal(18,2)")][Range(0, 100_000_000_000)][Display(Name = "Đơn giá tồn đầu kỳ")] public decimal? OpeningUnitCost { get; set; }
    [Column(TypeName = "decimal(18,2)")][Range(0, 1_000_000_000)][Display(Name = "Điểm đặt hàng lại")] public decimal ReorderPoint { get; set; }
    [Column(TypeName = "decimal(18,2)")][Range(0, 1_000_000_000)][Display(Name = "Tồn an toàn")] public decimal SafetyStock { get; set; }
    [Column(TypeName = "decimal(18,2)")][Range(0, 1_000_000_000)][Display(Name = "Số lượng đặt mỗi lần")] public decimal ReorderQty { get; set; }
    /// <summary>Kho đang giữ tồn đầu kỳ; null = kho mặc định (ghi cố định khi đổi kho mặc định để tồn từng kho không xê dịch)</summary>
    public int? OpeningWarehouseId { get; set; }
    [Range(0, 365)][Display(Name = "Thời gian giao hàng (ngày)")] public int LeadTimeDays { get; set; } = 14;
    public bool IsActive { get; set; } = true;
    [StringLength(300)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public class StockMovement : IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public StockMovementType Type { get; set; }
    /// <summary>Xuất: số dương (trừ tồn). Điều chỉnh: số có dấu (+ tăng, − giảm)</summary>
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; }
    [DataType(DataType.Date)] public DateTime Date { get; set; } = DateTime.Today;
    /// <summary>Kho phát sinh; null = kho mặc định (dữ liệu trước khi có nhiều kho)</summary>
    public int? WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public int? TransferId { get; set; }
    public int? StocktakeId { get; set; }
    /// <summary>Lô đã xuất / chuyển (khớp số lô và hạn dùng trên phiếu nhận); cả hai null = không ghi lô</summary>
    [StringLength(50)] public string? LotNo { get; set; }
    public DateTime? LotExpiry { get; set; }
    /// <summary>Đợt xuất bút toán kế toán đã gồm phát sinh này (không xuất lại)</summary>
    public int? AccountingBatchId { get; set; }
    /// <summary>Xuất theo phiếu yêu cầu cấp phát</summary>
    public int? StockRequestId { get; set; }
    [StringLength(100)] public string? Department { get; set; }
    [StringLength(300)] public string? Note { get; set; }
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

// ===================================================================== D3. Kênh thông báo ngoài (Teams, Zalo)
public class ChannelLog
{
    public long Id { get; set; }
    [Required, StringLength(20)] public string Channel { get; set; } = string.Empty;
    [StringLength(100)] public string? Recipient { get; set; }
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    public bool Success { get; set; }
    [StringLength(500)] public string? Error { get; set; }
    public int? NotificationId { get; set; }
    public DateTime At { get; set; } = DateTime.Now;
}

public enum StockRequestStatus
{
    [Display(Name = "Chờ trưởng bộ phận duyệt")] Pending = 1,
    [Display(Name = "Đã duyệt – chờ xuất kho")] Approved = 2,
    [Display(Name = "Đã xuất kho")] Issued = 3,
    [Display(Name = "Bị từ chối")] Rejected = 4,
    [Display(Name = "Đã hủy")] Cancelled = 5
}

/// <summary>Phiếu yêu cầu cấp phát: phòng ban xin hàng có sẵn trong kho; trưởng bộ phận duyệt, kho xuất theo phiếu</summary>
public class StockRequest : IEntityScoped, IVersioned
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số phiếu")] public string Number { get; set; } = string.Empty;
    public int RequesterId { get; set; }
    public AppUser? Requester { get; set; }
    [Required, StringLength(100)][Display(Name = "Phòng ban")] public string Department { get; set; } = string.Empty;
    [Display(Name = "Kho")] public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày cần")] public DateTime NeededDate { get; set; } = DateTime.Today;
    [StringLength(500)][Display(Name = "Mục đích sử dụng")] public string? Purpose { get; set; }
    [Display(Name = "Trạng thái")] public StockRequestStatus Status { get; set; } = StockRequestStatus.Pending;
    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(500)] public string? DecisionNote { get; set; }
    public int? IssuedById { get; set; }
    public AppUser? IssuedBy { get; set; }
    public DateTime? IssuedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ICollection<StockRequestLine> Lines { get; set; } = new List<StockRequestLine>();
}

public class StockRequestLine
{
    public int Id { get; set; }
    public int StockRequestId { get; set; }
    public StockRequest? StockRequest { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; }
    /// <summary>Số thực xuất (có thể ít hơn số xin khi kho thiếu); null = chưa xuất</summary>
    [Column(TypeName = "decimal(18,2)")] public decimal? IssuedQty { get; set; }
    [StringLength(300)] public string? Note { get; set; }
}

/// <summary>Điểm đặt hàng lại riêng của một mặt hàng tại một kho (bổ sung cho mức chung toàn công ty ở chính sách tồn kho)</summary>
public class WarehouseStockLevel : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal ReorderPoint { get; set; }
    /// <summary>Mức cần bù tới; null = 2 lần điểm đặt hàng lại</summary>
    [Column(TypeName = "decimal(18,2)")] public decimal? TargetQty { get; set; }
}

/// <summary>Khóa sổ kho một tháng: chốt số lượng và giá trị từng mặt hàng tại ngày cuối kỳ; sau đó không ghi được chứng từ kho vào kỳ này</summary>
public class InventoryClose : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [DataType(DataType.Date)][Display(Name = "Khóa sổ đến ngày")] public DateTime PeriodEnd { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal TotalValue { get; set; }
    public int ClosedById { get; set; }
    public AppUser? ClosedBy { get; set; }
    public DateTime ClosedAt { get; set; } = DateTime.Now;
    [StringLength(300)] public string? Note { get; set; }
    public DateTime? ReopenedAt { get; set; }
    public int? ReopenedById { get; set; }
    public AppUser? ReopenedBy { get; set; }
    [StringLength(300)] public string? ReopenReason { get; set; }
    public ICollection<InventoryCloseLine> Lines { get; set; } = new List<InventoryCloseLine>();
}

public class InventoryCloseLine
{
    public int Id { get; set; }
    public int InventoryCloseId { get; set; }
    public InventoryClose? InventoryClose { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Qty { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal AvgCost { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Value { get; set; }
}
