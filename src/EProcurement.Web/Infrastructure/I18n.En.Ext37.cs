namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: phân công & tải việc mua hàng, thời gian chu kỳ mua sắm, thời gian giao thực tế</summary>
    private static Dictionary<string, string> Ext37() => new(StringComparer.Ordinal)
    {
        ["Phân công & tải việc mua hàng"] = "Buyer assignment & workload", ["Tải việc của người mua"] = "Buyer workload", ["Người mua"] = "Buyer", ["Đề nghị phụ trách"] = "Requests assigned",
        ["Giá trị dự toán"] = "Estimated value", ["RFQ đang mở"] = "Open RFQs", ["Đơn hàng đang mở"] = "Open orders",
        ["Đề nghị quá ngày cần hàng: {0} · RFQ quá hạn nộp chưa mở: {1} · Đơn giao trễ: {2}"] = "Requests past need date: {0} · RFQs past deadline not opened: {1} · Late orders: {2}",
        ["Đề nghị đã duyệt chưa có người phụ trách"] = "Approved requests without a buyer", ["Tự phân công theo nhóm hàng"] = "Auto-assign by category", ["Giao cho"] = "Assign to", ["Giao"] = "Assign",
        ["Không có đề nghị chờ phân công."] = "No requests waiting for assignment.", ["Người mua phụ trách theo nhóm hàng"] = "Buyer responsible per category",
        ["Đề nghị vừa duyệt tự giao cho người phụ trách nhóm hàng của dòng có dự toán lớn nhất; nhóm con chưa khai báo thì theo nhóm cha."] =
            "Newly approved requests go to the buyer of the category of their largest line; sub-categories without a buyer follow their parent.",
        ["Chuyển việc (nghỉ phép, điều chuyển)"] = "Transfer work (leave, reassignment)", ["Chuyển việc đang mở sang người khác?"] = "Transfer open work to someone else?", ["Sang"] = "To",
        ["Chuyển cả RFQ và đơn hàng đang mở"] = "Also transfer open RFQs and orders", ["Chuyển việc"] = "Transfer", ["Người mua phụ trách"] = "Assigned buyer", ["Chưa phân công"] = "Not assigned",
        ["Tôi phụ trách"] = "Assigned to me", ["Chỉ phân công đề nghị đã duyệt / đang mua."] = "Only approved / in-progress requests can be assigned.",
        ["Đã giao {0} cho {1}."] = "Assigned {0} to {1}.", ["Đã phân công {0} đề nghị theo nhóm hàng."] = "Assigned {0} requests by category.",
        ["Không phân công được đề nghị nào – khai báo người mua phụ trách cho nhóm hàng."] = "No request could be assigned – set the responsible buyer for categories.",
        ["Đã lưu người mua phụ trách ({0} nhóm thay đổi)."] = "Saved responsible buyers ({0} categories changed).", ["Chọn hai người mua khác nhau."] = "Choose two different buyers.",
        ["Nhập lý do chuyển việc."] = "Enter the reason for the transfer.", ["Đã chuyển {0} đề nghị, {1} RFQ, {2} đơn hàng sang {3}."] = "Transferred {0} requests, {1} RFQs, {2} orders to {3}.",
        // chu kỳ mua sắm
        ["Thời gian chu kỳ mua sắm"] = "Procurement cycle time",
        ["Thời gian từng khâu từ đề nghị đến nhận hàng, tỷ lệ kịp ngày cần hàng, điểm nghẽn theo nhóm hàng / người mua / hình thức, nhà cung cấp giao trễ."] =
            "Time per stage from request to receipt, share meeting the need date, bottlenecks by category / buyer / method, late vendors.",
        ["Đơn hàng trong kỳ"] = "Orders in period", ["Từ đề nghị đến nhận hàng (trung vị)"] = "Request to receipt (median)", ["P90: {0}"] = "P90: {0}", ["P90"] = "P90",
        ["Kịp ngày cần hàng"] = "Met need date", ["{0} đơn có ngày cần hàng"] = "{0} orders with a need date", ["NCC giao đúng hẹn"] = "Vendors on time",
        ["Thời gian từng khâu (ngày)"] = "Time per stage (days)", ["Khâu"] = "Stage", ["Số đơn"] = "Orders", ["Duyệt đề nghị"] = "Request approval", ["Chờ mua"] = "Waiting to buy",
        ["Duyệt & gửi PO"] = "PO approval & issue", ["Tổng (đề nghị → nhận hàng)"] = "Total (request → receipt)",
        ["Duyệt đề nghị: gửi duyệt → duyệt xong. Chờ mua: duyệt xong → phát hành RFQ (hoặc lập PO khi không chào giá). Chào giá: phát hành RFQ → lập PO. Duyệt & gửi PO: lập PO → gửi NCC. Giao hàng: gửi NCC → nhận đủ."] =
            "Request approval: submitted → approved. Waiting to buy: approved → RFQ issued (or PO created without an RFQ). Quotation: RFQ issued → PO created. PO approval & issue: PO created → sent to vendor. Delivery: sent → fully received.",
        ["Theo nhóm hàng (trung vị, ngày)"] = "By category (median, days)", ["Theo người mua (trung vị, ngày)"] = "By buyer (median, days)", ["Theo hình thức (trung vị, ngày)"] = "By method (median, days)",
        ["Kịp ngày cần"] = "Met need date", ["Nhà cung cấp giao trễ"] = "Late vendors", ["Đơn đã nhận đủ trong kỳ; trễ = ngày nhận cuối sau ngày giao hẹn trên đơn."] = "Fully received orders in the period; late = last receipt after the promised date on the order.",
        ["Đơn đã nhận đủ"] = "Fully received orders", ["Giao thực tế TB (ngày)"] = "Average actual delivery (days)", ["Tỷ lệ trễ"] = "Late share", ["Trễ TB (ngày)"] = "Average delay (days)",
        ["Đơn có chu kỳ dài nhất"] = "Longest cycles", ["Nhận đủ"] = "Fully received",
        // thời gian giao thực tế, ngày cần hàng
        ["Giao thực tế TB {0} ngày · trễ {1}% ({2} đơn)"] = "Actual delivery avg {0} days · {1}% late ({2} orders)", ["Cam kết {0} ngày, trước đây trung bình {1} ngày"] = "Promises {0} days, averaged {1} days before",
        ["Nhóm hàng {0} thường mất khoảng {1} ngày từ đề nghị đến nhận hàng (trung vị {2} đơn); ngày cần hàng chỉ còn {3} ngày."] =
            "Category {0} usually takes about {1} days from request to receipt (median of {2} orders); only {3} days are left until the need date.",
        ["Ngày cần hàng {0}"] = "Need date {0}",
        ["Duyệt đề nghị: gửi duyệt → duyệt xong (tính từng đề nghị). Chờ mua: đề nghị cuối cùng được duyệt → phát hành RFQ (hoặc lập PO khi không chào giá). Chào giá: phát hành RFQ → lập PO. Duyệt & gửi PO: lập PO → gửi NCC. NCC xác nhận: gửi NCC → NCC xác nhận đơn. Giao hàng: gửi NCC → nhận đủ."] =
            "Request approval: submitted → approved (per request). Waiting to buy: last request approved → RFQ issued (or PO created without an RFQ). Quotation: RFQ issued → PO created. PO approval & issue: PO created → sent to vendor. Vendor confirmation: sent → vendor confirms. Delivery: sent → fully received.",
        ["{0} đơn dùng thời điểm duyệt ước tính từ nhật ký (đề nghị duyệt trước khi hệ thống ghi mốc này)."] = "{0} orders use an approval time estimated from the log (requests approved before this milestone was recorded).",
        ["{0} đơn quá hạn chưa giao đủ"] = "{0} orders overdue and not fully delivered", ["{0} đề nghị đã nhận đủ hàng"] = "{0} requests fully received",
        ["Giao lần đầu"] = "First delivery", ["Giao lần đầu TB (ngày)"] = "Average first delivery (days)", ["NCC xác nhận"] = "Vendor confirmation", ["Quá hạn chưa nhận đủ"] = "Overdue, not fully received",
        ["Đơn đặt trong kỳ; trễ = nhận đủ sau ngày giao hẹn, hoặc đã quá ngày giao hẹn mà chưa nhận đủ."] = "Orders placed in the period; late = fully received after the promised date, or past the promised date and not fully received."
    };
}
