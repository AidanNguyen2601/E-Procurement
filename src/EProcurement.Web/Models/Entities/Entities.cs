using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

// =====================================================================
//  NGƯỜI DÙNG & PHÂN QUYỀN
// =====================================================================
public class AppUser
{
    public int Id { get; set; }

    [Required, StringLength(50)]
    [Display(Name = "Tên đăng nhập")]
    public string Username { get; set; } = string.Empty;

    [Required, StringLength(150)]
    [Display(Name = "Họ và tên")]
    public string FullName { get; set; } = string.Empty;

    [StringLength(150)]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [Required, StringLength(100)]
    [Display(Name = "Phòng ban")]
    public string Department { get; set; } = string.Empty;

    [Required, StringLength(20)]
    [Display(Name = "Vai trò")]
    public string Role { get; set; } = AppRoles.Requester;

    [Required, StringLength(500)]
    public string PasswordHash { get; set; } = string.Empty;

    [Display(Name = "Kích hoạt")]
    public bool IsActive { get; set; } = true;
    [Display(Name = "Cấp tập đoàn (xem hợp nhất mọi pháp nhân)")] public bool IsGroupLevel { get; set; }

    public DateTime? LastLoginAt { get; set; }
    /// <summary>Lần đặt / đổi mật khẩu gần nhất (null = chưa ghi nhận; tính hạn từ ngày tạo)</summary>
    public DateTime? PasswordChangedAt { get; set; }
    /// <summary>Bắt đổi mật khẩu ở lần truy cập tới (quản trị vừa đặt lại mật khẩu, hoặc bắt buộc thủ công)</summary>
    public bool MustChangePassword { get; set; }
    [Display(Name = "Nhận thông báo qua email")] public bool EmailNotifications { get; set; } = true;
    /// <summary>Tùy chọn giao diện riêng (JSON: vị trí menu, màu, font, cỡ chữ); null = theo mặc định hệ thống</summary>
    [StringLength(1000)] public string? UiPrefs { get; set; }
    public int FailedLogins { get; set; }
    [Display(Name = "Tạm khóa đến")] public DateTime? LockoutEnd { get; set; }
    /// <summary>Xác thực hai lớp (TOTP, RFC 6238): bí mật được mã hóa bằng Data Protection; mã khôi phục lưu dạng băm</summary>
    public bool TwoFactorEnabled { get; set; }
    [StringLength(400)] public string? TwoFactorSecret { get; set; }
    [StringLength(1000)] public string? TwoFactorRecovery { get; set; }
    /// <summary>Bước thời gian TOTP đã dùng gần nhất – chống dùng lại cùng một mã</summary>
    public long? TwoFactorLastStep { get; set; }
    public DateTime? TwoFactorEnabledAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Director = "Director";
    public const string Approver = "Approver";
    public const string Buyer = "Buyer";
    public const string Requester = "Requester";
    public const string Accountant = "Accountant";
    /// <summary>Nhận hóa đơn, đối chiếu, đề nghị và ghi nhận thanh toán</summary>
    public const string Finance = Admin + "," + Accountant;

    /// <summary>Bộ phận mua hàng (quản lý NCC, RFQ, PO, nhận hàng)</summary>
    public const string Purchasing = Admin + "," + Buyer;
    /// <summary>Người duyệt chứng từ</summary>
    public const string Approvers = Admin + "," + Director + "," + Approver;

    public static readonly string[] All = { Admin, Director, Approver, Buyer, Accountant, Requester };

    public static string DisplayName(string role) => EProcurement.Web.Infrastructure.I18n.T(role switch
    {
        Admin => "Quản trị hệ thống",
        Director => "Ban Giám đốc",
        Approver => "Trưởng bộ phận",
        Buyer => "Nhân viên mua hàng",
        Accountant => "Kế toán",
        _ => "Người đề nghị"
    });
}

// =====================================================================
//  DANH MỤC
// =====================================================================
/// <summary>Nhóm hàng hóa / dịch vụ</summary>
public class Category
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Nhập mã nhóm"), StringLength(20)]
    [Display(Name = "Mã nhóm")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nhập tên nhóm"), StringLength(150)]
    [Display(Name = "Tên nhóm")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Nhóm cấp trên (phân cấp hàng hóa dịch vụ); null = nhóm gốc</summary>
    [Display(Name = "Nhóm cấp trên")] public int? ParentId { get; set; }
    public Category? Parent { get; set; }
    /// <summary>Người mua phụ trách nhóm hàng: đề nghị đã duyệt tự giao cho người này (nhóm con kế thừa nhóm cha)</summary>
    [Display(Name = "Người mua phụ trách")] public int? DefaultBuyerId { get; set; }
    public AppUser? DefaultBuyer { get; set; }
    public ICollection<Category> Children { get; set; } = new List<Category>();
    [Display(Name = "Thứ tự")] public int SortOrder { get; set; }
    [StringLength(500)][Display(Name = "Mô tả")] public string? Description { get; set; }
    [Display(Name = "Đang sử dụng")] public bool IsActive { get; set; } = true;
}

/// <summary>Hàng hóa / vật tư / dịch vụ</summary>
public class Item : IVersioned
{
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }

    [Required(ErrorMessage = "Nhập mã hàng"), StringLength(30)]
    [Display(Name = "Mã hàng")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nhập tên hàng"), StringLength(200)]
    [Display(Name = "Tên hàng hóa / dịch vụ")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Chọn nhóm hàng")]
    [Display(Name = "Nhóm hàng")]
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }

    [Required, StringLength(30)]
    [Display(Name = "Đơn vị tính")]
    public string Unit { get; set; } = "Cái";

    /// <summary>Quy đổi sang đơn vị tính gốc, mỗi dòng ĐƠN VỊ=HỆ SỐ (ví dụ Thùng=24): dùng khi so giá / cộng số lượng giữa các chứng từ khác đơn vị</summary>
    [StringLength(500)][Display(Name = "Quy đổi đơn vị tính")]
    public string? UnitConversions { get; set; }

    [Column(TypeName = "decimal(18,0)")]
    [Range(0, 100_000_000_000)]
    [Display(Name = "Giá tham khảo")]
    public decimal ReferencePrice { get; set; }

    [StringLength(1000)]
    [Display(Name = "Quy cách / thông số")]
    public string? Specification { get; set; }

    [StringLength(100)][Display(Name = "Xuất xứ")] public string? Origin { get; set; }
    [StringLength(100)][Display(Name = "Thương hiệu")] public string? Brand { get; set; }

    /// <summary>Mã vạch trên bao bì (EAN / UPC / QR…): quét bằng ứng dụng điện thoại khi nhận hàng. Mỗi mã chỉ thuộc một mặt hàng.</summary>
    [StringLength(50)][Display(Name = "Mã vạch")] public string? Barcode { get; set; }

    [Display(Name = "Bắt buộc kiểm tra chất lượng khi nhận hàng")]
    public bool InspectOnReceipt { get; set; }

    [Display(Name = "Đang sử dụng")]
    public bool IsActive { get; set; } = true;
}

/// <summary>Nhà cung cấp</summary>
public class Vendor : IVersioned
{
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }

    [Required(ErrorMessage = "Nhập mã NCC"), StringLength(20)]
    [Display(Name = "Mã NCC")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nhập tên NCC"), StringLength(200)]
    [Display(Name = "Tên nhà cung cấp")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nhập mã số thuế"), StringLength(20)]
    [Display(Name = "Mã số thuế")]
    public string TaxCode { get; set; } = string.Empty;
    [Display(Name = "Diện thuế khi thanh toán")] public TaxProfile TaxProfile { get; set; }
    [Column(TypeName = "decimal(5,2)")][Range(0, 20)][Display(Name = "Chiết khấu thanh toán sớm (%)")] public decimal EarlyDiscountPercent { get; set; }
    [Range(0, 365)][Display(Name = "Hưởng chiết khấu nếu trả trong (ngày)")] public int EarlyDiscountDays { get; set; }
    [Display(Name = "Loại hoạt động (nhà thầu nước ngoài)")] public SupplyKind? SupplyKind { get; set; }

    [StringLength(300)]
    [Display(Name = "Địa chỉ")]
    public string? Address { get; set; }

    [StringLength(20)]
    [Display(Name = "Điện thoại")]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessage = "Email không hợp lệ"), StringLength(150)]
    [Display(Name = "Email")]
    public string? Email { get; set; }
    /// <summary>Ngôn ngữ thư gửi NCC: null = tiếng Việt, "en" = tiếng Anh</summary>
    [StringLength(2)]
    [Display(Name = "Ngôn ngữ email")]
    public string? MailLanguage { get; set; }

    [StringLength(150)]
    [Display(Name = "Người liên hệ")]
    public string? ContactPerson { get; set; }

    [StringLength(20)]
    [Display(Name = "SĐT người liên hệ")]
    public string? ContactPhone { get; set; }

    [StringLength(30)]
    [Display(Name = "Số tài khoản")]
    public string? BankAccount { get; set; }

    [StringLength(100)]
    [Display(Name = "Ngân hàng")]
    public string? BankName { get; set; }

    /// <summary>Lần cuối tài khoản ngân hàng được đổi qua quy trình xác minh (dùng để tạm giữ chi sau khi đổi)</summary>
    public DateTime? BankChangedAt { get; set; }

    [StringLength(200)]
    [Display(Name = "Điều khoản thanh toán")]
    public string? PaymentTerms { get; set; }

    [StringLength(200)][Display(Name = "Lĩnh vực kinh doanh")] public string? BusinessSector { get; set; }

    [Display(Name = "Trạng thái")]
    public VendorStatus Status { get; set; } = VendorStatus.Pending;

    [Column(TypeName = "decimal(3,2)")]
    [Display(Name = "Điểm đánh giá")]
    public decimal Rating { get; set; }

    [StringLength(1000)]
    [Display(Name = "Ghi chú")]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public ICollection<VendorCategory> Categories { get; set; } = new List<VendorCategory>();
}

