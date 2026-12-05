using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EProcurement.Web.Models.Entities;

/// <summary>Diện thuế của NCC khi thanh toán</summary>
public enum TaxProfile
{
    [Display(Name = "Doanh nghiệp trong nước")] Domestic = 0,
    [Display(Name = "Nhà thầu nước ngoài (FCT)")] ForeignContractor = 1,
    [Display(Name = "Cá nhân cư trú (TNCN)")] IndividualResident = 2,
    [Display(Name = "Cá nhân không cư trú (TNCN)")] IndividualNonResident = 3
}

/// <summary>Loại hoạt động tính thuế nhà thầu nước ngoài</summary>
public enum SupplyKind
{
    [Display(Name = "Cung cấp hàng hóa")] Goods = 1,
    [Display(Name = "Dịch vụ")] Services = 2,
    [Display(Name = "Xây dựng, lắp đặt")] Construction = 3,
    [Display(Name = "Vận tải, hoạt động khác")] Other = 4
}

/// <summary>
/// Tỷ lệ khấu trừ thuế khi thanh toán: với nhà thầu nước ngoài (tỷ lệ tính thuế GTGT và thuế TNDN trên doanh thu) hoặc cá nhân (thuế TNCN).
/// Tỷ lệ mặc định chỉ để tham khảo – kế toán thuế xác nhận và chỉnh theo quy định hiện hành / hợp đồng thực tế.
/// </summary>
public class WithholdingRule : IEntityScoped
{
    public int CompanyId { get; set; }
    public int Id { get; set; }
    public TaxProfile Profile { get; set; }
    /// <summary>Chỉ áp dụng cho nhà thầu nước ngoài</summary>
    public SupplyKind? Supply { get; set; }
    [Column(TypeName = "decimal(5,2)")][Range(0, 100)] public decimal VatRate { get; set; }
    /// <summary>Tỷ lệ thuế TNDN (nhà thầu nước ngoài) hoặc thuế TNCN (cá nhân)</summary>
    [Column(TypeName = "decimal(5,2)")][Range(0, 100)] public decimal IncomeTaxRate { get; set; }
    /// <summary>Chỉ khấu trừ khi giá trị thanh toán đạt ngưỡng này (TNCN cá nhân cư trú: 2.000.000 đ)</summary>
    [Column(TypeName = "decimal(18,0)")] public decimal Threshold { get; set; }
    [StringLength(30)] public string? VatAccount { get; set; }
    [StringLength(30)] public string? IncomeTaxAccount { get; set; }
    [StringLength(300)] public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
}
