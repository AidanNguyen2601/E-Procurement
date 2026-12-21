namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: thiết lập kiểm tra trước khi mua, quy đổi đơn vị tính, ngưỡng chi tiêu lẻ cấu hình được</summary>
    private static Dictionary<string, string> Ext34() => new(StringComparer.Ordinal)
    {
        ["Cảnh báo đề nghị trùng / tồn kho / hợp đồng khung, cảnh báo giá đơn hàng, quy đổi đơn vị, ngưỡng báo cáo chi tiêu lẻ"] = "Duplicate request / stock / framework contract warnings, order price alerts, unit conversion, tail spend thresholds",
        ["Bắt buộc ghi lý do"] = "Require a reason", ["Bắt buộc lý do"] = "Reason required", ["Chặn gửi duyệt"] = "Block submission",
        ["Khi đề nghị có cảnh báo lúc gửi duyệt"] = "When a request has warnings at submission", ["Các kiểm tra áp dụng"] = "Checks applied",
        ["Đề nghị khác đang mở"] = "Other open requests", ["Đơn hàng chưa giao"] = "Undelivered orders", ["Kho còn hàng"] = "Stock on hand", ["Có hợp đồng khung"] = "Framework contract exists",
        ["Giá trên đơn hàng"] = "Prices on orders", ["Cảnh báo khi đơn giá cao hơn lần mua gần nhất (%)"] = "Warn when unit price exceeds the last purchase by (%)",
        ["Khi trình duyệt đơn hàng có cảnh báo giá"] = "When an order with price warnings is submitted", ["Không áp dụng cho đơn đặt theo hợp đồng."] = "Not applied to orders under a contract.",
        ["Quy đổi đơn vị tính theo bảng quy đổi của mặt hàng"] = "Convert units using each item's conversion table", ["Tắt thì chỉ so với các lần mua cùng đơn vị tính gốc."] = "When off, only purchases in the item's base unit are compared.",
        ["Báo cáo chi tiêu lẻ"] = "Tail spend report", ["Nhóm NCC chủ lực chiếm (%) chi tiêu"] = "Main vendors account for (%) of spend", ["Đơn hàng nhỏ dưới (đ, trước VAT)"] = "Small order below (đ, before VAT)",
        ["Tỷ lệ tiết kiệm giả định (%)"] = "Assumed saving rate (%)", ["Mua ngoài hợp đồng khung quá (%)"] = "Off framework contract above (%)", ["Gợi ý gom khi có từ (số PO)"] = "Suggest consolidation from (POs)",
        ["… và từ (số NCC)"] = "… and from (vendors)", ["Gợi ý gom đơn nhỏ khi có từ (đơn)"] = "Suggest batching small orders from (orders)",
        ["Đã lưu thiết lập kiểm tra trước khi mua."] = "Pre-purchase check settings saved.", ["Đã khôi phục theo cấu hình mặc định."] = "Restored to the default configuration.",
        ["Khôi phục theo cấu hình mặc định?"] = "Restore the default configuration?", ["Đã lưu quy trình duyệt và nghiệm thu."] = "Approval and acceptance workflow saved.",
        ["Chi phí vốn phải từ 0 đến 100%."] = "Cost of funds must be 0 to 100%.", ["Hạn SLA phải từ 1 đến 720 giờ."] = "SLA must be 1 to 720 hours.",
        ["Ngưỡng cảnh báo giá từ 0 đến 1000%."] = "The price alert threshold must be 0 to 1000%.", ["Tỷ trọng nhóm NCC chủ lực từ 50 đến 99%."] = "The main-vendor share must be 50 to 99%.",
        ["Mức đơn hàng nhỏ không được âm."] = "The small order amount cannot be negative.", ["Tỷ lệ tiết kiệm giả định từ 0 đến 50%."] = "The assumed saving rate must be 0 to 50%.",
        ["Số PO / số NCC tối thiểu phải từ 1."] = "Minimum PO / vendor counts must be at least 1.", ["Tỷ lệ mua ngoài hợp đồng từ 0 đến 100%."] = "The off-contract share must be 0 to 100%.",
        ["Không gửi duyệt được – kiểm tra trước khi mua: "] = "Cannot submit – pre-purchase check: ", ["Đề nghị có cảnh báo trước khi mua – nhập lý do vẫn cần mua rồi gửi lại."] = "The request has pre-purchase warnings – enter why it is still needed and submit again.",
        ["Không trình duyệt được – đơn giá cao hơn lần mua gần nhất: "] = "Cannot submit – unit price above the last purchase: ",
        ["Đơn hàng có dòng cao giá hơn lần mua gần nhất – nhập lý do rồi trình lại."] = "The order has lines priced above the last purchase – enter a reason and submit again.",
        ["Lý do vẫn cần mua (xem Kiểm tra trước khi mua)"] = "Why it is still needed (see Check before buying)", ["Lý do vẫn cần mua – bắt buộc khi có cảnh báo trước khi mua"] = "Why it is still needed – required when there are pre-purchase warnings",
        ["Lý do chấp nhận đơn giá cao hơn lần mua trước"] = "Why the higher unit price is accepted",
        ["Quy đổi đơn vị tính"] = "Unit conversions", ["Mỗi dòng ĐƠN VỊ=HỆ SỐ: 1 đơn vị đó bằng bao nhiêu đơn vị tính gốc. Dùng khi so giá và cộng số lượng giữa các đề nghị / đơn hàng khác đơn vị."] =
            "One per line UNIT=FACTOR: how many base units one such unit holds. Used to compare prices and add quantities across requests / orders in different units.",
        ["Dòng quy đổi \"{0}\" không đúng dạng ĐƠN VỊ=HỆ SỐ (hệ số > 0)."] = "Conversion line \"{0}\" is not in the form UNIT=FACTOR (factor > 0).", ["Không khai báo quy đổi cho chính đơn vị gốc."] = "Do not declare a conversion for the base unit itself.",
        ["Lần mua gần nhất {0} đ/{1} ({2}, {3}, {4})"] = "Last bought at {0} đ/{1} ({2}, {3}, {4})", [" (bỏ qua {0} lần mua khác đơn vị chưa có quy đổi)"] = " ({0} purchases in other units without a conversion skipped)",
        ["Chưa có quy đổi từ {0} sang {1} – không so được giá với các lần mua trước."] = "No conversion from {0} to {1} – prices cannot be compared with past purchases.",
        ["Có {0} lần mua khác đơn vị chưa khai báo quy đổi – không so được giá."] = "{0} purchases in other units have no conversion – prices cannot be compared.",
        ["Đang có {0} đề nghị khác cho mặt hàng này chưa mua xong (tổng {1})."] = "{0} other requests for this item are still open (total {1}).",
        ["Đơn hàng còn chờ giao {0}: {1}."] = "Orders still awaiting delivery: {0} ({1}).", ["Đơn hàng còn chờ giao {0}."] = "Orders still awaiting delivery: {0}.",
        ["Chi tiêu lẻ (NCC ngoài nhóm {0}%)"] = "Tail spend (vendors outside the top {0}%)", ["Đơn hàng nhỏ (dưới {0} đ)"] = "Small orders (under {0} đ)",
        ["giả định giảm {0}% chi tiêu lẻ khi gom về hợp đồng khung"] = "assumes a {0}% reduction of tail spend when consolidated into framework contracts",
        ["Gợi ý: nhóm có từ {0} PO và {1} NCC trở lên mà chưa có hợp đồng khung → gom NCC, lập hợp đồng khung; đã có hợp đồng khung mà hơn {2}% mua ngoài hợp đồng → chuyển sang đặt theo hợp đồng; từ {3} đơn nhỏ → gom đơn theo kỳ."] =
            "Suggestions: {0}+ POs and {1}+ vendors with no framework contract → consolidate vendors, set up a framework contract; framework contract exists but over {2}% bought off-contract → order under the contract; {3}+ small orders → batch orders by period."
    };
}