/// <summary>Nhóm hàng mà NCC cung cấp (n-n)</summary>
public class VendorCategory
{
    public int Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
}

// =====================================================================
//  ĐỀ NGHỊ MUA HÀNG (PR)
// =====================================================================
public class PurchaseRequest : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }

    [Required, StringLength(30)]
    [Display(Name = "Số PR")]
    public string Number { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nhập nội dung đề nghị"), StringLength(200)]
    [Display(Name = "Nội dung đề nghị")]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "Người đề nghị")]
    public int RequesterId { get; set; }
    public AppUser? Requester { get; set; }

    [Required, StringLength(100)]
    [Display(Name = "Phòng ban")]
    public string Department { get; set; } = string.Empty;

    [DataType(DataType.Date)]
    [Display(Name = "Ngày đề nghị")]
    public DateTime RequestDate { get; set; } = DateTime.Today;

    [DataType(DataType.Date)]
    [Display(Name = "Ngày cần hàng")]
    public DateTime NeededDate { get; set; } = DateTime.Today.AddDays(14);

    [Display(Name = "Mức độ")]
    public PrPriority Priority { get; set; } = PrPriority.Normal;

    [StringLength(1000)]
    [Display(Name = "Mục đích sử dụng")]
    public string? Purpose { get; set; }

    [Display(Name = "Trạng thái")]
    public PrStatus Status { get; set; } = PrStatus.Draft;

    [Column(TypeName = "decimal(18,0)")]
    [Display(Name = "Tổng dự toán")]
    public decimal EstimatedTotal { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SubmittedAt { get; set; }
    /// <summary>Thời điểm được duyệt xong (tự ghi khi chuyển sang Đã duyệt) – dùng tính thời gian chu kỳ mua sắm</summary>
    public DateTime? ApprovedAt { get; set; }
    /// <summary>Thời điểm duyệt được điền gần đúng từ nhật ký (đề nghị duyệt trước khi hệ thống ghi mốc này)</summary>
    public bool ApprovedAtEstimated { get; set; }
    /// <summary>Người mua phụ trách xử lý đề nghị đã duyệt</summary>
    [Display(Name = "Người mua phụ trách")] public int? AssignedBuyerId { get; set; }
    public AppUser? AssignedBuyer { get; set; }
    public DateTime? AssignedAt { get; set; }

    [Display(Name = "Hình thức lựa chọn NCC")]
    public ProcurementMethod? Method { get; set; }

    [StringLength(1000)]
    [Display(Name = "Lý do chọn hình thức")]
    public string? MethodReason { get; set; }

    /// <summary>Đặt hàng theo hợp đồng khung (chọn từ catalog hợp đồng)</summary>
    [Display(Name = "Hợp đồng khung")] public int? ContractId { get; set; }
    public Contract? Contract { get; set; }

    /// <summary>Gói mua sắm chứa đề nghị này (hình thức lựa chọn NCC xác định ở gói)</summary>
    [Display(Name = "Gói mua sắm")] public int? PackageId { get; set; }
    public ProcurementPackage? Package { get; set; }

    public ICollection<PurchaseRequestLine> Lines { get; set; } = new List<PurchaseRequestLine>();

    public void Recalculate()
    {
        foreach (var l in Lines) l.Amount = Math.Round(l.Quantity * l.EstimatedPrice, 0);
        EstimatedTotal = Lines.Sum(l => l.Amount);
    }
}

