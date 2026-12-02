using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

// ===================================================================== D1. Tồn kho và điểm đặt hàng lại
public enum StockMovementType { [Display(Name = "Xuất kho")] Issue = 1, [Display(Name = "Điều chỉnh kiểm kê")] Adjust = 2 }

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
    [Column(TypeName = "decimal(18,2)")][Range(0, 1_000_000_000)][Display(Name = "Điểm đặt hàng lại")] public decimal ReorderPoint { get; set; }
    [Column(TypeName = "decimal(18,2)")][Range(0, 1_000_000_000)][Display(Name = "Tồn an toàn")] public decimal SafetyStock { get; set; }
    [Column(TypeName = "decimal(18,2)")][Range(0, 1_000_000_000)][Display(Name = "Số lượng đặt mỗi lần")] public decimal ReorderQty { get; set; }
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
