using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

// ===================================================================== C1. Đấu giá ngược trực tuyến
public enum AuctionStatus
{
    [Display(Name = "Nháp")] Draft = 1,
    [Display(Name = "Đã mở phiên")] Open = 2,
    [Display(Name = "Đã kết thúc")] Closed = 3,
    [Display(Name = "Đã chọn NCC")] Awarded = 4,
    [Display(Name = "Đã hủy")] Cancelled = 5
}

/// <summary>Phiên đấu giá ngược: nhiều NCC được mời liên tục hạ giá chào trong khung giờ; phiên tự gia hạn khi có giá chào sát giờ đóng</summary>
public class Auction : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số phiên")] public string Number { get; set; } = string.Empty;
    [Required(ErrorMessage = "Nhập tiêu đề"), StringLength(200)][Display(Name = "Tiêu đề")] public string Title { get; set; } = string.Empty;
    [StringLength(3000)][Display(Name = "Phạm vi / yêu cầu")] public string? Description { get; set; }
    public int? PackageId { get; set; }
    public ProcurementPackage? Package { get; set; }
    public int BuyerId { get; set; }
    public AppUser? Buyer { get; set; }
    [Display(Name = "Trạng thái")] public AuctionStatus Status { get; set; } = AuctionStatus.Draft;
    [Display(Name = "Bắt đầu")] public DateTime StartAt { get; set; } = DateTime.Today.AddDays(1).AddHours(9);
    [Display(Name = "Kết thúc dự kiến")] public DateTime EndAt { get; set; } = DateTime.Today.AddDays(1).AddHours(10);
    /// <summary>Giá khởi điểm (trần): giá chào phải không vượt mức này; cũng là đường cơ sở tính tiết kiệm</summary>
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Giá khởi điểm (trần)")] public decimal StartPrice { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Bước giá tối thiểu")] public decimal MinDecrement { get; set; } = 1_000_000;
    [Range(0, 60)][Display(Name = "Gia hạn mỗi lần (phút)")] public int ExtendMinutes { get; set; } = 3;
    [Range(0, 60)][Display(Name = "Gia hạn khi có giá chào trong … phút cuối")] public int ExtendWindowMinutes { get; set; } = 3;
    [Range(0, 50)][Display(Name = "Số lần gia hạn tối đa")] public int MaxExtensions { get; set; } = 10;
    public int ExtensionsUsed { get; set; }
    [Display(Name = "Cho NCC thấy giá tốt nhất hiện tại")] public bool ShowBestPrice { get; set; } = true;
    public int? AwardedVendorId { get; set; }
    public Vendor? AwardedVendor { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal? AwardedAmount { get; set; }
    [StringLength(1000)] public string? AwardNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ICollection<AuctionInvitee> Invitees { get; set; } = new List<AuctionInvitee>();
    public ICollection<AuctionBid> Bids { get; set; } = new List<AuctionBid>();
}