public class PurchaseRequestLine
{
    public int Id { get; set; }
    public int PurchaseRequestId { get; set; }
    public PurchaseRequest? PurchaseRequest { get; set; }
    public int? ItemId { get; set; }
    public Item? Item { get; set; }
    [Required, StringLength(300)] public string Description { get; set; } = string.Empty;
    [StringLength(30)] public string? Unit { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; } = 1;
    [Column(TypeName = "decimal(18,0)")] public decimal EstimatedPrice { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Amount { get; set; }
    public int SortOrder { get; set; }
}

// =====================================================================
//  YÊU CẦU BÁO GIÁ (RFQ) & BÁO GIÁ NCC
// =====================================================================
public class Rfq : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }

    [Required, StringLength(30)]
    [Display(Name = "Số RFQ")]
    public string Number { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nhập tiêu đề"), StringLength(200)]
    [Display(Name = "Tiêu đề")]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "Từ đề nghị")]
    public int? PurchaseRequestId { get; set; }
    public PurchaseRequest? PurchaseRequest { get; set; }
    [Display(Name = "Gói mua sắm")] public int? PackageId { get; set; }
    public ProcurementPackage? Package { get; set; }

    [Display(Name = "Người phụ trách")]
    public int BuyerId { get; set; }
    public AppUser? Buyer { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "Ngày phát hành")]
    public DateTime IssueDate { get; set; } = DateTime.Today;

    [DataType(DataType.Date)]
    [Display(Name = "Hạn nộp báo giá")]
    public DateTime Deadline { get; set; } = DateTime.Today.AddDays(7);

    [Display(Name = "Trạng thái")]
    public RfqStatus Status { get; set; } = RfqStatus.Draft;

    [StringLength(2000)]
    [Display(Name = "Yêu cầu / điều kiện")]
    public string? Requirements { get; set; }

    [Display(Name = "NCC trúng")]
    public int? AwardedVendorId { get; set; }
    public Vendor? AwardedVendor { get; set; }

    [StringLength(1000)]
    [Display(Name = "Lý do chọn")]
    public string? AwardReason { get; set; }

    // ----- Đánh giá -----
    [Display(Name = "Phương pháp đánh giá")]
    public EvaluationMethod EvaluationMethod { get; set; } = EvaluationMethod.LowestPrice;
    [Range(0, 100)][Display(Name = "Trọng số giá (%)")] public int PriceWeight { get; set; } = 70;
    [Range(0, 100)][Display(Name = "Trọng số kỹ thuật (%)")] public int TechnicalWeight { get; set; } = 20;
    [Range(0, 100)][Display(Name = "Trọng số tiến độ (%)")] public int DeliveryWeight { get; set; } = 10;

    /// <summary>Thời điểm mở báo giá. Trước khi mở, giá chào được niêm phong (không xem / so sánh được)</summary>
    [Display(Name = "Mở báo giá lúc")] public DateTime? OpenedAt { get; set; }

    /// <summary>NCC được đề xuất trúng, đang chờ duyệt kết quả</summary>
    [Display(Name = "NCC đề xuất")] public int? ProposedVendorId { get; set; }
    public Vendor? ProposedVendor { get; set; }
    /// <summary>Lý do kết quả phải trình duyệt (không chọn hạng 1, thiếu báo giá hợp lệ…)</summary>
    [StringLength(1000)][Display(Name = "Lý do trình duyệt")] public string? ResultApprovalReason { get; set; }

    // ----- Chia kết quả cho nhiều NCC -----
    /// <summary>Thư mời nêu trước: kết quả có thể chia theo mặt hàng, NCC được chào một phần</summary>
    [Display(Name = "Cho phép chia kết quả cho nhiều nhà cung cấp")] public bool AllowSplitAward { get; set; }
    /// <summary>Xếp hạng theo giá đánh giá (giá + chi phí kèm − lợi ích trả chậm + quy đổi bảo hành thiếu) thay cho giá chào</summary>
    [Display(Name = "Xếp hạng theo giá đánh giá (tổng chi phí)")] public bool UseEvaluatedPrice { get; set; }
    [Range(0, 120)][Display(Name = "Bảo hành yêu cầu (tháng)")] public int? RequiredWarrantyMonths { get; set; }
    /// <summary>Chi phí vốn năm (%) dùng quy đổi lợi ích trả chậm – chép từ thiết lập lúc lập RFQ</summary>
    [Column(TypeName = "decimal(5,2)")][Range(0, 100)][Display(Name = "Chi phí vốn năm (%)")] public decimal CostOfFundsPercent { get; set; }
    /// <summary>Mỗi tháng bảo hành thiếu so với yêu cầu cộng thêm bao nhiêu % giá chào</summary>
    [Column(TypeName = "decimal(5,2)")][Range(0, 20)][Display(Name = "Quy đổi mỗi tháng bảo hành thiếu (% giá)")] public decimal WarrantyPenaltyPercent { get; set; }
    /// <summary>Báo giá phải còn hiệu lực ít nhất số ngày này sau hạn nộp</summary>
    [Range(0, 365)][Display(Name = "Hiệu lực báo giá tối thiểu (ngày sau hạn nộp)")] public int? MinValidityDays { get; set; }
    /// <summary>Chào giá cuối (BAFO) sau khi mở báo giá: hạn nộp (null = chưa mời), thời điểm mở giá chào cuối</summary>
    [Display(Name = "Hạn chào giá cuối")] public DateTime? BafoDeadline { get; set; }
    public DateTime? BafoOpenedAt { get; set; }
    [StringLength(1000)][Display(Name = "Nội dung mời chào giá cuối")] public string? BafoNote { get; set; }
    /// <summary>Kết quả (đề xuất hoặc đã duyệt) chia cho nhiều NCC theo <see cref="Awards"/>; ProposedVendorId / AwardedVendorId khi đó là NCC nhận phần lớn nhất</summary>
    public bool IsSplitAward { get; set; }
    public ICollection<RfqAward> Awards { get; set; } = new List<RfqAward>();
    /// <summary>Lần chuyển phần còn lại sau khi đã có kết quả (0 = kết quả ban đầu)</summary>
    public int Round { get; set; }
    /// <summary>Phần không giao qua RFQ này nữa: đã chuyển sang RFQ bổ sung hoặc không mua</summary>
    public ICollection<RfqRemainder> Remainders { get; set; } = new List<RfqRemainder>();
    /// <summary>Đổi mỗi khi phần còn lại thay đổi, để các thao tác cùng lúc gặp xung đột phiên bản thay vì xử lý trùng</summary>
    public DateTime? RemainderChangedAt { get; set; }
    /// <summary>RFQ gốc, khi RFQ này mời bổ sung phần chưa có NCC</summary>
    [Display(Name = "Bổ sung cho RFQ")] public int? ParentRfqId { get; set; }
    public Rfq? ParentRfq { get; set; }

    /// <summary>Đã có kết quả được duyệt (kể cả khi đang chờ duyệt chuyển phần còn lại)</summary>
    [NotMapped] public bool HasResult => Status == RfqStatus.Awarded || (Status == RfqStatus.PendingApproval && Round > 0);
    /// <summary>Các phần đang xét: đề xuất khi chờ duyệt, ngược lại là phần đang có hiệu lực</summary>
    [NotMapped] public IEnumerable<RfqAward> ShownAwards => Awards.Where(a => a.State == (Status == RfqStatus.PendingApproval ? RfqAwardState.Proposed : RfqAwardState.Active));
    private IEnumerable<RfqAward> WonAwards => Awards.Where(a => a.State == RfqAwardState.Active);

    /// <summary>NCC này có trúng không (cần nạp Awards)</summary>
    public bool WonBy(int vendorId) => HasResult && (IsSplitAward ? WonAwards.Any(a => a.VendorId == vendorId) : AwardedVendorId == vendorId);
    /// <summary>NCC này có trong đề xuất hoặc kết quả không (cần nạp Awards)</summary>
    public bool Picked(int vendorId) => IsSplitAward ? ShownAwards.Any(a => a.VendorId == vendorId) : AwardedVendorId == vendorId || ProposedVendorId == vendorId;
    private static string? NamesOf(IEnumerable<RfqAward> parts) =>
        string.Join(", ", parts.GroupBy(a => a.VendorId).OrderByDescending(g => g.Sum(a => a.Amount)).Select(g => g.First().Vendor?.Name)) is { Length: > 0 } s ? s : null;
    /// <summary>Tên các NCC trúng / được đề xuất, phần lớn nhất trước (cần nạp Awards.Vendor). Mọi đơn đã hủy: null</summary>
    [NotMapped] public string? PickedNames => IsSplitAward ? NamesOf(ShownAwards) : AwardedVendor?.Name ?? ProposedVendor?.Name;
    /// <summary>Tên các NCC đang giữ phần trúng</summary>
    [NotMapped] public string? WonNames => IsSplitAward ? NamesOf(WonAwards) : AwardedVendor?.Name;
    /// <summary>Giá trị trúng / đề xuất trước VAT (cần nạp Vendors, Awards)</summary>
    [NotMapped] public decimal? PickedSubTotal => IsSplitAward ? ShownAwards.Sum(a => a.Amount) : PickedQuote?.TotalAmount;
    /// <summary>Giá trị đang trúng trước VAT</summary>
    [NotMapped] public decimal WonSubTotal => IsSplitAward ? WonAwards.Sum(a => a.Amount) : PickedQuote?.TotalAmount ?? 0;
    /// <summary>Giá trị trúng / đề xuất sau VAT</summary>
    [NotMapped] public decimal? PickedTotal => IsSplitAward
        ? ShownAwards.GroupBy(a => (a.VendorId, a.Round)).Sum(g => { var s = g.Sum(a => a.Amount); return s + Math.Round(s * (Vendors.FirstOrDefault(v => v.VendorId == g.Key.VendorId)?.VatPercent ?? 0) / 100m, 0); })
        : PickedQuote?.GrandTotal;
    private RfqVendor? PickedQuote => Vendors.FirstOrDefault(v => v.VendorId == (AwardedVendorId ?? ProposedVendorId));

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public ICollection<RfqLine> Lines { get; set; } = new List<RfqLine>();
    public ICollection<RfqVendor> Vendors { get; set; } = new List<RfqVendor>();
}

public enum RfqAwardState
{
    [Display(Name = "Đã duyệt")] Active = 1,
    [Display(Name = "Đề xuất")] Proposed = 2,
    [Display(Name = "Đơn đã hủy")] Voided = 3
}

