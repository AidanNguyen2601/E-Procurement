namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: kiểm tệp XML khi lập hóa đơn, tra cứu thu hồi chứng thư, tồn kho ABC / chậm luân chuyển, ô kho trên bảng điều khiển</summary>
    private static Dictionary<string, string> Ext31() => new(StringComparer.Ordinal)
    {
        ["Chữ ký số"] = "Digital signature",
        ["Không có chữ ký"] = "Not signed", ["Không kiểm được"] = "Could not be checked", ["Nguyên vẹn, chưa xác nhận đủ chứng thư"] = "Intact, certificate not fully confirmed",
        ["Chưa tự ghép được dòng «{0}» với đơn hàng – nhập số liệu hóa đơn bằng tay."] = "Could not match line «{0}» to the order automatically – enter the invoice figures by hand.",
        ["Hóa đơn bằng {0} – chỉ nhận hóa đơn VND."] = "The invoice is in {0} – only VND invoices are accepted.",
        ["MST người bán trong tệp ({0}) khác MST của nhà cung cấp ({1})."] = "The seller tax code in the file ({0}) differs from the vendor's tax code ({1}).",
        ["Số liệu đã nhập khác tệp XML: {0}."] = "The figures entered differ from the XML file: {0}.",
        ["Tệp XML không đọc được là hóa đơn điện tử: {0}"] = "The XML file could not be read as an e-invoice: {0}",
        ["Tệp thiếu số hoặc ngày hóa đơn."] = "The file has no invoice number or date.",
        ["ký hiệu {0} ≠ {1} trong tệp"] = "series {0} ≠ {1} in the file", ["ngày {0} ≠ {1} trong tệp"] = "date {0} ≠ {1} in the file",
        ["số hóa đơn {0} ≠ {1} trong tệp"] = "invoice number {0} ≠ {1} in the file", ["thuế GTGT {0} ≠ {1} trong tệp"] = "VAT {0} ≠ {1} in the file",
        ["tiền hàng {0} ≠ {1} trong tệp"] = "goods amount {0} ≠ {1} in the file",
        ["Chứng thư số của người bán đã bị thu hồi."] = "The seller's certificate has been revoked.",
        ["Không tra cứu được tình trạng thu hồi của chứng thư."] = "The certificate's revocation status could not be checked.",
        ["Số hóa đơn (để trống nếu gửi tệp XML)"] = "Invoice number (leave blank when sending an XML file)",
        ["Gửi tệp XML hóa đơn điện tử: hệ thống kiểm chữ ký số, đọc số liệu và ghép với đơn hàng – để trống số hóa đơn để lấy toàn bộ từ tệp. Số liệu nhập tay phải khớp với tệp."] =
            "Send the e-invoice XML file: the system checks the digital signature, reads the figures and matches them to the order – leave the invoice number blank to take everything from the file. Figures typed in must match the file.",

        // Chiết khấu thanh toán sớm trên trang hóa đơn
        ["Chiết khấu thanh toán sớm"] = "Early-payment discount", ["Chưa có điều khoản chiết khấu."] = "No discount terms.", ["Dùng mặc định NCC"] = "Use vendor default",
        ["Hưởng chiết khấu thanh toán sớm"] = "Take the early-payment discount", ["Trừ hóa đơn ghi có của NCC"] = "Deduct vendor credit notes",
        ["hạn thường"] = "normal due", ["không tự đề nghị – tự duyệt thanh toán"] = "cannot request and approve the same payment",
        ["lợi suất năm"] = "annual yield", ["nếu trả trước"] = "if paid by", ["phải chi trước"] = "must pay by",
        ["người duyệt thanh toán không được trực tiếp ghi nhận chi"] = "the payment approver may not record the payment themselves",
        ["người nhận hàng của đơn không được duyệt thanh toán đơn đó"] = "whoever received the order's goods may not approve its payment",
        ["theo mặc định của nhà cung cấp"] = "vendor default", ["Đặt riêng cho hóa đơn"] = "Set for this invoice", ["điều khoản riêng của hóa đơn"] = "invoice-specific terms",
        ["Đã bỏ chiết khấu thanh toán sớm."] = "Early-payment discount removed.",
        ["Đã bỏ chiết khấu; đề nghị quay lại chờ duyệt vì số chi tăng."] = "Discount removed; the request is back awaiting approval because the amount went up.",
        ["Đề nghị này không có chiết khấu có thể bỏ."] = "This request has no discount to remove.",

        // Báo cáo tồn kho ABC / chậm luân chuyển
        ["Tồn kho: ABC và hàng chậm luân chuyển"] = "Inventory: ABC and slow-moving stock",
        ["Phân loại ABC theo giá trị tiêu hao, hàng lâu không xuất / tồn chết, vòng quay tồn kho."] = "ABC classification by consumption value, slow-moving / dead stock, inventory turnover.",
        ["Tồn quá 90 ngày không xuất"] = "Stock not issued for over 90 days",
        ["Tồn chết (trên 365 ngày / chưa từng xuất)"] = "Dead stock (over 365 days / never issued)", ["Vòng quay tồn kho (năm)"] = "Inventory turnover (per year)",
        ["giá trị tiêu hao năm hóa / giá trị tồn"] = "annualised consumption value / stock value", [" giá trị tồn"] = " of stock value", [" mặt hàng"] = " items",
        ["Phân loại ABC theo giá trị tiêu hao"] = "ABC classification by consumption value",
        ["A: các mặt hàng chiếm 80% giá trị tiêu hao trong kỳ, B: 15% tiếp theo, C: còn lại. Hàng nhóm A nên kiểm kê và theo dõi điểm đặt hàng chặt hơn."] =
            "A: items making up 80% of consumption value in the period, B: the next 15%, C: the rest. Count group A more often and watch its reorder points closely.",
        ["Tồn kho theo thời gian không xuất"] = "Stock by time since last issue", ["Thời gian không xuất"] = "Time since last issue",
        ["Hàng chậm luân chuyển (trên 90 ngày không xuất hoặc chưa từng xuất)"] = "Slow-moving stock (not issued for over 90 days or never issued)",
        ["Cân nhắc dừng mua, chuyển sang kho đang dùng, trả nhà cung cấp hoặc thanh lý. «Đủ dùng» tính theo mức tiêu hao bình quân trong kỳ."] =
            "Consider stopping purchases, moving it to a warehouse that uses it, returning it to the vendor or disposing of it. «Days of cover» uses the average consumption in the period.",
        ["Mặt hàng nhóm A"] = "Group A items", ["Giá trị tiêu hao"] = "Consumption value", ["Tỷ trọng tiêu hao"] = "Share of consumption",
        ["Số ngày không xuất"] = "Days since last issue", ["Xuất gần nhất"] = "Last issued",
        ["Chưa từng xuất"] = "Never issued", ["Mới theo dõi"] = "Recently tracked", ["Trong 90 ngày"] = "Within 90 days", ["91–180 ngày"] = "91–180 days",
        ["181–365 ngày"] = "181–365 days", ["Trên 365 ngày"] = "Over 365 days",

        // Ô kho trên bảng điều khiển
        ["Giá trị tồn kho"] = "Stock value", ["Giá trị tồn kho hiện tại theo giá vốn bình quân."] = "Current stock value at moving average cost.",
        ["Số kho × mặt hàng đang dưới điểm đặt hàng lại riêng của kho."] = "Warehouse × item pairs below the warehouse's own reorder point.",
        ["Lô sắp hết hạn (30 ngày)"] = "Lots expiring (30 days)", ["Số lô còn trong kho hết hạn dùng trong 30 ngày tới hoặc đã hết hạn."] = "Lots still in stock that expire within 30 days or have expired.",
        ["Phiếu cấp phát chờ xuất"] = "Stock requests awaiting issue", ["Phiếu yêu cầu cấp phát đã duyệt, chưa xuất kho."] = "Approved stock requests not yet issued."
    };
}
