using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

public enum KraljicQuadrant
{
    [Display(Name = "Chiến lược")] Strategic = 1,
    [Display(Name = "Đòn bẩy")] Leverage = 2,
    [Display(Name = "Nút thắt")] Bottleneck = 3,
    [Display(Name = "Thường quy")] NonCritical = 4
}

/// <summary>Người mua điều chỉnh phân loại Kraljic của một nhóm hàng khác với kết quả tự tính (kèm lý do)</summary>
public class KraljicOverride
{
    public int Id { get; set; }
    [Required, StringLength(150)] public string CategoryName { get; set; } = string.Empty;
    public KraljicQuadrant Quadrant { get; set; }
    [Required, StringLength(500)] public string Note { get; set; } = string.Empty;
    public int SetById { get; set; }
    public AppUser? SetBy { get; set; }
    public DateTime SetAt { get; set; } = DateTime.Now;
}

public enum RfxKind
{
    [Display(Name = "RFI – thu thập thông tin")] RFI = 1,
    [Display(Name = "RFQ – yêu cầu báo giá")] RFQ = 2,
    [Display(Name = "RFP – yêu cầu đề xuất")] RFP = 3
}

public enum RfxAnswerType
{
    [Display(Name = "Văn bản")] Text = 1,
    [Display(Name = "Số")] Number = 2,
    [Display(Name = "Có / Không")] YesNo = 3,
    [Display(Name = "Tệp đính kèm")] File = 4
}

/// <summary>Mẫu RFx có cấu trúc: câu hỏi theo từng phần, bắt buộc hay không, trọng số chấm điểm; chèn vào yêu cầu của RFQ / gói thầu</summary>
public class RfxTemplate
{
    public int Id { get; set; }
    [Required, StringLength(200)] public string Name { get; set; } = string.Empty;
    public RfxKind Kind { get; set; } = RfxKind.RFQ;
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    [StringLength(1000)] public string? Description { get; set; }
    /// <summary>Điều kiện chung (hiệu lực báo giá, thanh toán, bảo mật…) chèn cuối nội dung</summary>
    [StringLength(2000)] public string? Terms { get; set; }
    public bool IsActive { get; set; } = true;
    public int CreatedById { get; set; }
    public AppUser? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public ICollection<RfxTemplateItem> Items { get; set; } = new List<RfxTemplateItem>();
}

public class RfxTemplateItem
{
    public int Id { get; set; }
    public int TemplateId { get; set; }
    public RfxTemplate? Template { get; set; }
    public int SortOrder { get; set; }
    [StringLength(150)] public string? Section { get; set; }
    [Required, StringLength(500)] public string Text { get; set; } = string.Empty;
    public RfxAnswerType AnswerType { get; set; } = RfxAnswerType.Text;
    public bool Required { get; set; } = true;
    /// <summary>Trọng số chấm điểm (%); với RFP các trọng số khác 0 phải cộng đúng 100</summary>
    public int Weight { get; set; }
}
