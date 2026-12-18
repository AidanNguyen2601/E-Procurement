using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

/// <summary>Một đợt xuất bút toán sang phần mềm kế toán; chứng từ đã xuất mang mã đợt để không xuất trùng</summary>
public class AccountingBatch : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Required, StringLength(30)][Display(Name = "Mã đợt")] public string Number { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    [DataType(DataType.Date)] public DateTime FromDate { get; set; }
    [DataType(DataType.Date)] public DateTime ToDate { get; set; }
    public int InvoiceCount { get; set; }
    public int PaymentCount { get; set; }
    public int CreditNoteCount { get; set; }
    public int StockMovementCount { get; set; }
    public int LandedCostCount { get; set; }
    /// <summary>Số dòng bút toán (mỗi dòng = một cặp Nợ / Có)</summary>
    public int LineCount { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal TotalAmount { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}
