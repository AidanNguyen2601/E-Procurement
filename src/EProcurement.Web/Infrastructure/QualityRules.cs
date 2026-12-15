using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc kiểm tra chất lượng đầu vào (thuần tính toán để kiểm thử)</summary>
public static class QualityRules
{
    /// <summary>Không lỗi → Đạt; lỗi toàn bộ số đã kiểm → Không đạt; còn lại → Đạt có điều kiện</summary>
    public static InspectionStatus Evaluate(IEnumerable<(decimal Inspected, decimal Defect)> lines)
    {
        var l = lines.ToList(); var ins = l.Sum(x => x.Inspected); var def = l.Sum(x => x.Defect);
        if (ins <= 0) return InspectionStatus.Pending;
        if (def <= 0) return InspectionStatus.Passed;
        return def >= ins ? InspectionStatus.Failed : InspectionStatus.Conditional;
    }

    /// <summary>Kiểm tra số liệu từng dòng; trả về lỗi (rỗng = hợp lệ)</summary>
    public static List<string> Validate(IEnumerable<(string Description, decimal Accepted, decimal Inspected, decimal Defect, string? Reason)> lines)
    {
        var errors = new List<string>(); var any = false;
        foreach (var (d, acc, ins, def, reason) in lines)
        {
            if (ins < 0 || def < 0) { errors.Add($"\"{d}\": số lượng không được âm."); continue; }
            if (ins > acc) errors.Add($"\"{d}\": số kiểm ({ins:0.##}) vượt số đã nhận đạt ({acc:0.##}).");
            if (def > ins) errors.Add($"\"{d}\": số lỗi ({def:0.##}) vượt số đã kiểm ({ins:0.##}).");
            if (def > 0 && string.IsNullOrWhiteSpace(reason)) errors.Add($"\"{d}\": ghi lý do lỗi.");
            if (ins > 0) any = true;
        }
        if (!any && errors.Count == 0) errors.Add("Nhập số lượng đã kiểm cho ít nhất một dòng.");
        return errors;
    }

    public static decimal DefectRate(decimal inspected, decimal defect) => inspected <= 0 ? 0 : Math.Round(defect / inspected, 4);

    /// <summary>Điểm rủi ro NCC từ tỉ lệ lỗi đầu vào 12 tháng (chỉ tính khi đã kiểm tối thiểu 10 đơn vị để tránh nhiễu)</summary>
    public static decimal RiskPoints(decimal inspected, decimal defect)
    {
        if (inspected < 10) return 0;
        var r = DefectRate(inspected, defect);
        return r >= 0.10m ? 12 : r >= 0.05m ? 6 : 0;
    }

    public static List<string> ParseSerials(string? s) =>
        (s ?? "").Split(new[] { '\n', '\r', ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>Serial trùng nhau hoặc nhiều hơn số lượng nhận đạt</summary>
    public static string? SerialError(string? serials, decimal accepted)
    {
        var list = ParseSerials(serials);
        if (list.Count == 0) return null;
        var dup = list.GroupBy(x => x, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (dup != null) return I18n.T("Số serial \"{0}\" bị trùng.", dup.Key);
        if (list.Count > accepted) return I18n.T("Có {0} số serial nhưng chỉ nhận đạt {1:0.##}.", list.Count, accepted);
        return null;
    }

    public static string? ExpiryError(DateTime? expiry, DateTime receiptDate) =>
        expiry.HasValue && expiry.Value.Date <= receiptDate.Date ? "Hạn dùng phải sau ngày nhận hàng." : null;

    /// <summary>Bảo hành tính từ ngày nhận</summary>
    public static DateTime? WarrantyEnd(DateTime receiptDate, int? months) => months is > 0 ? receiptDate.Date.AddMonths(months.Value) : null;
}
