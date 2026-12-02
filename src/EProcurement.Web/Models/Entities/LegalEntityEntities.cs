using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

/// <summary>Chứng từ thuộc một pháp nhân của tập đoàn (holding). CompanyId được gán tự động khi lưu theo pháp nhân đang làm việc.</summary>
public interface IEntityScoped { int CompanyId { get; set; } }

/// <summary>Pháp nhân thành viên của tập đoàn. Nhà cung cấp, hàng hóa, danh mục dùng chung toàn tập đoàn; chứng từ tách theo pháp nhân.</summary>
public class LegalEntity
{
    public int Id { get; set; }

    [Required, StringLength(10)][Display(Name = "Mã pháp nhân")] public string Code { get; set; } = string.Empty;
    [Required, StringLength(200)][Display(Name = "Tên pháp nhân")] public string Name { get; set; } = string.Empty;
    [StringLength(20)][Display(Name = "Mã số thuế")] public string? TaxCode { get; set; }
    [StringLength(300)][Display(Name = "Địa chỉ")] public string? Address { get; set; }
    [StringLength(30)][Display(Name = "Điện thoại")] public string? Phone { get; set; }
    [StringLength(150)][Display(Name = "Người đại diện")] public string? Representative { get; set; }
    [Display(Name = "Đang hoạt động")] public bool IsActive { get; set; } = true;
    [Display(Name = "Là pháp nhân mẹ (holding)")] public bool IsHolding { get; set; }
    /// <summary>Thêm mã pháp nhân vào đầu số chứng từ (vd. ABC-PR-2026-0001); pháp nhân gốc giữ số cũ</summary>
    [Display(Name = "Thêm mã pháp nhân vào số chứng từ")] public bool UseCodeInNumber { get; set; }
    [StringLength(500)][Display(Name = "Ghi chú")] public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Người dùng được làm việc ở pháp nhân nào (một người có thể thuộc nhiều pháp nhân)</summary>
public class UserEntity
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public int CompanyId { get; set; }
    public LegalEntity? Company { get; set; }
    [Display(Name = "Pháp nhân mặc định")] public bool IsDefault { get; set; }
}
