using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

/// <summary>Loại chứng từ được thêm trường tùy biến</summary>
public enum CustomFieldTarget
{
    [Display(Name = "Gói mua sắm")] Package = 1,
    [Display(Name = "Đề nghị mua hàng")] PurchaseRequest = 2,
    [Display(Name = "Gói thầu")] Tender = 3,
    [Display(Name = "Hợp đồng")] Contract = 4,
    [Display(Name = "Nhà cung cấp")] Vendor = 5
}

public enum CustomFieldType
{
    [Display(Name = "Văn bản ngắn")] Text = 1,
    [Display(Name = "Văn bản dài")] LongText = 2,
    [Display(Name = "Số")] Number = 3,
    [Display(Name = "Ngày")] Date = 4,
    [Display(Name = "Chọn một trong danh sách")] Select = 5,
    [Display(Name = "Có / không")] Checkbox = 6
}

/// <summary>Trường thông tin do quản trị thêm vào form của một loại chứng từ (không cần sửa mã). Giá trị lưu ở <see cref="CustomFieldValue"/>.</summary>
public class CustomField
{
    public int Id { get; set; }
    [Display(Name = "Áp dụng cho")] public CustomFieldTarget Target { get; set; }
    [Required(ErrorMessage = "Nhập tên trường"), StringLength(100)][Display(Name = "Tên trường")] public string Label { get; set; } = string.Empty;
    [StringLength(300)][Display(Name = "Hướng dẫn nhập")] public string? HelpText { get; set; }
    [Display(Name = "Kiểu dữ liệu")] public CustomFieldType Type { get; set; } = CustomFieldType.Text;
    /// <summary>Kiểu "Chọn một": mỗi dòng một lựa chọn</summary>
    [StringLength(2000)][Display(Name = "Các lựa chọn (mỗi dòng một giá trị)")] public string? Options { get; set; }
    [Display(Name = "Bắt buộc nhập")] public bool IsRequired { get; set; }
    [Display(Name = "Đang dùng")] public bool IsActive { get; set; } = true;
    /// <summary>Hiện thành cột trong danh sách (lọc, xuất Excel theo bảng đang hiện)</summary>
    [Display(Name = "Hiện trong danh sách")] public bool ShowInList { get; set; }
    /// <summary>Độ rộng trên form theo lưới 12 cột: 3, 4, 6, 12</summary>
    [Display(Name = "Độ rộng trên form")] public int Width { get; set; } = 4;
    /// <summary>Nhóm trên form (tiêu đề nhóm); rỗng = nhóm chung "Thông tin bổ sung"</summary>
    [StringLength(100)][Display(Name = "Nhóm trên form")] public string? Section { get; set; }
    public int SortOrder { get; set; }
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public static readonly int[] Widths = { 3, 4, 6, 12 };
    public int Col => Widths.Contains(Width) ? Width : (Type == CustomFieldType.LongText ? 12 : 4);

    public List<string> OptionList => (Options ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>Giá trị của trường tùy biến cho một chứng từ (RecordId = Id của gói / đề nghị / gói thầu / hợp đồng / NCC theo Target)</summary>
public class CustomFieldValue
{
    public int Id { get; set; }
    public int FieldId { get; set; }
    public CustomField? Field { get; set; }
    public CustomFieldTarget Target { get; set; }
    public int RecordId { get; set; }
    /// <summary>Lưu dạng chuẩn: số theo InvariantCulture, ngày yyyy-MM-dd, có / không = true / false</summary>
    [StringLength(4000)] public string Value { get; set; } = string.Empty;
    public int UpdatedById { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>Theo dõi bước của quy trình (gói thầu, chào giá cạnh tranh): hạn đặt lại cho từng chứng từ, mốc hoàn thành của bước bổ sung, ghi chú</summary>
public class ProcessStepRecord
{
    public int Id { get; set; }
    public DocType DocumentType { get; set; }
    public int DocumentId { get; set; }
    [Required, StringLength(50)] public string StepKey { get; set; } = string.Empty;
    [DataType(DataType.Date)] public DateTime? PlannedDate { get; set; }
    [DataType(DataType.Date)] public DateTime? CompletedAt { get; set; }
    [StringLength(500)] public string? Note { get; set; }
    public int UpdatedById { get; set; }
    public AppUser? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
