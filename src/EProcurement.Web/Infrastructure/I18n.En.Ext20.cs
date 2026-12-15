namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: thêm mặt hàng vào đơn, đổi giá hàng đã nhận / đã có hóa đơn, hóa đơn điều chỉnh tăng</summary>
    private static Dictionary<string, string> Ext20() => new(StringComparer.Ordinal)
    {
        ["Thêm mặt hàng mới (phải trình Giám đốc)"] = "Add new items (needs Director approval)", ["thêm mới"] = "new", ["đã có hóa đơn"] = "invoiced",
        ["Chỉ thêm được hạng mục có trong hợp đồng, theo đúng giá hợp đồng."] = "Only items in the contract can be added, at the contract price.",
        ["Mua trực tiếp: chỉ thêm được hàng có trong PO tham chiếu."] = "Direct purchase: only items on the reference PO can be added.",
        ["Nhu cầu lớn hoặc khác hẳn đơn này nên lập đề nghị mới để được chào giá."] = "For large or unrelated needs, create a new request so that it goes through quotation.",
        ["Giảm số lượng, đổi địa điểm hoặc dời ngày giao khi đơn chưa trễ được áp dụng ngay. Thêm mặt hàng, tăng đơn giá, đổi giá hàng đã nhận, vượt ngưỡng duyệt, vượt ngân sách hoặc lùi ngày của đơn đã trễ phải trình Giám đốc. Sau khi áp dụng, nhà cung cấp phải xác nhận lại."] =
            "Reducing quantities, changing the address or moving the delivery date of an order that is not late takes effect immediately. Adding items, raising prices, repricing received goods, exceeding the approval limit or budget, or postponing a late order need Director approval. Once applied, the vendor must confirm again.",
        ["Đơn đã nhận đủ: chỉ điều chỉnh được đơn giá và phải trình Giám đốc. Hàng đã có hóa đơn thì nhà cung cấp xuất hóa đơn điều chỉnh tăng hoặc ghi có cho phần chênh lệch."] =
            "The order is fully received: only prices can be amended, with Director approval. For invoiced goods the vendor issues a supplementary invoice or a credit note for the difference.",
        ["Đã có hóa đơn: phần chênh lệch xử lý bằng hóa đơn điều chỉnh"] = "Invoiced: the difference is settled with an adjustment invoice", ["Đã nhận hàng: đổi giá phải trình Giám đốc"] = "Received: repricing needs Director approval",
        ["Chỉ điều chỉnh đơn đã gửi NCC."] = "Only orders sent to the vendor can be amended.", ["Điều chỉnh giá"] = "Price adjustment", ["Đã điều chỉnh {0}."] = "{0} amended.",
        ["Đơn theo hợp đồng đã nhận đủ: giá điều chỉnh bằng phụ lục hoặc điều chỉnh giá của hợp đồng."] = "Contract order fully received: change prices through a contract amendment or price adjustment.",
        ["Đơn đã nhận đủ chỉ điều chỉnh được đơn giá."] = "Only prices can be amended on a fully received order.",
        ["\"{0}\": mặt hàng thêm mới cần số lượng và đơn giá lớn hơn 0."] = "\"{0}\": a new item needs a quantity and price greater than 0.",
        ["\"{0}\" đã có trong đơn – sửa số lượng ở dòng đó."] = "\"{0}\" is already on the order – change its quantity instead.",
        ["\"{0}\" không có trong hợp đồng {1} – lập phụ lục hợp đồng trước."] = "\"{0}\" is not in contract {1} – amend the contract first.",
        ["\"{0}\": đơn giá phải đúng giá hợp đồng ({1})."] = "\"{0}\": the price must match the contract price ({1}).",
        ["thêm {0}: SL {1} × {2}"] = "added {0}: qty {1} × {2}", ["Thêm mới: {0} {1} × {2}"] = "New: {0} {1} × {2}",

        ["Hàng đã có hóa đơn giá cũ: nhà cung cấp cần xuất hóa đơn ghi có {0} đ (chưa VAT)."] = "Goods were invoiced at the old price: the vendor needs to issue a credit note of {0} VND (excl. VAT).",
        ["Hàng đã có hóa đơn giá cũ: nhà cung cấp cần xuất hóa đơn điều chỉnh tăng {0} đ (chưa VAT)."] = "Goods were invoiced at the old price: the vendor needs to issue a supplementary invoice of {0} VND (excl. VAT).",
        ["Đơn đã giảm giá sau khi có hóa đơn: chờ nhà cung cấp xuất hóa đơn ghi có {0} đ (chưa VAT)."] = "Price reduced after invoicing: awaiting a vendor credit note of {0} VND (excl. VAT).",
        ["Đơn đã tăng giá sau khi có hóa đơn: chờ nhà cung cấp xuất hóa đơn điều chỉnh tăng {0} đ (chưa VAT)."] = "Price raised after invoicing: awaiting a supplementary vendor invoice of {0} VND (excl. VAT).",
        ["Đơn hàng giảm giá sau khi quý công ty đã xuất hóa đơn. Vui lòng xuất hóa đơn điều chỉnh giảm {0} đ (chưa VAT) và gửi cho kế toán bên mua."] = "The order price was reduced after you invoiced. Please issue a credit note of {0} VND (excl. VAT) and send it to the buyer's accounting team.",
        ["Đơn hàng tăng giá sau khi quý công ty đã xuất hóa đơn. Vui lòng xuất hóa đơn điều chỉnh tăng {0} đ (chưa VAT) và gửi tại đây."] = "The order price was raised after you invoiced. Please issue a supplementary invoice of {0} VND (excl. VAT) and submit it here.",
        ["Ghi nhận hóa đơn ghi có"] = "Record credit note", ["Ghi nhận hóa đơn điều chỉnh tăng"] = "Record supplementary invoice",
        ["Tiền hàng điều chỉnh tăng"] = "Supplementary amount (excl. VAT)", ["Còn phải trả thêm (chưa VAT)"] = "Still payable (excl. VAT)", ["Đã ghi có trước đó"] = "Previously credited", ["Đã có hóa đơn điều chỉnh"] = "Already supplemented",
        ["Đơn hàng không có chênh lệch tăng giá cần xuất hóa đơn điều chỉnh."] = "This order has no price increase to invoice.",
        ["Nhập tiền hàng điều chỉnh tăng lớn hơn 0."] = "Enter a supplementary amount greater than 0.",
        ["Hóa đơn điều chỉnh tăng: đơn hàng đổi giá sau khi đã có hóa đơn. Không có số lượng, chỉ đối chiếu số tiền với chênh lệch giá của đơn."] = "Supplementary invoice: the order was repriced after invoicing. It has no quantities; only the amount is matched against the order's price difference.",
    };
}
