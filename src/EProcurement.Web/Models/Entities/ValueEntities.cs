using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

// ===================================================================== B1. Theo dõi tiết kiệm
public enum SavingsType
{
    [Display(Name = "Cạnh tranh giá")] Competition = 1,
    [Display(Name = "Đàm phán")] Negotiation = 2,
    [Display(Name = "Điều chỉnh yêu cầu / giảm nhu cầu")] Specification = 3,
    [Display(Name = "Gom nhu cầu, mua số lượng lớn")] Consolidation = 4,
    [Display(Name = "Khác")] Other = 9
}

public enum SavingsStatus
{
    [Display(Name = "Ghi nhận (chưa xác nhận)")] Identified = 1,
    [Display(Name = "Đã xác nhận (Kế toán)")] Validated = 2,
    [Display(Name = "Đã thực hiện")] Realized = 3,
    [Display(Name = "Loại bỏ")] Rejected = 4
}

/// <summary>
/// Một khoản tiết kiệm có căn cứ: đường cơ sở (dự toán / giá mua kỳ trước…) so với giá mới. Âm = chi tăng so với cơ sở.
/// Ghi nhận khi chọn nhà thầu → Kế toán xác nhận đường cơ sở → đã thực hiện khi gói hoàn tất (so với chi thực tế).
/// </summary>
public class SavingsEntry : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    public int? PackageId { get; set; }
    public ProcurementPackage? Package { get; set; }
    [Required, StringLength(250)][Display(Name = "Nội dung")] public string Title { get; set; } = string.Empty;
    [Display(Name = "Loại tiết kiệm")] public SavingsType Type { get; set; } = SavingsType.Competition;
    [StringLength(100)][Display(Name = "Phòng ban")] public string? Department { get; set; }
    [StringLength(100)][Display(Name = "Nhóm hàng / lĩnh vực")] public string? CategoryName { get; set; }
    [Display(Name = "Hình thức")] public ProcurementMethod? Method { get; set; }
    [StringLength(250)][Display(Name = "Căn cứ đường cơ sở")] public string? BaselineBasis { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Đường cơ sở")] public decimal Baseline { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Giá mới (đã chọn)")] public decimal NewAmount { get; set; }
    [Display(Name = "Trạng thái")] public SavingsStatus Status { get; set; } = SavingsStatus.Identified;
    /// <summary>Tiết kiệm thực hiện = đường cơ sở − chi thực tế khi gói hoàn tất</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal? Realized { get; set; }
    public DateTime? RealizedAt { get; set; }
    public int? ValidatedById { get; set; }
    public AppUser? ValidatedBy { get; set; }
    public DateTime? ValidatedAt { get; set; }
    [StringLength(1000)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public bool IsAuto { get; set; }
    public int? CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    /// <summary>Ngày ghi nhận tiết kiệm (thời điểm chọn nhà thầu / ký) – dùng gom theo tháng, năm</summary>
    public DateTime RecognizedAt { get; set; } = DateTime.Today;

    [NotMapped] public decimal Identified => Baseline - NewAmount;
}

// ===================================================================== B3. Quản lý hợp đồng sau ký
public enum ClauseRisk { [Display(Name = "Thấp")] Low = 1, [Display(Name = "Trung bình")] Medium = 2, [Display(Name = "Cao")] High = 3 }

/// <summary>Thư viện điều khoản chuẩn (pháp lý đã duyệt) để chèn vào hợp đồng</summary>
public class ClauseTemplate : IVersioned
{
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Mã")] public string Code { get; set; } = string.Empty;
    [Required, StringLength(200)][Display(Name = "Tên điều khoản")] public string Title { get; set; } = string.Empty;
    [StringLength(100)][Display(Name = "Nhóm")] public string Category { get; set; } = "Chung";
    [Required, StringLength(4000)][Display(Name = "Nội dung chuẩn")] public string Text { get; set; } = string.Empty;
    [Display(Name = "Rủi ro khi sửa đổi")] public ClauseRisk Risk { get; set; } = ClauseRisk.Medium;
    [Display(Name = "Bắt buộc có trong hợp đồng")] public bool IsMandatory { get; set; }
    public bool IsActive { get; set; } = true;
    public int Version { get; set; } = 1;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public class ContractClause
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public Contract? Contract { get; set; }
    public int? TemplateId { get; set; }
    public ClauseTemplate? Template { get; set; }
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    [Required, StringLength(4000)] public string Text { get; set; } = string.Empty;
    /// <summary>Nội dung khác bản chuẩn tại thời điểm chèn (thương lượng sửa đổi) – cần pháp chế xem xét</summary>
    public bool Deviates { get; set; }
    public int TemplateVersion { get; set; }
    public int SortOrder { get; set; }
}

public enum ObligationParty { [Display(Name = "Bên mua")] Buyer = 1, [Display(Name = "Nhà cung cấp")] Vendor = 2 }
public enum ObligationStatus { [Display(Name = "Đang chờ")] Open = 1, [Display(Name = "Đã hoàn thành")] Done = 2, [Display(Name = "Miễn / hủy")] Waived = 3 }