public class AuctionInvitee
{
    public int Id { get; set; }
    public int AuctionId { get; set; }
    public Auction? Auction { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public DateTime? FirstSeenAt { get; set; }
}

public class AuctionBid
{
    public long Id { get; set; }
    public int AuctionId { get; set; }
    public Auction? Auction { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Amount { get; set; }
    public DateTime PlacedAt { get; set; } = DateTime.Now;
}

// ===================================================================== C2. RFI / RFP
public enum SourcingKind { [Display(Name = "RFI – khảo sát thông tin")] Rfi = 1, [Display(Name = "RFP – mời đề xuất")] Rfp = 2 }

public enum SourcingStatus
{
    [Display(Name = "Nháp")] Draft = 1,
    [Display(Name = "Đang nhận phản hồi")] Open = 2,
    [Display(Name = "Đã đóng – đang đánh giá")] Closed = 3,
    [Display(Name = "Đã chuyển RFQ")] Converted = 4,
    [Display(Name = "Hoàn tất")] Completed = 5,
    [Display(Name = "Đã hủy")] Cancelled = 6
}

/// <summary>Khảo sát thông tin (RFI) hoặc mời đề xuất (RFP) trước khi chào giá: bộ câu hỏi có trọng số, NCC trả lời qua cổng, chấm điểm và chọn danh sách rút gọn → RFQ</summary>
public class SourcingEvent : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số")] public string Number { get; set; } = string.Empty;
    [Display(Name = "Loại")] public SourcingKind Kind { get; set; } = SourcingKind.Rfi;
    [Required(ErrorMessage = "Nhập tiêu đề"), StringLength(200)][Display(Name = "Tiêu đề")] public string Title { get; set; } = string.Empty;
    [StringLength(3000)][Display(Name = "Bối cảnh / mục tiêu")] public string? Description { get; set; }
    public int? PackageId { get; set; }
    public ProcurementPackage? Package { get; set; }
    public int BuyerId { get; set; }
    public AppUser? Buyer { get; set; }
    [Display(Name = "Trạng thái")] public SourcingStatus Status { get; set; } = SourcingStatus.Draft;
    [DataType(DataType.Date)][Display(Name = "Hạn phản hồi")] public DateTime Deadline { get; set; } = DateTime.Today.AddDays(10);
    public DateTime? IssuedAt { get; set; }
    public int? RfqId { get; set; }
    public Rfq? Rfq { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ICollection<SourcingQuestion> Questions { get; set; } = new List<SourcingQuestion>();
    public ICollection<SourcingInvitee> Invitees { get; set; } = new List<SourcingInvitee>();
}

public class SourcingQuestion
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public SourcingEvent? Event { get; set; }
    [Required, StringLength(1000)] public string Text { get; set; } = string.Empty;
    /// <summary>Trọng số khi chấm điểm RFP (tổng các câu quy về 100)</summary>
    [Range(0, 100)] public int Weight { get; set; } = 10;
    public bool Required { get; set; } = true;
    public int SortOrder { get; set; }
}

public class SourcingInvitee
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public SourcingEvent? Event { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public bool Responded { get; set; }
    public DateTime? RespondedAt { get; set; }
    public bool Declined { get; set; }
    /// <summary>Giá đề xuất sơ bộ (RFP)</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal? ProposedPrice { get; set; }
    [Column(TypeName = "decimal(5,2)")] public decimal? TotalScore { get; set; }
    public bool Shortlisted { get; set; }
    [StringLength(1000)] public string? ReviewNote { get; set; }
    public ICollection<SourcingAnswer> Answers { get; set; } = new List<SourcingAnswer>();
}

public class SourcingAnswer
{
    public int Id { get; set; }
    public int InviteeId { get; set; }
    public SourcingInvitee? Invitee { get; set; }
    public int QuestionId { get; set; }
    public SourcingQuestion? Question { get; set; }
    [StringLength(4000)] public string? Text { get; set; }
    /// <summary>Điểm của người đánh giá, 0–10</summary>
    [Column(TypeName = "decimal(4,1)")] public decimal? Score { get; set; }
}

// ===================================================================== C3. Giám sát rủi ro NCC liên tục
public enum VendorFinancialStatus { [Display(Name = "NCC kê khai")] Declared = 1, [Display(Name = "Đã xác minh")] Verified = 2, [Display(Name = "Không chấp nhận")] Rejected = 3 }

/// <summary>Chỉ tiêu tài chính năm do NCC tự kê khai qua cổng, bộ phận mua hàng xác minh bằng báo cáo tài chính đính kèm</summary>
public class VendorFinancial
{
    public int Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Range(2000, 2100)][Display(Name = "Năm tài chính")] public int Year { get; set; } = DateTime.Today.Year - 1;
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Doanh thu")] public decimal Revenue { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Lợi nhuận sau thuế")] public decimal ProfitAfterTax { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tổng tài sản")] public decimal TotalAssets { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Vốn chủ sở hữu")] public decimal Equity { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tổng nợ phải trả")] public decimal TotalDebt { get; set; }
    public VendorFinancialStatus Status { get; set; } = VendorFinancialStatus.Declared;
    public int? DeclaredByUserId { get; set; }
    public DateTime DeclaredAt { get; set; } = DateTime.Now;
    public int? VerifiedById { get; set; }
    public AppUser? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}

public enum RiskLevel { [Display(Name = "Thấp")] Low = 1, [Display(Name = "Trung bình")] Medium = 2, [Display(Name = "Cao")] High = 3, [Display(Name = "Nghiêm trọng")] Critical = 4 }

/// <summary>Ảnh chụp điểm rủi ro của NCC tại một thời điểm (điểm càng cao càng rủi ro); Factors là JSON danh sách yếu tố</summary>
public class VendorRiskSnapshot
{
    public int Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public DateTime ComputedAt { get; set; } = DateTime.Now;
    [Column(TypeName = "decimal(5,1)")] public decimal Score { get; set; }
    public RiskLevel Level { get; set; }
    public string Factors { get; set; } = "[]";
}
