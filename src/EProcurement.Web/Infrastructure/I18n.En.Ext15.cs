namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: nhập nghĩa vụ, KPI, kết quả đo, nghiệm thu dịch vụ</summary>
    private static Dictionary<string, string> Ext15() => new(StringComparer.Ordinal)
    {
        ["Nghĩa vụ hợp đồng"] = "Contract obligations",
        ["Chỉ tiêu KPI / SLA hợp đồng"] = "Contract KPI / SLA targets",
        ["Kết quả đo KPI"] = "KPI readings",
        ["Biên bản nghiệm thu dịch vụ"] = "Service acceptance records",
        ["Hợp đồng đã có nghĩa vụ này (cùng hạn) – bỏ qua"] = "The contract already has this obligation (same due date) – skipped",
        ["Hợp đồng đã có chỉ tiêu này – bỏ qua"] = "The contract already has this target – skipped",
        ["Kỳ này đã có kết quả đo – bỏ qua"] = "This period already has a reading – skipped",
        ["Số biên bản đã có – bỏ qua"] = "Record number already exists – skipped",
        ["đã hoàn thành"] = "completed",
        ["miễn / hủy"] = "waived / cancelled",
        ["đang chờ"] = "open",
        ["phạt"] = "penalty",
        ["nháp"] = "draft",
        ["đã xác nhận"] = "confirmed",
        ["dòng"] = "lines",
    };
}
