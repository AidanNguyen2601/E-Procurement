using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

public enum BudgetTransferStatus
{
    [Display(Name = "Chờ duyệt")] Requested = 1,
    [Display(Name = "Đã duyệt")] Approved = 2,
    [Display(Name = "Từ chối")] Rejected = 3
}

/// <summary>Đề nghị chuyển ngân sách giữa hai dòng ngân sách cùng năm; khi được duyệt, số tiền được trừ ở dòng nguồn và cộng vào dòng nhận</summary>
public class BudgetTransfer : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)] public string Number { get; set; } = string.Empty;
    public int FromBudgetId { get; set; }
    public Budget? FromBudget { get; set; }
    public int ToBudgetId { get; set; }
    public Budget? ToBudget { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Amount { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; } = string.Empty;
    public BudgetTransferStatus Status { get; set; } = BudgetTransferStatus.Requested;
    public int RequestedById { get; set; }
    public AppUser? RequestedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(500)] public string? DecisionNote { get; set; }
}
