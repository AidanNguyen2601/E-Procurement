using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc thuần của khiếu nại NCC và bảo hành</summary>
public static class ComplaintRules
{
    /// <summary>Hạn phản hồi (ngày) theo mức độ: rất nghiêm trọng 3, nghiêm trọng 7, nhẹ 14</summary>
    public static int SlaDays(ComplaintSeverity s) => s switch { ComplaintSeverity.Critical => 3, ComplaintSeverity.Major => 7, _ => 14 };

    public static DateTime DueDate(ComplaintSeverity s, DateTime from) => from.Date.AddDays(SlaDays(s));

    public static bool IsOverdue(ComplaintStatus st, DateTime? due, DateTime today) => st == ComplaintStatus.Sent && due.HasValue && due.Value.Date < today.Date;

    /// <summary>Lỗi khi lập khiếu nại (null = hợp lệ)</summary>
    public static string? ValidateNew(string? title, string? description, ComplaintType type, DateTime? warrantyEnd, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(title)) return "Nhập tiêu đề khiếu nại.";
        if (string.IsNullOrWhiteSpace(description)) return "Nhập mô tả sự việc.";
        if (type == ComplaintType.Warranty && (warrantyEnd == null || warrantyEnd.Value.Date < today.Date)) return "Yêu cầu bảo hành chỉ lập được cho hàng còn trong thời hạn bảo hành.";
        return null;
    }

    /// <summary>NCC phải nêu đủ nguyên nhân gốc và hành động khắc phục; với khiếu nại nghiêm trọng thì thêm hành động phòng ngừa</summary>
    public static string? ValidateCapa(ComplaintSeverity sev, string? root, string? corrective, string? preventive, DateTime? expected, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(root)) return "Nhập nguyên nhân gốc.";
        if (string.IsNullOrWhiteSpace(corrective)) return "Nhập hành động khắc phục.";
        if (sev != ComplaintSeverity.Minor && string.IsNullOrWhiteSpace(preventive)) return "Khiếu nại nghiêm trọng cần nêu hành động phòng ngừa.";
        if (expected.HasValue && expected.Value.Date < today.Date) return "Ngày dự kiến hoàn thành không được ở quá khứ.";
        return null;
    }

    public static DateTime? WarrantyEnd(DateTime receiptDate, int? months) => months is > 0 ? receiptDate.Date.AddMonths(months.Value) : null;

    /// <summary>"ok" còn hạn, "soon" sắp hết (≤ 30 ngày), "expired" hết hạn</summary>
    public static string WarrantyState(DateTime end, DateTime today) => end.Date < today.Date ? "expired" : (end.Date - today.Date).TotalDays <= 30 ? "soon" : "ok";

    /// <summary>Điểm rủi ro NCC: khiếu nại nghiêm trọng đang mở và quá hạn phản hồi</summary>
    public static int RiskPoints(int openSerious, int overdue) => Math.Min(10, openSerious * 3 + overdue * 2);
}