/// <summary>Phần của RFQ không còn chờ NCC: chuyển sang RFQ mời bổ sung, hoặc không mua nữa (FollowUpRfqId null)</summary>
public class RfqRemainder
{
    public int Id { get; set; }
    public int RfqId { get; set; }
    public Rfq? Rfq { get; set; }
    public int RfqLineId { get; set; }
    public RfqLine? RfqLine { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; }
    public int? FollowUpRfqId { get; set; }
    public Rfq? FollowUpRfq { get; set; }
    [StringLength(500)] public string? Reason { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Phần của một mặt hàng giao cho một NCC khi kết quả RFQ được chia</summary>
public class RfqAward
{
    public RfqAwardState State { get; set; } = RfqAwardState.Active;
    /// <summary>Thuộc lần chọn nào (0 = kết quả ban đầu, 1+ = chuyển phần còn lại)</summary>
    public int Round { get; set; }
    /// <summary>Đơn hàng sinh ra từ phần này</summary>
    public int? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int Id { get; set; }
    public int RfqId { get; set; }
    public Rfq? Rfq { get; set; }
    public int RfqLineId { get; set; }
    public RfqLine? RfqLine { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal UnitPrice { get; set; }
    [NotMapped] public decimal Amount => Math.Round(Quantity * UnitPrice, 0);
}

public class RfqLine
{
    public int Id { get; set; }
    public int RfqId { get; set; }
    public Rfq? Rfq { get; set; }
    public int? ItemId { get; set; }
    public Item? Item { get; set; }
    [Required, StringLength(300)] public string Description { get; set; } = string.Empty;
    [StringLength(30)] public string? Unit { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; } = 1;
    public int SortOrder { get; set; }
}

/// <summary>NCC được mời tham gia RFQ + thông tin báo giá chung</summary>
public class RfqVendor
{
    public int Id { get; set; }
    public int RfqId { get; set; }
    public Rfq? Rfq { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }

    [Display(Name = "Đã báo giá")] public bool Responded { get; set; }
    [Display(Name = "Ngày báo giá")] public DateTime? RespondedAt { get; set; }
    [Range(0, 365)][Display(Name = "Thời gian giao (ngày)")] public int? LeadTimeDays { get; set; }
    [StringLength(200)][Display(Name = "Điều khoản thanh toán")] public string? PaymentTerms { get; set; }
    [StringLength(200)][Display(Name = "Bảo hành")] public string? Warranty { get; set; }
    [Column(TypeName = "decimal(5,2)")][Display(Name = "VAT (%)")] public decimal VatPercent { get; set; } = 10;
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tổng trước thuế")] public decimal TotalAmount { get; set; }
    [StringLength(1000)][Display(Name = "Ghi chú")] public string? Note { get; set; }

    // ----- Đánh giá kỹ thuật (sau khi mở báo giá) -----
    /// <summary>null = chưa đánh giá; false = loại, không xét giá</summary>
    [Display(Name = "Đạt kỹ thuật")] public bool? TechnicalPass { get; set; }
    [Range(0, 100)][Display(Name = "Điểm kỹ thuật")] public int? TechnicalScore { get; set; }
    [StringLength(500)][Display(Name = "Nhận xét kỹ thuật")] public string? TechnicalNote { get; set; }

    /// <summary>NCC chỉ nhận khi được giao trọn gói: không xét khi chia kết quả</summary>
    [Display(Name = "Chỉ nhận trọn gói (không nhận giao từng phần)")] public bool FullAwardOnly { get; set; }
    [Range(0, 365)][Display(Name = "Được trả chậm (ngày)")] public int? PaymentDays { get; set; }
    [Range(0, 120)][Display(Name = "Bảo hành (tháng)")] public int? WarrantyMonths { get; set; }
    /// <summary>Chi phí kèm theo NCC tính riêng (vận chuyển, lắp đặt, đào tạo…), trước VAT</summary>
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Chi phí kèm theo (trước VAT)")] public decimal ExtraCosts { get; set; }
    [StringLength(300)][Display(Name = "Diễn giải chi phí kèm theo")] public string? ExtraCostNote { get; set; }
    [DataType(DataType.Date)][Display(Name = "Báo giá có hiệu lực đến")] public DateTime? ValidUntil { get; set; }
    /// <summary>Được mời chào giá cuối; tổng giá lần đầu giữ lại để so sánh</summary>
    public bool BafoInvited { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal? OriginalTotalAmount { get; set; }
    public bool BafoResponded { get; set; }
    public DateTime? BafoAt { get; set; }
    /// <summary>Người mua đề nghị NCC gia hạn hiệu lực báo giá (chờ NCC trả lời trên cổng)</summary>
    public DateTime? ExtensionRequestedAt { get; set; }
    [DataType(DataType.Date)] public DateTime? ExtensionRequestedUntil { get; set; }
    [StringLength(300)] public string? ExtensionNote { get; set; }

    [NotMapped] public decimal GrandTotal => Math.Round(TotalAmount * (1 + VatPercent / 100m), 0);

    public ICollection<VendorQuoteLine> QuoteLines { get; set; } = new List<VendorQuoteLine>();
}

public class VendorQuoteLine
{
    public int Id { get; set; }
    public int RfqVendorId { get; set; }
    public RfqVendor? RfqVendor { get; set; }
    public int RfqLineId { get; set; }
    public RfqLine? RfqLine { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal UnitPrice { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Amount { get; set; }
    [StringLength(300)] public string? Note { get; set; }
    /// <summary>Đơn giá chào lần đầu khi NCC được mời chào giá cuối (null = không chào lại)</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal? OriginalUnitPrice { get; set; }
    /// <summary>Giá khi giao ít hơn số lượng của RFQ; trống = đơn giá không đổi theo số lượng</summary>
    public ICollection<VendorQuoteTier> Tiers { get; set; } = new List<VendorQuoteTier>();
}

/// <summary>Đơn giá áp dụng từ một số lượng. Mức nhỏ nhất là số lượng tối thiểu NCC nhận giao.</summary>
public class VendorQuoteTier
{
    public int Id { get; set; }
    public int VendorQuoteLineId { get; set; }
    public VendorQuoteLine? VendorQuoteLine { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal MinQuantity { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal UnitPrice { get; set; }
}

// =====================================================================
//  ĐƠN MUA HÀNG (PO)
// =====================================================================
public class PurchaseOrder : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }

    [Required, StringLength(30)]
    [Display(Name = "Số PO")]
    public string Number { get; set; } = string.Empty;

    [Required(ErrorMessage = "Chọn nhà cung cấp")]
    [Display(Name = "Nhà cung cấp")]
    public int? VendorId { get; set; }
    public Vendor? Vendor { get; set; }

    [Display(Name = "Từ RFQ")] public int? RfqId { get; set; }
    public Rfq? Rfq { get; set; }
    [Display(Name = "Từ đề nghị")] public int? PurchaseRequestId { get; set; }
    public PurchaseRequest? PurchaseRequest { get; set; }
    [Display(Name = "Gói mua sắm")] public int? PackageId { get; set; }
    public ProcurementPackage? Package { get; set; }

    [Display(Name = "Người lập")] public int BuyerId { get; set; }
    public AppUser? Buyer { get; set; }

    [Display(Name = "Hình thức")] public ProcurementMethod? Method { get; set; }
    /// <summary>Mua sắm trực tiếp: PO gốc (đã nhận đủ) làm căn cứ giá và khối lượng</summary>
    [Display(Name = "PO tham chiếu")] public int? ReferencePoId { get; set; }
    public PurchaseOrder? ReferencePo { get; set; }
    /// <summary>Mua sắm trực tiếp: lý do khi đơn giá cao hơn PO tham chiếu (bắt buộc Giám đốc duyệt)</summary>
    [StringLength(1000)][Display(Name = "Lý do vượt giá tham chiếu")] public string? PriceDeviationReason { get; set; }
    /// <summary>Lý do đặt mua vượt giá trần bảng giá tiêu chuẩn (bắt buộc Giám đốc duyệt)</summary>
    [StringLength(1000)][Display(Name = "Lý do vượt giá trần tiêu chuẩn")] public string? StandardPriceReason { get; set; }
    [StringLength(100)][Display(Name = "Loại đơn hàng")] public string? OrderType { get; set; }
    /// <summary>Chỉ định thầu: tờ trình đã được Giám đốc duyệt</summary>
    [Display(Name = "Tờ trình chỉ định")] public int? DirectAwardId { get; set; }
    public DirectAward? DirectAward { get; set; }
    /// <summary>Đấu thầu: PO đặt hàng theo hợp đồng đã ký</summary>
    [Display(Name = "Hợp đồng")] public int? ContractId { get; set; }
    public Contract? Contract { get; set; }

    [DataType(DataType.Date)][Display(Name = "Ngày đặt hàng")] public DateTime OrderDate { get; set; } = DateTime.Today;
    [DataType(DataType.Date)][Display(Name = "Ngày giao hàng")] public DateTime DeliveryDate { get; set; } = DateTime.Today.AddDays(7);
    [StringLength(300)][Display(Name = "Địa điểm giao hàng")] public string? DeliveryAddress { get; set; }
    /// <summary>Kho sẽ nhận hàng (mặc định cho phiếu nhận, hàng đang về của kho); null = chưa chỉ định</summary>
    [Display(Name = "Kho nhận")] public int? WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    [StringLength(200)][Display(Name = "Điều khoản thanh toán")] public string? PaymentTerms { get; set; }

    [Column(TypeName = "decimal(5,2)")][Range(0, 100)][Display(Name = "VAT (%)")] public decimal VatPercent { get; set; } = 10;
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Cộng tiền hàng")] public decimal SubTotal { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Thuế GTGT")] public decimal VatAmount { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tổng giá trị")] public decimal Total { get; set; }

    [Display(Name = "Trạng thái")] public PoStatus Status { get; set; } = PoStatus.Draft;
    [StringLength(2000)][Display(Name = "Ghi chú / điều khoản khác")] public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? IssuedAt { get; set; }

    /// <summary>Lần điều chỉnh gần nhất đã áp dụng sau khi gửi NCC (0 = chưa điều chỉnh)</summary>
    [Display(Name = "Lần điều chỉnh")] public int Revision { get; set; }
    public DateTime? RevisedAt { get; set; }
    /// <summary>Đóng đơn khi NCC giao thiếu (số đặt đã hạ về số đã nhận)</summary>
    public DateTime? ClosedShortAt { get; set; }
    /// <summary>Đơn vừa điều chỉnh, NCC chưa xác nhận lại</summary>
    [NotMapped] public bool NeedsReconfirm => Revision > 0 && ClosedShortAt == null && Status is (PoStatus.Issued or PoStatus.PartiallyReceived) && VendorConfirmedAt == null && VendorRejectedAt == null;

    // ----- Phản hồi của NCC trên cổng -----
    [Display(Name = "NCC xác nhận lúc")] public DateTime? VendorConfirmedAt { get; set; }
    [DataType(DataType.Date)][Display(Name = "NCC cam kết giao")] public DateTime? VendorPromisedDate { get; set; }
    [Display(Name = "NCC từ chối lúc")] public DateTime? VendorRejectedAt { get; set; }
    [StringLength(1000)][Display(Name = "Phản hồi của NCC")] public string? VendorResponse { get; set; }

    public ICollection<PurchaseOrderLine> Lines { get; set; } = new List<PurchaseOrderLine>();

    [NotMapped] public bool IsLate => Status is PoStatus.Issued or PoStatus.PartiallyReceived && DeliveryDate < DateTime.Today;

    public void Recalculate()
    {
        foreach (var l in Lines) l.Amount = Math.Round(l.Quantity * l.UnitPrice, 0);
        SubTotal = Lines.Sum(l => l.Amount);
        VatAmount = Math.Round(SubTotal * VatPercent / 100m, 0);
        Total = SubTotal + VatAmount;
    }
}

public class PurchaseOrderLine
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int? ItemId { get; set; }
    public Item? Item { get; set; }
    [Required, StringLength(300)] public string Description { get; set; } = string.Empty;
    [StringLength(30)] public string? Unit { get; set; }
    [Column(TypeName = "decimal(18,3)")] public decimal Quantity { get; set; } = 1;
    [Column(TypeName = "decimal(18,0)")] public decimal UnitPrice { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Amount { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal ReceivedQuantity { get; set; }
    public int SortOrder { get; set; }

    [NotMapped] public decimal RemainingQuantity => Math.Max(0, Quantity - ReceivedQuantity);
}

// =====================================================================
//  CHỈ ĐỊNH THẦU
// =====================================================================
/// <summary>Tờ trình chỉ định thầu: chọn 1 NCC không qua cạnh tranh, có căn cứ + thương thảo giá, luôn cần Giám đốc duyệt</summary>
public class DirectAward : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số tờ trình")] public string Number { get; set; } = string.Empty;
    [Required(ErrorMessage = "Nhập tiêu đề"), StringLength(200)][Display(Name = "Tiêu đề")] public string Title { get; set; } = string.Empty;

    [Display(Name = "Từ đề nghị")] public int PurchaseRequestId { get; set; }
    public PurchaseRequest? PurchaseRequest { get; set; }
    [Display(Name = "Gói mua sắm")] public int? PackageId { get; set; }
    public ProcurementPackage? Package { get; set; }
    [Display(Name = "Nhà cung cấp được chỉ định")] public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Display(Name = "Người lập")] public int BuyerId { get; set; }
    public AppUser? Buyer { get; set; }

    [Display(Name = "Căn cứ chỉ định")] public DirectAwardReason Reason { get; set; } = DirectAwardReason.SoleSource;
    [Required(ErrorMessage = "Thuyết minh lý do chỉ định"), StringLength(2000)][Display(Name = "Thuyết minh")] public string Justification { get; set; } = string.Empty;
    [Display(Name = "Trạng thái")] public DirectAwardStatus Status { get; set; } = DirectAwardStatus.Draft;

    // ----- Thương thảo -----
    [DataType(DataType.Date)][Display(Name = "Ngày thương thảo")] public DateTime? NegotiationDate { get; set; }
    [StringLength(2000)][Display(Name = "Nội dung thương thảo")] public string? NegotiationNote { get; set; }
    [Range(0, 365)][Display(Name = "Thời gian giao (ngày)")] public int? LeadTimeDays { get; set; }
    [StringLength(200)][Display(Name = "Điều khoản thanh toán")] public string? PaymentTerms { get; set; }
    [StringLength(200)][Display(Name = "Bảo hành")] public string? Warranty { get; set; }
    [Column(TypeName = "decimal(5,2)")][Range(0, 100)][Display(Name = "VAT (%)")] public decimal VatPercent { get; set; } = 10;
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Giá NCC chào (trước VAT)")] public decimal ProposedTotal { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Giá sau thương thảo (trước VAT)")] public decimal NegotiatedTotal { get; set; }

    /// <summary>Cảnh báo nghi chia nhỏ gói để né hạn mức (ghi lại lúc trình duyệt)</summary>
    [StringLength(1000)][Display(Name = "Cảnh báo chia nhỏ gói")] public string? SplitWarning { get; set; }

    // ----- Yêu cầu báo giá gửi NCC được chỉ định qua cổng NCC -----
    [Display(Name = "Gửi yêu cầu báo giá lúc")] public DateTime? QuoteRequestedAt { get; set; }
    [Display(Name = "Hạn nộp báo giá")] public DateTime? QuoteDeadline { get; set; }
    [StringLength(2000)][Display(Name = "Yêu cầu đối với báo giá")] public string? QuoteRequirements { get; set; }
    [Display(Name = "Mở báo giá lúc")] public DateTime? QuoteOpenedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public ICollection<DirectAwardLine> Lines { get; set; } = new List<DirectAwardLine>();

    [NotMapped] public decimal NegotiatedGrandTotal => Math.Round(NegotiatedTotal * (1 + VatPercent / 100m), 0);
    [NotMapped] public decimal SavingPercent => ProposedTotal == 0 ? 0 : Math.Round((ProposedTotal - NegotiatedTotal) * 100 / ProposedTotal, 1);

    public void Recalculate()
    {
        ProposedTotal = Lines.Sum(l => Math.Round(l.Quantity * l.ProposedPrice, 0));
        NegotiatedTotal = Lines.Sum(l => Math.Round(l.Quantity * l.NegotiatedPrice, 0));
    }
}

public class DirectAwardLine
{
    public int Id { get; set; }
    public int DirectAwardId { get; set; }
    public DirectAward? DirectAward { get; set; }
    public int? ItemId { get; set; }
    public Item? Item { get; set; }
    [Required, StringLength(300)] public string Description { get; set; } = string.Empty;
    [StringLength(30)] public string? Unit { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; } = 1;
    /// <summary>Đơn giá dự toán trên PR</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal EstimatedPrice { get; set; }
    /// <summary>Đơn giá NCC chào ban đầu</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal ProposedPrice { get; set; }
    /// <summary>Đơn giá sau thương thảo (≤ giá chào)</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal NegotiatedPrice { get; set; }
    public int SortOrder { get; set; }
}

// =====================================================================
//  FILE ĐÍNH KÈM (dùng chung cho mọi chứng từ)
// =====================================================================
public class Attachment
{
    public int Id { get; set; }
    public DocType DocumentType { get; set; }
    public int DocumentId { get; set; }
    [Required, StringLength(260)] public string FileName { get; set; } = string.Empty;
    [Required, StringLength(100)] public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
    [StringLength(300)] public string? Note { get; set; }
    /// <summary>Gói thầu: file thuộc HSMT, nhà thầu tải được trên cổng NCC. HSDT mở niêm phong không bao giờ công khai.</summary>
    public bool IsPublic { get; set; }
    public int UploadedById { get; set; }
    public AppUser? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

// =====================================================================
//  NHẬN HÀNG (GRN) & ĐÁNH GIÁ NCC
// =====================================================================
public class GoodsReceipt : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số phiếu nhận")] public string Number { get; set; } = string.Empty;
    [Display(Name = "Đơn mua hàng")] public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày nhận")] public DateTime ReceiptDate { get; set; } = DateTime.Today;
    [StringLength(50)][Display(Name = "Số phiếu giao hàng NCC")] public string? DeliveryNoteNo { get; set; }
    [Display(Name = "Người nhận")] public int ReceivedById { get; set; }
    public AppUser? ReceivedBy { get; set; }
    [StringLength(1000)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    /// <summary>Kho nhập hàng; null = kho mặc định</summary>
    [Display(Name = "Kho nhập")] public int? WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    /// <summary>Phiếu nhập sai đã hủy: vẫn lưu, không tính vào bất kỳ số liệu nào (bộ lọc chung)</summary>
    public DateTime? CancelledAt { get; set; }
    public int? CancelledById { get; set; }
    public AppUser? CancelledBy { get; set; }
    [StringLength(500)][Display(Name = "Lý do hủy")] public string? CancelReason { get; set; }
    public ICollection<GoodsReceiptLine> Lines { get; set; } = new List<GoodsReceiptLine>();
}

public class GoodsReceiptLine
{
    public int Id { get; set; }
    public int GoodsReceiptId { get; set; }
    public GoodsReceipt? GoodsReceipt { get; set; }
    public int PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine? PurchaseOrderLine { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal QuantityAccepted { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal QuantityRejected { get; set; }
    [StringLength(300)] public string? Note { get; set; }
    /// <summary>Truy xuất lô: số lô, hạn dùng, số serial (mỗi dòng một số) và thời hạn bảo hành tính từ ngày nhận</summary>
    [StringLength(50)] public string? LotNo { get; set; }
    public DateTime? ExpiryDate { get; set; }
    [StringLength(2000)] public string? SerialNumbers { get; set; }
    public int? WarrantyMonths { get; set; }
    /// <summary>Đơn giá nhập kho (đơn giá PO lúc nhận, trước VAT) – giữ cố định để điều chỉnh giá đơn hàng về sau không đổi giá vốn đã ghi</summary>
    [Column(TypeName = "decimal(18,2)")] public decimal? UnitCost { get; set; }
}

public class VendorEvaluation : IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public int? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int EvaluatorId { get; set; }
    public AppUser? Evaluator { get; set; }
    [Range(1, 5)][Display(Name = "Chất lượng")] public int Quality { get; set; } = 4;
    [Range(1, 5)][Display(Name = "Tiến độ giao hàng")] public int Delivery { get; set; } = 4;
    [Range(1, 5)][Display(Name = "Giá cả")] public int Price { get; set; } = 4;
    [Range(1, 5)][Display(Name = "Dịch vụ hỗ trợ")] public int Service { get; set; } = 4;
    [StringLength(1000)][Display(Name = "Nhận xét")] public string? Comment { get; set; }
    /// <summary>Đánh giá định kỳ (không gắn PO): kỳ đánh giá, vd "2026-Q4"</summary>
    [StringLength(20)][Display(Name = "Kỳ đánh giá")] public string? Period { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    [NotMapped] public decimal Average => (Quality + Delivery + Price + Service) / 4m;
}

/// <summary>Nhật ký phê duyệt / thao tác trên chứng từ</summary>
public class ApprovalHistory
{
    public int Id { get; set; }
    public DocType DocumentType { get; set; }
    public int DocumentId { get; set; }
    [Required, StringLength(100)] public string Action { get; set; } = string.Empty;
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    [StringLength(1000)] public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

// =====================================================================
//  BÁO CÁO ĐỘNG – thiết kế đã lưu
// =====================================================================
public class ReportDefinition
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Đặt tên báo cáo"), StringLength(150)][Display(Name = "Tên báo cáo")] public string Name { get; set; } = string.Empty;
    [StringLength(500)][Display(Name = "Mô tả")] public string? Description { get; set; }
    [Required, StringLength(50)] public string Dataset { get; set; } = string.Empty;
    /// <summary>Thiết kế dạng JSON (ReportDesign)</summary>
    [Required] public string DesignJson { get; set; } = "{}";
    [Display(Name = "Chia sẻ cho mọi người")] public bool IsShared { get; set; }
    public int OwnerId { get; set; }
    public AppUser? Owner { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

// =====================================================================
//  DANH MỤC DÙNG CHUNG
// =====================================================================
public class CatalogEntry
{
    public int Id { get; set; }
    [Display(Name = "Danh mục")] public CatalogType Type { get; set; }
    [StringLength(30)][Display(Name = "Mã")] public string? Code { get; set; }
    [Required(ErrorMessage = "Nhập tên / giá trị"), StringLength(300)][Display(Name = "Tên / giá trị")] public string Name { get; set; } = string.Empty;
    [StringLength(500)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    [Display(Name = "Thứ tự")] public int SortOrder { get; set; }
    [Display(Name = "Đang sử dụng")] public bool IsActive { get; set; } = true;
}

// =====================================================================
//  THÔNG BÁO
// =====================================================================
public class Notification
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public NotificationKind Kind { get; set; } = NotificationKind.Info;
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    [StringLength(1000)] public string? Message { get; set; }
    [StringLength(300)] public string? Url { get; set; }
    public DocType? DocumentType { get; set; }
    public int? DocumentId { get; set; }
    /// <summary>Khóa chống trùng: cùng người + cùng khóa chỉ tạo một lần</summary>
    [StringLength(150)] public string? Key { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? ReadAt { get; set; }
    public DateTime? EmailedAt { get; set; }
    public DateTime? PushedAt { get; set; }
}

// =====================================================================
//  NGÂN SÁCH MUA SẮM
// =====================================================================
/// <summary>Ngân sách năm của một phòng ban (cho một nhóm hàng, hoặc mọi nhóm hàng khi CategoryId = null). Giá trị trước VAT.</summary>
public class Budget : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Range(2000, 2100)][Display(Name = "Năm")] public int Year { get; set; } = DateTime.Today.Year;
    [Required(ErrorMessage = "Chọn phòng ban"), StringLength(100)][Display(Name = "Phòng ban")] public string Department { get; set; } = string.Empty;
    [Display(Name = "Nhóm hàng")] public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    [Column(TypeName = "decimal(18,0)")][Range(0, 1_000_000_000_000)][Display(Name = "Ngân sách (trước VAT)")] public decimal Amount { get; set; }
    [StringLength(500)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

// =====================================================================
//  MA TRẬN PHÊ DUYỆT & ỦY QUYỀN
// =====================================================================
/// <summary>Hạn mức duyệt; Department = null là mức mặc định toàn công ty (ghi đè cấu hình appsettings)</summary>
public class ApprovalLimit
{
    public int Id { get; set; }
    /// <summary>0 = hạn mức mặc định của tập đoàn; khác 0 = ghi đè riêng của pháp nhân</summary>
    public int CompanyId { get; set; }
    [Display(Name = "Loại hạn mức")] public ApprovalLimitType Type { get; set; }
    [StringLength(100)][Display(Name = "Phòng ban")] public string? Department { get; set; }
    [Column(TypeName = "decimal(18,0)")][Range(0, 1_000_000_000_000)][Display(Name = "Hạn mức (đ)")] public decimal Amount { get; set; }
    [StringLength(500)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>Ủy quyền phê duyệt tạm thời: người nhận có thêm vai trò duyệt của người ủy quyền trong khoảng thời gian</summary>
public class ApprovalDelegation
{
    public int Id { get; set; }
    [Display(Name = "Người ủy quyền")] public int FromUserId { get; set; }
    public AppUser? FromUser { get; set; }
    [Display(Name = "Người nhận ủy quyền")] public int ToUserId { get; set; }
    public AppUser? ToUser { get; set; }
    [DataType(DataType.Date)][Display(Name = "Từ ngày")] public DateTime StartDate { get; set; } = DateTime.Today;
    [DataType(DataType.Date)][Display(Name = "Đến ngày")] public DateTime EndDate { get; set; } = DateTime.Today.AddDays(7);
    [Required(ErrorMessage = "Nhập lý do"), StringLength(500)][Display(Name = "Lý do")] public string Reason { get; set; } = string.Empty;
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? RevokedAt { get; set; }
    [NotMapped] public bool IsActive => RevokedAt == null && StartDate.Date <= DateTime.Today && EndDate.Date >= DateTime.Today;
}

// =====================================================================
//  CỔNG NHÀ CUNG CẤP
// =====================================================================
/// <summary>Tài khoản đăng nhập cổng NCC (tách biệt tài khoản nội bộ)</summary>
public class VendorUser
{
    public int Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Required, StringLength(150), EmailAddress][Display(Name = "Email đăng nhập")] public string Email { get; set; } = string.Empty;
    [Required, StringLength(150)][Display(Name = "Họ và tên")] public string FullName { get; set; } = string.Empty;
    [StringLength(20)][Display(Name = "Điện thoại")] public string? Phone { get; set; }
    [StringLength(100)][Display(Name = "Chức vụ")] public string? Position { get; set; }
    [Required, StringLength(500)] public string PasswordHash { get; set; } = string.Empty;
    /// <summary>Tài khoản đăng ký vào NCC đã có trên hệ thống phải được mua hàng xác nhận</summary>
    [Display(Name = "Đã được xác nhận")] public bool IsApproved { get; set; }
    [Display(Name = "Kích hoạt")] public bool IsActive { get; set; } = true;
    public int FailedLogins { get; set; }
    public DateTime? LockoutEnd { get; set; }
    public DateTime? LastLoginAt { get; set; }
    /// <summary>Lần đặt / đổi mật khẩu gần nhất (null = chưa ghi nhận; tính hạn từ ngày tạo)</summary>
    public DateTime? PasswordChangedAt { get; set; }
    /// <summary>Bắt đổi mật khẩu ở lần truy cập tới (quản trị vừa đặt lại mật khẩu, hoặc bắt buộc thủ công)</summary>
    public bool MustChangePassword { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Hồ sơ pháp lý / năng lực NCC tự tải lên, mua hàng xác minh; cảnh báo khi hết hạn</summary>
public class VendorDocument
{
    public int Id { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Display(Name = "Loại hồ sơ")] public VendorDocumentType Type { get; set; }
    [StringLength(100)][Display(Name = "Số hiệu")] public string? Number { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày cấp")] public DateTime? IssueDate { get; set; }
    [DataType(DataType.Date)][Display(Name = "Hiệu lực đến")] public DateTime? ExpiryDate { get; set; }
    [Required, StringLength(260)] public string FileName { get; set; } = string.Empty;
    [Required, StringLength(100)] public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
    [Display(Name = "Trạng thái")] public VendorDocumentStatus Status { get; set; } = VendorDocumentStatus.Pending;
    [StringLength(500)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public int? UploadedByVendorUserId { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
    public int? VerifiedById { get; set; }
    public AppUser? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
}

/// <summary>
/// Báo giá / HSDT nộp online: nội dung được mã hóa (niêm phong) đến thời điểm mở; lưu mã băm SHA-256 làm bằng chứng
/// thời điểm và nội dung nộp. Mỗi lần nộp lại tạo bản mới, chỉ bản cuối cùng trước hạn có hiệu lực.
/// </summary>
public class VendorSubmission
{
    public int Id { get; set; }
    public SubmissionKind Kind { get; set; }
    public int? RfqVendorId { get; set; }
    public RfqVendor? RfqVendor { get; set; }
    public int? TenderBidderId { get; set; }
    public TenderBidder? TenderBidder { get; set; }
    /// <summary>Báo giá cho tờ trình chỉ định thầu</summary>
    public int? DirectAwardId { get; set; }
    public DirectAward? DirectAward { get; set; }
    public int VendorUserId { get; set; }
    public VendorUser? VendorUser { get; set; }
    public int Revision { get; set; } = 1;
    public DateTime SubmittedAt { get; set; } = DateTime.Now;
    /// <summary>Nội dung niêm phong (Data Protection)</summary>
    [Required] public string SealedPayload { get; set; } = string.Empty;
    [Required, StringLength(64)] public string Sha256 { get; set; } = string.Empty;
    [StringLength(260)] public string? FileName { get; set; }
    public long FileSize { get; set; }
    public bool IsLatest { get; set; } = true;
    public bool IsWithdrawn { get; set; }
    public DateTime? UnsealedAt { get; set; }
}

/// <summary>Thông báo giao hàng của NCC cho một PO</summary>
public class PoShipment
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày xuất hàng")] public DateTime ShipDate { get; set; } = DateTime.Today;
    [DataType(DataType.Date)][Display(Name = "Dự kiến giao")] public DateTime ExpectedDate { get; set; } = DateTime.Today.AddDays(1);
    [StringLength(100)][Display(Name = "Số phiếu xuất / vận đơn")] public string? Reference { get; set; }
    [StringLength(1000)][Display(Name = "Nội dung / ghi chú")] public string? Note { get; set; }
    public int VendorUserId { get; set; }
    public VendorUser? VendorUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

// =====================================================================
//  HÓA ĐƠN – ĐỐI CHIẾU 3 BÊN – THANH TOÁN
// =====================================================================
public class Invoice : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    /// <summary>Đợt xuất bút toán kế toán đã đưa chứng từ này đi (null = chưa xuất)</summary>
    public int? AccountingBatchId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số chứng từ")] public string Number { get; set; } = string.Empty;
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    [Display(Name = "Đơn mua hàng")] public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    [Required(ErrorMessage = "Nhập số hóa đơn"), StringLength(30)][Display(Name = "Số hóa đơn")] public string InvoiceNo { get; set; } = string.Empty;
    [StringLength(20)][Display(Name = "Ký hiệu")] public string? Series { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày hóa đơn")] public DateTime InvoiceDate { get; set; } = DateTime.Today;
    [DataType(DataType.Date)][Display(Name = "Hạn thanh toán")] public DateTime DueDate { get; set; } = DateTime.Today.AddDays(30);
    /// <summary>Điều khoản chiết khấu riêng của hóa đơn (ghi đè mặc định của NCC); null = theo NCC</summary>
    [Column(TypeName = "decimal(5,2)")] public decimal? EarlyDiscountPercent { get; set; }
    public int? EarlyDiscountDays { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tiền hàng")] public decimal SubTotal { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Thuế GTGT")] public decimal VatAmount { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tổng thanh toán")] public decimal Total { get; set; }
    [Display(Name = "Trạng thái")] public InvoiceStatus Status { get; set; } = InvoiceStatus.Received;
    [StringLength(2000)][Display(Name = "Kết quả đối chiếu")] public string? MatchNote { get; set; }
    [StringLength(1000)][Display(Name = "Lý do chấp nhận / từ chối")] public string? DecisionNote { get; set; }
    [Display(Name = "NCC gửi qua cổng")] public bool FromPortal { get; set; }
    /// <summary>Kết quả kiểm chữ ký số người bán khi tệp đính kèm là XML (EInvSignStatus); null = không có tệp XML</summary>
    [StringLength(20)] public string? SignatureStatus { get; set; }
    [StringLength(500)] public string? SignatureNote { get; set; }
    /// <summary>Hóa đơn điều chỉnh tăng do đổi giá sau khi đã có hóa đơn: các dòng có số lượng 0, chỉ mang số tiền chênh lệch</summary>
    [Display(Name = "Hóa đơn điều chỉnh tăng")] public bool IsPriceAdjustment { get; set; }
    [StringLength(260)] public string? FileName { get; set; }
    [StringLength(100)] public string? ContentType { get; set; }
    /// <summary>File hóa đơn đính kèm: nằm cùng bảng Invoices nhưng chỉ nạp khi Include(Attachment) – danh sách hóa đơn không kéo theo file</summary>
    public InvoiceFile? Attachment { get; set; }
    public int? CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public int? VendorUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ICollection<InvoiceLine> Lines { get; set; } = new List<InvoiceLine>();
}

public class InvoiceLine
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    public int PurchaseOrderLineId { get; set; }
    public PurchaseOrderLine? PurchaseOrderLine { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal UnitPrice { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal Amount { get; set; }
}

/// <summary>Đề nghị thanh toán / phiếu chi (gồm VAT): tạm ứng, theo hóa đơn, theo đợt hợp đồng</summary>
public class Payment : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    /// <summary>Đợt xuất bút toán kế toán đã đưa chứng từ này đi (null = chưa xuất)</summary>
    public int? AccountingBatchId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Required, StringLength(30)][Display(Name = "Số đề nghị")] public string Number { get; set; } = string.Empty;
    [Display(Name = "Loại")] public PaymentType Type { get; set; }
    public int VendorId { get; set; }
    public Vendor? Vendor { get; set; }
    public int? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    public int? ContractId { get; set; }
    public Contract? Contract { get; set; }
    public int? MilestoneId { get; set; }
    public ContractMilestone? Milestone { get; set; }
    public int? AcceptanceId { get; set; }
    public BoqAcceptance? Acceptance { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Số tiền đề nghị")] public decimal Amount { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Phạt chậm giao")] public decimal PenaltyAmount { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Khấu trừ tạm ứng")] public decimal AdvanceDeduction { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Giữ lại bảo hành")] public decimal RetentionAmount { get; set; }
    public int? SettlementId { get; set; }
    public ContractSettlement? Settlement { get; set; }
    public int? PriceAdjustmentId { get; set; }
    public ContractPriceAdjustment? PriceAdjustment { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Trừ hóa đơn ghi có")] public decimal CreditDeduction { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Thuế GTGT nhà thầu khấu trừ")] public decimal FctVatAmount { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Thuế TNDN nhà thầu khấu trừ")] public decimal FctCitAmount { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Thuế TNCN khấu trừ")] public decimal PitAmount { get; set; }
    [StringLength(300)] public string? WithholdingNote { get; set; }
    /// <summary>Chiết khấu thanh toán sớm đã hưởng (đã trừ vào số thực chi); phải chi trước hạn hưởng</summary>
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Chiết khấu thanh toán sớm")] public decimal EarlyDiscountAmount { get; set; }
    [DataType(DataType.Date)] public DateTime? EarlyDiscountDeadline { get; set; }
    public decimal WithholdingTotal => FctVatAmount + FctCitAmount + PitAmount;
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Thực chi")] public decimal NetAmount { get; set; }
    [StringLength(1000)][Display(Name = "Diễn giải")] public string? Note { get; set; }
    [Display(Name = "Trạng thái")] public PaymentStatus Status { get; set; } = PaymentStatus.Requested;
    public int RequestedById { get; set; }
    public AppUser? RequestedBy { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.Now;
    public int? ApprovedById { get; set; }
    public AppUser? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? PaidById { get; set; }
    public AppUser? PaidBy { get; set; }
    [DataType(DataType.Date)][Display(Name = "Ngày chi")] public DateTime? PaidAt { get; set; }
    [StringLength(100)][Display(Name = "Số chứng từ chi / UNC")] public string? PaymentRef { get; set; }
    [StringLength(1000)] public string? RejectReason { get; set; }
}

// =====================================================================
//  HỢP ĐỒNG NÂNG CAO
// =====================================================================
/// <summary>Phụ lục hợp đồng: điều chỉnh giá trị / gia hạn – có hiệu lực khi Giám đốc duyệt</summary>
public class ContractAmendment : IVersioned
{
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    public int ContractId { get; set; }
    public Contract? Contract { get; set; }
    [Required, StringLength(30)][Display(Name = "Số phụ lục")] public string Number { get; set; } = string.Empty;
    [Required(ErrorMessage = "Nhập nội dung"), StringLength(2000)][Display(Name = "Nội dung điều chỉnh")] public string Description { get; set; } = string.Empty;
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Tăng / giảm giá trị (trước VAT)")] public decimal ValueChange { get; set; }
    [DataType(DataType.Date)][Display(Name = "Gia hạn đến")] public DateTime? NewEndDate { get; set; }
    [Display(Name = "Trạng thái")] public AmendmentStatus Status { get; set; } = AmendmentStatus.Pending;
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int? DecidedById { get; set; }
    public AppUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(1000)] public string? DecisionNote { get; set; }
    /// <summary>Điều chỉnh khối lượng BOQ kèm theo (nếu có)</summary>
    public ICollection<ContractAmendmentLine> Lines { get; set; } = new List<ContractAmendmentLine>();
}

/// <summary>Một điều chỉnh khối lượng trong phụ lục: sửa khối lượng dòng hiện có hoặc thêm dòng phát sinh (ContractLineId = null)</summary>
public class ContractAmendmentLine
{
    public int Id { get; set; }
    public int AmendmentId { get; set; }
    public ContractAmendment? Amendment { get; set; }
    public int? ContractLineId { get; set; }
    public ContractLine? ContractLine { get; set; }
    [Required, StringLength(300)] public string Description { get; set; } = string.Empty;
    [StringLength(30)] public string? Unit { get; set; }
    [StringLength(30)] public string? BoqCode { get; set; }
    [StringLength(500)] public string? BoqPath { get; set; }
    [Column(TypeName = "decimal(18,3)")] public decimal OldQuantity { get; set; }
    [Column(TypeName = "decimal(18,3)")] public decimal NewQuantity { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal UnitPrice { get; set; }
    /// <summary>Giá trị tăng / giảm (trước VAT) của dòng này</summary>
    public decimal Delta => Math.Round((NewQuantity - OldQuantity) * UnitPrice, 0, MidpointRounding.AwayFromZero);
}

/// <summary>Lịch thanh toán của hợp đồng (tạm ứng, các đợt)</summary>
public class ContractMilestone
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public Contract? Contract { get; set; }
    [Required, StringLength(200)][Display(Name = "Đợt")] public string Name { get; set; } = string.Empty;
    [Display(Name = "Loại")] public PaymentType Type { get; set; } = PaymentType.Milestone;
    [Column(TypeName = "decimal(5,2)")][Range(0, 100)][Display(Name = "% giá trị HĐ")] public decimal Percent { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Số tiền (gồm VAT)")] public decimal Amount { get; set; }
    [DataType(DataType.Date)][Display(Name = "Dự kiến")] public DateTime? DueDate { get; set; }
    [StringLength(500)][Display(Name = "Điều kiện thanh toán")] public string? Condition { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Bảo lãnh hợp đồng ngoài bảo lãnh thực hiện chính (tạm ứng, bảo hành…)</summary>
public class ContractGuarantee
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public Contract? Contract { get; set; }
    [Display(Name = "Loại bảo lãnh")] public GuaranteeType Type { get; set; }
    [Column(TypeName = "decimal(18,0)")][Display(Name = "Giá trị")] public decimal Amount { get; set; }
    [StringLength(100)][Display(Name = "Số bảo lãnh")] public string? Reference { get; set; }
    [StringLength(100)][Display(Name = "Ngân hàng phát hành")] public string? Bank { get; set; }
    [DataType(DataType.Date)][Display(Name = "Hiệu lực đến")] public DateTime ExpiryDate { get; set; }
    [Display(Name = "Đã giải tỏa")] public DateTime? ReleasedAt { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}

// =====================================================================
//  TÍCH HỢP – API KEY
// =====================================================================
public class ApiClient
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Nhập tên hệ thống"), StringLength(100)][Display(Name = "Hệ thống tích hợp")] public string Name { get; set; } = string.Empty;
    /// <summary>SHA-256 của key (không lưu key gốc)</summary>
    [Required, StringLength(64)] public string KeyHash { get; set; } = string.Empty;
    [Required, StringLength(12)] public string KeyPrefix { get; set; } = string.Empty;
    [Required, StringLength(200)][Display(Name = "Phạm vi")] public string Scopes { get; set; } = "read";
    public bool IsActive { get; set; } = true;
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastUsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

// =====================================================================
//  KẾ HOẠCH MUA SẮM NĂM
// =====================================================================
/// <summary>Kế hoạch mua sắm năm của một phòng ban – được Giám đốc duyệt, mua hàng gom thành gói</summary>
public class ProcurementPlan : IVersioned, IEntityScoped
{
    /// <summary>Pháp nhân sở hữu chứng từ (holding nhiều pháp nhân)</summary>
    public int CompanyId { get; set; }
    public int Id { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }
    [Range(2000, 2100)][Display(Name = "Năm")] public int Year { get; set; }
    [Required, StringLength(100)][Display(Name = "Phòng ban")] public string Department { get; set; } = string.Empty;
    [Display(Name = "Trạng thái")] public PlanStatus Status { get; set; } = PlanStatus.Draft;
    [StringLength(1000)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? SubmittedAt { get; set; }
    public int? ApprovedById { get; set; }
    public AppUser? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    [StringLength(1000)] public string? DecisionNote { get; set; }
    public ICollection<ProcurementPlanLine> Lines { get; set; } = new List<ProcurementPlanLine>();
    [NotMapped] public decimal Total => Lines.Sum(l => l.Quantity * l.EstimatedPrice);
}

public class ProcurementPlanLine
{
    public int Id { get; set; }
    public int PlanId { get; set; }
    public ProcurementPlan? Plan { get; set; }
    public int? ItemId { get; set; }
    public Item? Item { get; set; }
    [Required, StringLength(300)] public string Description { get; set; } = string.Empty;
    [StringLength(30)] public string? Unit { get; set; }
    [Column(TypeName = "decimal(18,2)")] public decimal Quantity { get; set; }
    [Column(TypeName = "decimal(18,0)")] public decimal EstimatedPrice { get; set; }
    [Range(1, 4)][Display(Name = "Quý cần hàng")] public int Quarter { get; set; } = 1;
    [StringLength(300)] public string? Note { get; set; }
    /// <summary>Đã được gom vào đề nghị mua hàng</summary>
    public int? PurchaseRequestId { get; set; }
    public PurchaseRequest? PurchaseRequest { get; set; }
}

// =====================================================================
//  KÝ XÁC NHẬN PHÊ DUYỆT (chữ ký điện tử nội bộ)
// =====================================================================
/// <summary>
/// Chữ ký phê duyệt: người duyệt xác thực lại bằng mật khẩu; lưu mã băm nội dung chứng từ tại thời điểm ký và
/// giá trị chữ ký được bảo vệ bằng khóa của hệ thống → phát hiện chữ ký giả mạo và nội dung bị sửa sau khi ký.
/// </summary>
public class DocumentSignature
{
    public int Id { get; set; }
    public DocType DocumentType { get; set; }
    public int DocumentId { get; set; }
    [Required, StringLength(200)] public string Action { get; set; } = string.Empty;
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public DateTime SignedAt { get; set; } = DateTime.Now;
    [Required, StringLength(64)] public string ContentHash { get; set; } = string.Empty;
    [Required] public string SignatureValue { get; set; } = string.Empty;
    [StringLength(50)] public string Method { get; set; } = "Mật khẩu";
    [StringLength(50)] public string? IpAddress { get; set; }
    [StringLength(300)] public string? UserAgent { get; set; }
}

/// <summary>Phần dữ liệu file của hóa đơn (chung bảng Invoices – table splitting), tách ra để các truy vấn danh sách không phải đọc file lớn</summary>
public class InvoiceFile
{
    public int Id { get; set; }
    public byte[]? FileData { get; set; }
}
