using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

public enum ReturnReason
{
    [Display(Name = "Hàng lỗi / không đạt chất lượng")] Defective = 1,
    [Display(Name = "Giao sai chủng loại / quy cách")] WrongItem = 2,
    [Display(Name = "Giao thừa so với đơn")] Excess = 3,
    [Display(Name = "Hư hỏng khi vận chuyển")] Damaged = 4,
    [Display(Name = "Lý do khác")] Other = 9
}

public enum ReturnStatus
{
    [Display(Name = "Nháp")] Draft = 1,
    [Display(Name = "Đã gửi trả NCC")] Sent = 2,
    [Display(Name = "NCC đã nhận lại")] Confirmed = 3,
    [Display(Name = "Đã hủy")] Cancelled = 4
}

/// <summary>
/// Phiếu trả hàng cho NCC. Khi NCC xác nhận đã nhận lại, số lượng đã nhận đạt của PO giảm tương ứng
/// (PO mở lại để NCC giao bù hoặc để lập hóa đơn ghi có).
/// </summary>
public class VendorReturn : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số phiếu trả")] public string Number { get; set; } = string.Empty;
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public int? GoodsReceiptId { get; set; }
    public GoodsReceipt? GoodsReceipt { get; set; }
    /// <summary>Kho xuất hàng trả (khi trừ tồn); null = kho của phiếu nhận, hoặc kho mặc định</summary>
    [Display(Name = "Kho xuất trả")] public int? WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày trả")] public DateTime ReturnDate { get; set; } = DateTime.Today;
    [Display(Name = "Lý do")] public ReturnReason Reason { get; set; } = ReturnReason.Defective;
    [StringLength(1000)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    [Display(Name = "Trạng thái")] public ReturnStatus Status { get; set; } = ReturnStatus.Draft;
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? ConfirmedAt { get; set; }
    public int? ConfirmedById { get; set; }
    public AppUser? ConfirmedBy { get; set; }
    [StringLength(200)][Display(Name = "Chứng từ NCC xác nhận")] public string? ConfirmRef { get; set; }
    public ICollection<VendorReturnLine> Lines { get; set; } = new List<VendorReturnLine>();
    [NotMapped] public decimal Value => Lines.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 0));
}

public class VendorReturnLine
{
    public int Id { get; set; }
    public int VendorReturnId { get; set; }
    public VendorReturn? VendorReturn { get; set; }
    public int PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine? PurchaseOrderLine { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; }
    /// <summary>Đơn giá PO tại thời điểm trả (chưa VAT)</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal UnitPrice { get; set; }
    [StringLength(300)] public string? Note { get; set; }
    /// <summary>Lô trả lại (để trừ đúng lô trong kho); cả hai null = không ghi lô</summary>
    [StringLength(50)] public string? LotNo { get; set; }
    public DateTime? LotExpiry { get; set; }
}

public enum CreditNoteKind
{
    [Display(Name = "Trả hàng")] Return = 1,
    [Display(Name = "Điều chỉnh giá")] PriceAdjustment = 2,
    [Display(Name = "Chiết khấu / khuyến mại")] Discount = 3,
    [Display(Name = "Khác")] Other = 9
}

public enum CreditNoteStatus
{
    [Display(Name = "Chờ xác nhận")] Received = 1,
    [Display(Name = "Đã xác nhận – chờ trừ vào thanh toán")] Confirmed = 2,
    [Display(Name = "Đã trừ vào thanh toán")] Applied = 3,
    [Display(Name = "Từ chối")] Rejected = 4
}

/// <summary>
/// Hóa đơn điều chỉnh giảm / ghi có của NCC. Sau khi kế toán xác nhận, số tiền được tự động trừ vào đề nghị thanh toán
/// theo hóa đơn kế tiếp của chính NCC đó (tối đa bằng số phải trả của đề nghị).
/// </summary>
public class VendorCreditNote : IEntityScoped
{
    public int CompanyId { get; set; }
    /// <summary>Đợt xuất bút toán kế toán đã đưa chứng từ này đi (null = chưa xuất)</summary>
    public int? AccountingBatchId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số chứng từ")] public string Number { get; set; } = string.Empty;
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    /// <summary>Hóa đơn gốc được điều chỉnh (nếu có)</summary>
    public int? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    public int? VendorReturnId { get; set; }
    public VendorReturn? VendorReturn { get; set; }
    [Display(Name = "Loại")] public CreditNoteKind Kind { get; set; } = CreditNoteKind.Return;
    [Required(ErrorMessage = "Nhập số hóa đơn điều chỉnh"), StringLength(30)][Display(Name = "Số hóa đơn điều chỉnh của NCC")] public string CreditNoteNo { get; set; } = string.Empty;
    [DataType(DataType.Date)][Display(Name = "Ngày")] public DateTime NoteDate { get; set; } = DateTime.Today;
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tiền hàng giảm")] public decimal SubTotal { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Thuế GTGT giảm")] public decimal VatAmount { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tổng giảm trừ")] public decimal Total { get; set; }
    [StringLength(1000)][Display(Name = "Lý do / ghi chú")] public string? Note { get; set; }
    [Display(Name = "Trạng thái")] public CreditNoteStatus Status { get; set; } = CreditNoteStatus.Received;
    /// <summary>Đề nghị thanh toán đã trừ khoản này</summary>
    public int? AppliedPaymentId { get; set; }
    public Payment? AppliedPayment { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal AppliedAmount { get; set; }
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(500)] public string? DecisionNote { get; set; }
}
