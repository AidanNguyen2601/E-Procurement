using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

public enum ServiceEntryStatus
{
    [Display(Name = "Nháp")] Draft = 1,
    [Display(Name = "Đã nghiệm thu")] Confirmed = 2,
    [Display(Name = "Từ chối")] Rejected = 3,
    [Display(Name = "Đã hủy")] Cancelled = 4
}

/// <summary>
/// Biên bản nghiệm thu dịch vụ (service entry) cho hợp đồng không có hàng hóa vật lý: thuê dịch vụ, bảo trì, tư vấn.
/// Ghi nhận dịch vụ đã thực hiện trong kỳ và kết quả nghiệm thu từng hạng mục; đợt thanh toán của hợp đồng có thể bị chặn đến khi có biên bản được nghiệm thu.
/// </summary>
public class ServiceEntry : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)] public string Number { get; set; } = string.Empty;
    public int ContractId { get; set; }
    public Contract? Contract { get; set; }
    public int? MilestoneId { get; set; }
    public ContractMilestone? Milestone { get; set; }
    [DataType(DataType.Date)] public DateTime PeriodFrom { get; set; } = DateTime.Today.AddDays(-30);
    [DataType(DataType.Date)] public DateTime PeriodTo { get; set; } = DateTime.Today;
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    [StringLength(2000)] public string? Description { get; set; }
    public ServiceEntryStatus Status { get; set; } = ServiceEntryStatus.Draft;
    public int? CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(1000)] public string? DecisionNote { get; set; }
    public ICollection<ServiceEntryLine> Lines { get; set; } = new List<ServiceEntryLine>();
}

public class ServiceEntryLine
{
    public int Id { get; set; }
    public int ServiceEntryId { get; set; }
    public ServiceEntry? ServiceEntry { get; set; }
    [Required, StringLength(300)] public string Description { get; set; } = string.Empty;
    [StringLength(30)] public string? Unit { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; } = 1;
    [Column(TypeName = "decimal(18,0)")] public decimal UnitPrice { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Amount { get; set; }
    /// <summary>Hạng mục được nghiệm thu (đạt yêu cầu); hạng mục không đạt không được tính vào giá trị nghiệm thu</summary>
    public bool Accepted { get; set; } = true;
    [StringLength(300)] public string? Note { get; set; }
}
