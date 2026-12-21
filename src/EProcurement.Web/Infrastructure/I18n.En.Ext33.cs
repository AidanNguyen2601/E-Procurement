namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: cảnh báo đề nghị trùng / không cần thiết, gợi ý giá trên PR / PO, báo cáo chi tiêu lẻ</summary>
    private static Dictionary<string, string> Ext33() => new(StringComparer.Ordinal)
    {
        ["Kiểm tra trước khi mua"] = "Check before buying",
        ["Đang có {0} đề nghị khác cho mặt hàng này chưa mua xong: {1}."] = "{0} other requests for this item are still open: {1}.",
        ["Đang có {0} đề nghị khác cho mặt hàng này chưa mua xong (tổng {1} {2})."] = "{0} other requests for this item are still open (total {1} {2}).",
        ["Đơn hàng còn chờ giao {0} {1}: {2}."] = "Orders still awaiting delivery: {0} {1} ({2}).", ["Đơn hàng còn chờ giao {0} {1}."] = "Orders still awaiting delivery: {0} {1}.",
        ["Kho đang còn {0} {1}."] = "{0} {1} in stock.",
        ["Có hợp đồng khung {0} (đơn giá {1} đ): đặt theo hợp đồng ở Mua theo hợp đồng khung thay vì mua mới."] = "Framework contract {0} (unit price {1} đ) covers this item: order under it in Framework ordering instead of buying anew.",
        ["Có hợp đồng khung cho mặt hàng này: đặt theo hợp đồng ở Mua theo hợp đồng khung thay vì mua mới."] = "A framework contract covers this item: order under it in Framework ordering instead of buying anew.",
        ["Lần mua gần nhất {0} đ ({1}, {2}, {3})"] = "Last bought at {0} đ ({1}, {2}, {3})",
        ["; 12 tháng: trung bình {0} đ, thấp nhất {1} đ, cao nhất {2} đ, {3} NCC"] = "; last 12 months: average {0} đ, lowest {1} đ, highest {2} đ, {3} vendors",
        ["Đơn giá {0} đ cao hơn lần mua gần nhất {1} đ ({2}) {3}%."] = "Unit price {0} đ is {3}% above the last purchase at {1} đ ({2}).",

        ["Chi tiêu lẻ và cơ hội gom mua"] = "Tail spend and consolidation opportunities",
        ["Nhà cung cấp ngoài nhóm chiếm 80% chi tiêu, đơn hàng nhỏ, NCC chỉ mua một lần; nhóm hàng nên gom thành hợp đồng khung và ước tính tiết kiệm."] =
            "Vendors outside the top 80% of spend, small orders, one-time vendors; categories worth consolidating into framework contracts and estimated savings.",
        ["Chi tiêu lẻ (NCC ngoài nhóm 80%)"] = "Tail spend (vendors outside the top 80%)", ["{0}% chi tiêu · {1}/{2} NCC"] = "{0}% of spend · {1}/{2} vendors",
        ["Đơn hàng nhỏ (dưới 20 triệu)"] = "Small orders (under 20 million)", ["{0}% số PO · {1} đ"] = "{0}% of POs · {1} đ", ["NCC chỉ mua một lần"] = "One-time vendors",
        ["Có thể tiết kiệm (ước tính)"] = "Possible savings (estimate)", ["giả định giảm 5% chi tiêu lẻ khi gom về hợp đồng khung"] = "assumes a 5% reduction of tail spend when consolidated into framework contracts",
        ["Nhóm hàng nên gom"] = "Categories to consolidate", ["PO nhỏ"] = "Small POs", ["Số NCC"] = "Vendors", ["NCC mua một lần"] = "One-time vendors", ["Mua ngoài hợp đồng"] = "Off-contract",
        ["Gợi ý"] = "Suggestion", ["Nhà cung cấp chi tiêu lẻ"] = "Tail vendors", ["Nhóm hàng chính"] = "Main category", ["Lần mua gần nhất"] = "Last purchase",
        ["200 NCC có chi tiêu lớn nhất trong phần lẻ."] = "The 200 largest tail vendors.",
        ["Gợi ý: nhóm có từ 5 PO và 3 NCC trở lên mà chưa có hợp đồng khung → gom NCC, lập hợp đồng khung; đã có hợp đồng khung mà hơn 30% mua ngoài hợp đồng → chuyển sang đặt theo hợp đồng; từ 5 đơn nhỏ → gom đơn theo kỳ."] =
            "Suggestions: 5+ POs and 3+ vendors with no framework contract → consolidate vendors, set up a framework contract; framework contract exists but over 30% bought off-contract → order under the contract; 5+ small orders → batch orders by period.",
        ["Gom nhà cung cấp, lập hợp đồng khung cho nhóm hàng"] = "Consolidate vendors and set up a framework contract for the category",
        ["Đã có hợp đồng khung – còn nhiều đơn mua ngoài hợp đồng, chuyển sang đặt theo hợp đồng"] = "A framework contract exists – many orders are still off-contract; order under the contract",
        ["Gom đơn nhỏ theo kỳ (tuần / tháng) để giảm số đơn"] = "Batch small orders by period (week / month) to reduce order count"
    };
}
