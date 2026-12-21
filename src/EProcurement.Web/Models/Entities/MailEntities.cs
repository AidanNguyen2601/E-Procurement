using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

public enum VendorMailKind
{
    [Display(Name = "Mời báo giá")] RfqInvitation = 1,
    [Display(Name = "Nhắc hạn báo giá")] RfqReminder = 2,
    [Display(Name = "Gia hạn nộp báo giá")] RfqExtended = 3,
    [Display(Name = "Thu hồi RFQ")] RfqRecalled = 4,
    [Display(Name = "Hủy RFQ")] RfqCancelled = 5,
    [Display(Name = "Kết quả chào giá")] RfqResult = 6,
    [Display(Name = "Đơn hàng mới")] OrderIssued = 7,
    [Display(Name = "Điều chỉnh đơn hàng")] OrderChanged = 8,
    [Display(Name = "Hủy đơn hàng")] OrderCancelled = 9,
    [Display(Name = "Yêu cầu báo giá chỉ định")] QuoteRequest = 10,
    [Display(Name = "Mời chào giá cuối")] BafoInvitation = 11,
    [Display(Name = "Đề nghị gia hạn báo giá")] QuoteExtensionRequest = 12
}

public enum MailStatus
{
    [Display(Name = "Chờ gửi")] Pending = 1,
    [Display(Name = "Đã gửi")] Sent = 2,
    [Display(Name = "Lỗi")] Failed = 3,
    [Display(Name = "Không gửi")] Skipped = 4
}

/// <summary>Email gửi nhà cung cấp: hàng đợi và nhật ký (mỗi người nhận một dòng)</summary>
public class VendorEmail : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Required, StringLength(150)] public string ToEmail { get; set; } = string.Empty;
    [StringLength(150)] public string? ToName { get; set; }
    public VendorMailKind Kind { get; set; }
    [Required, StringLength(250)] public string Subject { get; set; } = string.Empty;
    /// <summary>Nội dung HTML đã dựng sẵn (mọi giá trị đã mã hóa HTML)</summary>
    [Required] public string Body { get; set; } = string.Empty;
    public DocType? DocumentType { get; set; }
    public int? DocumentId { get; set; }
    /// <summary>Khóa chống trùng cho thư tự động (nhắc hạn): cùng khóa + cùng người nhận chỉ một thư</summary>
    [StringLength(150)] public string? Key { get; set; }
    public MailStatus Status { get; set; } = MailStatus.Pending;
    public int Attempts { get; set; }
    [StringLength(500)] public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SentAt { get; set; }
    public int? CreatedById { get; set; }
}

public enum ReportFrequency
{
    [Display(Name = "Hằng ngày")] Daily = 1,
    [Display(Name = "Hằng tuần")] Weekly = 2,
    [Display(Name = "Hằng tháng")] Monthly = 3
}

/// <summary>Kỳ số liệu của báo cáo gửi định kỳ (tính từ ngày gửi)</summary>
public enum ReportPeriod
{
    [Display(Name = "7 ngày gần nhất")] Last7Days = 1,
    [Display(Name = "30 ngày gần nhất")] Last30Days = 2,
    [Display(Name = "Tuần trước (thứ Hai – Chủ nhật)")] PreviousWeek = 3,
    [Display(Name = "Tháng trước")] PreviousMonth = 4,
    [Display(Name = "Từ đầu tháng đến nay")] MonthToDate = 5,
    [Display(Name = "Từ đầu năm đến nay")] YearToDate = 6
}

/// <summary>Đăng ký nhận báo cáo qua email theo lịch. Chạy với quyền và pháp nhân của người đăng ký.</summary>
public class ReportSubscription
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    /// <summary>Pháp nhân của báo cáo; 0 = tất cả pháp nhân (chỉ người cấp tập đoàn)</summary>
    public int CompanyId { get; set; }
    [Required, StringLength(40)] public string ReportKey { get; set; } = string.Empty;
    public ReportFrequency Frequency { get; set; } = ReportFrequency.Weekly;
    /// <summary>Hằng tuần: 0 = Chủ nhật … 6 = Thứ Bảy</summary>
    public int DayOfWeek { get; set; } = 1;
    /// <summary>Hằng tháng: 1–28</summary>
    public int DayOfMonth { get; set; } = 1;
    public int Hour { get; set; } = 7;
    public ReportPeriod Period { get; set; } = ReportPeriod.PreviousWeek;
    [StringLength(150)] public string? Department { get; set; }
    public bool AttachExcel { get; set; } = true;
    /// <summary>Ngôn ngữ thư: null = tiếng Việt, "en" = tiếng Anh</summary>
    [StringLength(2)] public string? Language { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastSentAt { get; set; }
    [StringLength(500)] public string? LastError { get; set; }
    public int FailedRuns { get; set; }
}
