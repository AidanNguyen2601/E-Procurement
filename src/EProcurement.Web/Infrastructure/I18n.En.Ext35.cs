namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: giá đánh giá (tổng chi phí), giá thấp / cao bất thường, hiệu lực báo giá</summary>
    private static Dictionary<string, string> Ext35() => new(StringComparer.Ordinal)
    {
        ["Xếp hạng theo giá đánh giá (tổng chi phí)"] = "Rank by evaluated price (total cost)", ["Xếp hạng theo giá đánh giá (tổng chi phí)."] = "Ranked by evaluated price (total cost).",
        ["Bảo hành yêu cầu (tháng)"] = "Required warranty (months)", ["Chi phí vốn năm (%)"] = "Annual cost of funds (%)", ["Quy đổi mỗi tháng bảo hành thiếu (% giá)"] = "Per missing warranty month (% of price)",
        ["Hiệu lực báo giá tối thiểu (ngày sau hạn nộp)"] = "Minimum quote validity (days after the deadline)",
        ["Được trả chậm (ngày)"] = "Credit period (days)", ["Bảo hành (tháng)"] = "Warranty (months)", ["Chi phí kèm theo (trước VAT)"] = "Additional costs (before VAT)",
        ["Diễn giải chi phí kèm theo"] = "Additional cost details", ["Báo giá có hiệu lực đến"] = "Quote valid until", ["Vận chuyển, lắp đặt…"] = "Freight, installation…",
        ["Giá đánh giá = giá chào (gồm VAT) + chi phí kèm theo − lợi ích được trả chậm (theo chi phí vốn) + quy đổi số tháng bảo hành thiếu so với yêu cầu. Không chọn thì vẫn hiện giá đánh giá để tham khảo, xếp hạng theo giá chào."] =
            "Evaluated price = offer (incl. VAT) + additional costs − credit benefit (at the cost of funds) + adjustment for warranty months short of the requirement. If not ticked, the evaluated price is still shown for reference and ranking uses the offer price.",
        ["Tối thiểu {0} ngày sau hạn nộp."] = "At least {0} days after the deadline.", ["Yêu cầu: {0} tháng"] = "Required: {0} months", ["Tối thiểu đến {0}"] = "At least until {0}",
        ["Số ngày trả chậm, số tháng bảo hành hoặc chi phí kèm theo không hợp lệ."] = "Invalid credit days, warranty months or additional costs.",
        ["Ngày hết hiệu lực báo giá không được trước hạn nộp {0}."] = "The quote validity cannot end before the deadline {0}.",
        ["Ghi ngày hết hiệu lực báo giá (tối thiểu {0} ngày sau hạn nộp)."] = "Enter the quote validity date (at least {0} days after the deadline).",
        ["Báo giá phải có hiệu lực ít nhất đến {0} ({1} ngày sau hạn nộp)."] = "The quote must be valid at least until {0} ({1} days after the deadline).",
        ["Thấp hơn trung vị các báo giá khác {0}%"] = "{0}% below the median of other quotes", ["Cao hơn trung vị các báo giá khác {0}%"] = "{0}% above the median of other quotes",
        ["Thấp hơn lần mua gần nhất {0}%"] = "{0}% below the last purchase", ["Cao hơn lần mua gần nhất {0}%"] = "{0}% above the last purchase",
        ["Có đơn giá thấp / cao bất thường (ô đánh dấu ▼ / ▲, rê chuột để xem lý do)."] = "Some unit prices are abnormally low / high (cells marked ▼ / ▲, hover for the reason).",
        ["Tổng thấp bất thường:"] = "Abnormally low total:", [" – kiểm tra kỹ phạm vi, quy cách và khả năng thực hiện trước khi chọn."] = " – check scope, specification and capability carefully before choosing.",
        ["Thấp bất thường"] = "Abnormally low", ["Mua gần nhất:"] = "Last bought:", ["Chi phí kèm theo (gồm VAT)"] = "Additional costs (incl. VAT)", ["Trả chậm / bảo hành"] = "Credit / warranty",
        ["− Lợi ích trả chậm"] = "− Credit benefit", ["+ Bảo hành thiếu (yêu cầu {0} tháng)"] = "+ Warranty shortfall (required {0} months)",
        ["Báo giá hết hiệu lực – ghi nhận gia hạn trước khi chọn."] = "Quote expired – record an extension before choosing.", ["Ghi nhận gia hạn hiệu lực"] = "Record validity extension",
        ["Căn cứ (văn bản / email của NCC)"] = "Basis (vendor's letter / email)",
        ["Báo giá của {0} đã hết hiệu lực ngày {1} – đề nghị NCC gia hạn và ghi nhận gia hạn trước khi chọn."] = "{0}'s quote expired on {1} – ask the vendor to extend it and record the extension before choosing.",
        ["Báo giá đã hết hiệu lực: {0} – đề nghị NCC gia hạn và ghi nhận gia hạn trước khi duyệt."] = "Quotes expired: {0} – ask the vendors to extend and record the extension before approving.",
        ["Chỉ gia hạn báo giá khi RFQ đã mở và chưa hủy."] = "Quotes can only be extended while the RFQ is opened and not cancelled.", ["Ngày hiệu lực mới phải từ hôm nay trở đi."] = "The new validity date must be today or later.",
        ["Ghi căn cứ gia hạn (văn bản / email của NCC)."] = "Enter the basis for the extension (vendor's letter / email).", ["Đã ghi nhận gia hạn báo giá của {0} đến {1}."] = "Recorded {0}'s quote extension to {1}.",
        ["Bảo hành yêu cầu tối thiểu {0} tháng."] = "Minimum required warranty: {0} months.", ["Báo giá phải có hiệu lực ít nhất đến ngày {0}."] = "Quotes must be valid at least until {0}.",
        ["Báo giá được so sánh theo giá đánh giá: giá chào gồm VAT cộng chi phí kèm theo (vận chuyển, lắp đặt…), trừ lợi ích nếu được trả chậm, cộng quy đổi nếu bảo hành ngắn hơn yêu cầu. Đề nghị ghi rõ số ngày được trả chậm, số tháng bảo hành và các chi phí kèm theo."] =
            "Quotes are compared on evaluated price: the offer incl. VAT plus additional costs (freight, installation…), less the benefit of any credit period, plus an adjustment if the warranty is shorter than required. Please state the credit days, warranty months and any additional costs.",
        ["Đơn giá thấp bất thường khi thấp hơn (%)"] = "Unit price is abnormally low when lower by (%)", ["So với trung vị các báo giá khác và lần mua gần nhất."] = "Compared with the median of other quotes and the last purchase.",
        ["Đơn giá cao bất thường khi cao hơn trung vị (%)"] = "Unit price is abnormally high when above the median by (%)",
        ["Quy đổi mỗi tháng bảo hành thiếu (% giá) – mặc định cho RFQ mới"] = "Per missing warranty month (% of price) – default for new RFQs",
        ["Chọn báo giá có tổng thấp bất thường phải trình Giám đốc"] = "Choosing an abnormally low total requires Director approval",
        ["Ngưỡng giá bất thường: thấp từ 1 đến 95%, cao từ 1 đến 1000%."] = "Abnormal price thresholds: low 1 to 95%, high 1 to 1000%.", ["Quy đổi bảo hành thiếu từ 0 đến 20% mỗi tháng."] = "The warranty shortfall rate must be 0 to 20% per month.",
        ["Báo giá sắp hết hiệu lực"] = "Quotes about to expire", ["Nhắc người mua khi báo giá của RFQ chưa có kết quả sắp hết / đã hết hiệu lực – đề nghị NCC gia hạn"] = "Remind the buyer when quotes of an RFQ without a result are about to expire or have expired – ask the vendor to extend"
    };
}
