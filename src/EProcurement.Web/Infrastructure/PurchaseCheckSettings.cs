using System.Globalization;

namespace EProcurement.Web.Infrastructure;

/// <summary>Cách xử lý khi có cảnh báo: chỉ cảnh báo, bắt buộc ghi lý do, hoặc chặn gửi duyệt</summary>
public enum CheckPolicy { Warn = 0, RequireReason = 1, Block = 2 }

/// <summary>Thiết lập "Kiểm tra trước khi mua" và báo cáo chi tiêu lẻ (Quản trị sửa ở Thiết lập; pháp nhân ghi đè được)</summary>
public class PurchaseCheckSettings
{
    /// <summary>Đề nghị mua hàng có cảnh báo nhu cầu khi gửi duyệt</summary>
    public CheckPolicy PrPolicy { get; set; } = CheckPolicy.Warn;
    public bool CheckOpenRequests { get; set; } = true;
    public bool CheckOpenOrders { get; set; } = true;
    public bool CheckStock { get; set; } = true;
    public bool CheckFramework { get; set; } = true;
    /// <summary>Đơn hàng có dòng cao giá hơn lần mua gần nhất quá ngưỡng khi trình duyệt (không áp dụng đơn theo hợp đồng)</summary>
    public CheckPolicy PoPricePolicy { get; set; } = CheckPolicy.Warn;
    public decimal PriceAlertPercent { get; set; } = 10;
    /// <summary>Quy đổi đơn vị tính theo bảng quy đổi của mặt hàng khi so giá / cộng số lượng</summary>
    public bool ConvertUnits { get; set; } = true;
    // báo cáo chi tiêu lẻ
    public decimal TailSharePercent { get; set; } = 80;
    public decimal SmallPoAmount { get; set; } = 20_000_000;
    public decimal SavingRatePercent { get; set; } = 5;
    public int MinPosToConsolidate { get; set; } = 5;
    public int MinVendorsToConsolidate { get; set; } = 3;
    public decimal OffContractPercent { get; set; } = 30;
    public int MinSmallPos { get; set; } = 5;
    // chào giá
    /// <summary>Đơn giá thấp hơn trung vị các báo giá khác / lần mua trước quá tỷ lệ này (%) → thấp bất thường</summary>
    public decimal AbnormalLowPercent { get; set; } = 30;
    /// <summary>Đơn giá cao hơn trung vị các báo giá khác quá tỷ lệ này (%) → cao bất thường</summary>
    public decimal AbnormalHighPercent { get; set; } = 30;
    /// <summary>Chọn báo giá có tổng thấp bất thường phải trình Giám đốc duyệt kết quả</summary>
    public bool AbnormalLowNeedsDirector { get; set; } = true;
    /// <summary>Chọn NCC rủi ro từ mức này trở lên, hoặc thuộc xếp loại cần lưu ý, phải trình Giám đốc duyệt kết quả</summary>
    public bool RiskyVendorNeedsDirector { get; set; } = true;
    public EProcurement.Web.Models.Entities.RiskLevel RiskLevelThreshold { get; set; } = EProcurement.Web.Models.Entities.RiskLevel.High;
    /// <summary>Ký hiệu xếp loại NCC cần lưu ý, cách nhau dấu phẩy</summary>
    public string? ConcernGrades { get; set; } = "D";
    /// <summary>Mặc định cho RFQ mới: quy đổi mỗi tháng bảo hành thiếu (% giá)</summary>
    public decimal WarrantyPenaltyPercent { get; set; } = 1;

    public string? Validate()
    {
        if (PriceAlertPercent is < 0 or > 1000) return "Ngưỡng cảnh báo giá từ 0 đến 1000%.";
        if (TailSharePercent is < 50 or > 99) return "Tỷ trọng nhóm NCC chủ lực từ 50 đến 99%.";
        if (SmallPoAmount < 0) return "Mức đơn hàng nhỏ không được âm.";
        if (SavingRatePercent is < 0 or > 50) return "Tỷ lệ tiết kiệm giả định từ 0 đến 50%.";
        if (MinPosToConsolidate < 1 || MinVendorsToConsolidate < 1 || MinSmallPos < 1) return "Số PO / số NCC tối thiểu phải từ 1.";
        if (OffContractPercent is < 0 or > 100) return "Tỷ lệ mua ngoài hợp đồng từ 0 đến 100%.";
        if (AbnormalLowPercent is <= 0 or > 95 || AbnormalHighPercent is <= 0 or > 1000) return "Ngưỡng giá bất thường: thấp từ 1 đến 95%, cao từ 1 đến 1000%.";
        if (WarrantyPenaltyPercent is < 0 or > 20) return "Quy đổi bảo hành thiếu từ 0 đến 20% mỗi tháng.";

        return null;
    }
}

/// <summary>Quy đổi đơn vị tính của mặt hàng: mỗi dòng "ĐƠN VỊ=HỆ SỐ" nghĩa là 1 đơn vị đó = hệ số × đơn vị gốc (ví dụ Thùng=24)</summary>
public static class UnitConversion
{
    private static string N(string? u) => (u ?? "").Trim().ToLowerInvariant();

    public static (Dictionary<string, decimal> Map, string? Error) Parse(string? text)
    {
        var map = new Dictionary<string, decimal>();
        foreach (var raw in (text ?? "").Split(new[] { '\n', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = raw.Split('=', 2, StringSplitOptions.TrimEntries);
            if (p.Length != 2 || p[0].Length == 0 || p[0].Length > 30
                || !decimal.TryParse(p[1].Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var f) || f <= 0 || f > 1_000_000)
                return (map, I18n.T("Dòng quy đổi \"{0}\" không đúng dạng ĐƠN VỊ=HỆ SỐ (hệ số > 0).", raw));
            map[N(p[0])] = f;
        }
        return (map, null);
    }

    /// <summary>Số đơn vị gốc trong 1 <paramref name="unit"/>; null = không quy đổi được. Đơn vị trống hoặc trùng đơn vị gốc = 1.</summary>
    public static decimal? Factor(string? unit, string? baseUnit, IReadOnlyDictionary<string, decimal> map) =>
        N(unit).Length == 0 || N(unit) == N(baseUnit) ? 1 : map.TryGetValue(N(unit), out var f) ? f : null;

    public static string Format(IReadOnlyDictionary<string, decimal> map) => string.Join("\n", map.Select(k => k.Key + "=" + k.Value.ToString("0.######", CultureInfo.InvariantCulture)));
}
