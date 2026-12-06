namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch nhãn giao diện của trang «Từ viết tắt &amp; quy trình»</summary>
    private static Dictionary<string, string> Ext9() => new(StringComparer.Ordinal)
    {
        ["Từ viết tắt & quy trình"] = "Abbreviations & processes",
        ["Từ viết tắt"] = "Abbreviations",
        ["Quy trình"] = "Processes",
        ["Gõ từ viết tắt, nghĩa hoặc việc cần làm…"] = "Type an abbreviation, meaning or task…",
        ["Không tìm thấy từ nào khớp."] = "No matching term found.",
        ["Cách dùng trong hệ thống"] = "How to use it in the system",
        ["Dùng trong quy trình:"] = "Used in process:",
        ["Mở"] = "Open",
        ["Chứng từ mua sắm"] = "Procurement documents",
        ["Chọn nhà cung cấp & đấu thầu"] = "Vendor selection & tendering",
        ["Hợp đồng & nghiệm thu"] = "Contracts & acceptance",
        ["Tài chính & thuế"] = "Finance & tax",
        ["Nhà cung cấp & rủi ro"] = "Vendors & risk",
        ["Kiểm soát & tuân thủ"] = "Controls & compliance",
        ["Báo cáo & phân tích"] = "Reports & analytics",
        ["Hệ thống & bảo mật"] = "System & security",
        ["Mua sắm thông thường: từ nhu cầu đến thanh toán"] = "Standard purchasing: from need to payment",
        ["Đấu thầu theo kế hoạch lựa chọn nhà thầu"] = "Tendering under a selection plan",
        ["Thực hiện hợp đồng: tạm ứng, nghiệm thu, thanh toán, bảo hành"] = "Contract execution: advance, acceptance, payment, warranty",
        ["Đưa một nhà cung cấp mới vào làm việc"] = "Onboarding a new vendor",
        ["Thanh toán an toàn và đúng hạn"] = "Safe and on-time payment",
    };
}