/// <summary>Nghĩa vụ / cột mốc phải theo dõi trong hợp đồng (nộp bảo lãnh, báo cáo định kỳ, bảo trì, đào tạo…)</summary>
public class ContractObligation
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public Contract? Contract { get; set; }
    [Required, StringLength(250)][Display(Name = "Nghĩa vụ")] public string Title { get; set; } = string.Empty;
    [Display(Name = "Bên thực hiện")] public ObligationParty Party { get; set; } = ObligationParty.Vendor;
    [DataType(DataType.Date)][Display(Name = "Hạn")] public DateTime DueDate { get; set; } = DateTime.Today.AddDays(30);
    /// <summary>Lặp lại mỗi N tháng sau khi hoàn thành (0 = một lần)</summary>
    [Range(0, 60)][Display(Name = "Lặp lại (tháng)")] public int RepeatMonths { get; set; }
    public int? OwnerUserId { get; set; }
    public AppUser? Owner { get; set; }
    public ObligationStatus Status { get; set; } = ObligationStatus.Open;
    public DateTime? CompletedAt { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}

/// <summary>Chỉ tiêu dịch vụ (SLA / KPI) của hợp đồng; kết quả đo từng kỳ</summary>
public class ContractKpi
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public Contract? Contract { get; set; }
    [Required, StringLength(200)][Display(Name = "Chỉ tiêu")] public string Name { get; set; } = string.Empty;
    [StringLength(30)][Display(Name = "Đơn vị")] public string? Unit { get; set; }
    [Column(TypeName = "decimal(18,4)")][Display(Name = "Mục tiêu")] public decimal Target { get; set; }
    [Display(Name = "Càng cao càng tốt")] public bool HigherIsBetter { get; set; } = true;
    /// <summary>Phạt (% giá trị hợp đồng) cho mỗi kỳ không đạt; 0 = không phạt</summary>
    [Column(TypeName = "decimal(5,2)")][Range(0, 100)][Display(Name = "Phạt mỗi kỳ không đạt (%)")] public decimal PenaltyPercent { get; set; }
    public ICollection<ContractKpiReading> Readings { get; set; } = new List<ContractKpiReading>();
}

public class ContractKpiReading
{
    public int Id { get; set; }
    public int KpiId { get; set; }
    public ContractKpi? Kpi { get; set; }
    [Required, StringLength(50)] public string Period { get; set; } = string.Empty;
    [Column(TypeName = "decimal(18,4)")] public decimal Value { get; set; }
    [StringLength(500)] public string? Note { get; set; }
    public DateTime EnteredAt { get; set; } = DateTime.Now;
    public int? EnteredById { get; set; }
}

public enum RenewalDecision
{
    [Display(Name = "Chưa quyết định")] None = 0,
    [Display(Name = "Gia hạn")] Renew = 1,
    [Display(Name = "Mời thầu lại")] Retender = 2,
    [Display(Name = "Không gia hạn (kết thúc)")] Expire = 3
}

// ===================================================================== B4. Tỷ giá
/// <summary>Tỷ giá quy đổi sang VND (1 đơn vị ngoại tệ = Rate đồng) theo ngày</summary>
public class ExchangeRate
{
    public int Id { get; set; }
    [Required, StringLength(10)][Display(Name = "Ngoại tệ")] public string Currency { get; set; } = "USD";
    [DataType(DataType.Date)][Display(Name = "Ngày")] public DateTime Date { get; set; } = DateTime.Today;
    [Column(TypeName = "decimal(18,4)")][Display(Name = "Tỷ giá (VND)")] public decimal Rate { get; set; }
    [StringLength(100)][Display(Name = "Nguồn")] public string? Source { get; set; }
}

// ===================================================================== B6. Webhook
public enum WebhookStatus { [Display(Name = "Chờ gửi")] Pending = 1, [Display(Name = "Đã gửi")] Sent = 2, [Display(Name = "Thất bại")] Failed = 3 }

public class WebhookSubscription
{
    public int Id { get; set; }
    [Required, StringLength(100)][Display(Name = "Tên")] public string Name { get; set; } = string.Empty;
    [Required, StringLength(500)][Display(Name = "URL nhận")] public string Url { get; set; } = string.Empty;
    /// <summary>Khóa ký HMAC-SHA256 (mã hóa bằng Data Protection)</summary>
    [StringLength(500)] public string SecretProtected { get; set; } = string.Empty;
    /// <summary>Loại chứng từ nhận sự kiện: "*" hoặc danh sách tên DocType cách nhau dấu phẩy</summary>
    [StringLength(300)][Display(Name = "Sự kiện")] public string Events { get; set; } = "*";
    public bool IsActive { get; set; } = true;
    public int ConsecutiveFailures { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class WebhookDelivery
{
    public long Id { get; set; }
    public int SubscriptionId { get; set; }
    public WebhookSubscription? Subscription { get; set; }
    public Guid EventId { get; set; } = Guid.NewGuid();
    [StringLength(40)] public string DocType { get; set; } = string.Empty;
    public int DocId { get; set; }
    [StringLength(120)] public string Action { get; set; } = string.Empty;
    public string Payload { get; set; } = "{}";
    public WebhookStatus Status { get; set; } = WebhookStatus.Pending;
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; } = DateTime.Now;
    public int? LastHttpStatus { get; set; }
    [StringLength(500)] public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SentAt { get; set; }
}
