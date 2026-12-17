namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: giá trị tồn kho bình quân, báo cáo xuất kho / tiêu hao theo phòng ban</summary>
    private static Dictionary<string, string> Ext27() => new(StringComparer.Ordinal)
    {
        ["Giá trị tồn"] = "Stock value",
        ["Giá trị tồn (bình quân gia quyền)"] = "Stock value (weighted average)",
        ["Giá trị tồn kho (bình quân)"] = "Stock value (average cost)",
        ["Mặc định: giá tham khảo"] = "Default: reference price",
        ["Đơn giá BQ"] = "Average cost",
        ["Đơn giá không được âm."] = "The unit cost cannot be negative.",
        ["Đơn giá tồn đầu kỳ"] = "Opening unit cost",
        ["Xuất kho & tiêu hao theo phòng ban"] = "Stock issues & consumption by department",
        ["Giá trị hàng xuất kho cho từng phòng ban theo giá vốn bình quân, mặt hàng tiêu hao nhiều, giá trị tồn kho hiện tại."] = "Value of stock issued to each department at average cost, most-consumed items, current stock value.",
        ["Giá trị xuất kho"] = "Value issued",
        ["giá vốn bình quân"] = "average cost",
        ["Lượt xuất"] = "Issues",
        ["Phòng ban nhận hàng"] = "Departments supplied",
        ["Giá trị tồn kho hiện tại"] = "Current stock value",
        ["Tiêu hao theo phòng ban"] = "Consumption by department",
        ["Số mặt hàng"] = "Items",
        ["Mặt hàng tiêu hao nhiều nhất"] = "Most-consumed items",
        ["Số phòng ban"] = "Departments",
        ["Chi tiết theo phòng ban × mặt hàng"] = "Detail by department × item",
        ["Lần xuất gần nhất"] = "Last issued",
        ["Giá trị tồn kho hiện tại theo nhóm hàng"] = "Current stock value by category",
        ["Mặt hàng còn tồn"] = "Items in stock",
        ["(không ghi phòng ban)"] = "(no department)",
        ["Bình quân gia quyền di động theo mặt hàng: nhập theo đơn giá PO trước VAT, tồn đầu kỳ theo đơn giá đầu kỳ (thiếu thì giá tham khảo). Không phụ thuộc kỳ lọc."] = "Moving weighted average per item: receipts at the PO unit price before VAT, opening stock at the opening unit cost (or the reference price). Independent of the report period.",
    };
}
