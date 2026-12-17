namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: kho nhận trên đơn hàng, khóa sổ kho, xuất kho theo phiếu trên điện thoại</summary>
    private static Dictionary<string, string> Ext29() => new(StringComparer.Ordinal)
    {
        ["Kho nhận"] = "Receiving warehouse", ["Chưa chỉ định (kho mặc định)"] = "Not set (default warehouse)", ["Chưa chỉ định"] = "Not set", ["Đã lưu kho nhận."] = "Receiving warehouse saved.",
        ["Đơn đã nhận đủ hoặc đã đóng."] = "The order is fully received or closed.",
        ["Kho có tồn ≤ điểm đặt hàng lại riêng của kho. Trừ hàng đang về đúng kho, gợi ý chuyển từ kho đang dư, trừ hàng đang về chưa chỉ định kho; phần còn lại mới đề xuất mua."] = "Warehouses at or below their own reorder point. Orders already due to that warehouse are deducted, then surplus in other warehouses, then orders with no receiving warehouse; only the rest is proposed for purchase.",
        // khóa sổ kho
        ["Khóa sổ kho"] = "Inventory period close", ["Khóa sổ"] = "Close period", ["Khóa đến"] = "Closed through", ["Khóa sổ đến ngày"] = "Closed through", ["Khóa đến hết ngày (cuối tháng)"] = "Close through (month end)",
        ["Kho chưa khóa sổ kỳ nào."] = "No inventory period has been closed.", ["Chưa khóa sổ kỳ nào."] = "No period closed yet.", ["Kho đã khóa sổ đến hết ngày"] = "Inventory is closed through",
        [": không ghi được xuất, nhập, chuyển, kiểm kê, hủy phiếu nhận hay sửa tồn đầu kỳ có ngày trong kỳ đã khóa."] = ": issues, receipts, transfers, stocktakes, receipt cancellations and opening-stock changes dated in a closed period cannot be recorded.",
        ["Khóa sổ kho đến hết tháng đã chọn? Sau đó không ghi được chứng từ kho vào kỳ này."] = "Close inventory through the end of the chosen month? Stock documents can no longer be recorded in that period.",
        ["Khóa sổ kho đến {0}"] = "Inventory closed through {0}", ["Đã khóa sổ kho đến hết ngày {0}. Giá trị tồn: {1} đ."] = "Inventory closed through {0}. Stock value: {1} VND.",
        ["Chỉ khóa sổ theo tháng (ngày cuối tháng)."] = "Periods are closed by month (month-end date).", ["Chỉ khóa được tháng đã kết thúc."] = "Only finished months can be closed.",
        ["Kỳ này đã nằm trong phần đã khóa sổ (đến {0})."] = "This period is already closed (through {0}).", ["Kỳ này đã được mở lại."] = "This period has already been reopened.",
        ["Mở lại"] = "Reopen", ["Đã mở lại"] = "Reopened", ["Đang khóa"] = "Closed", ["Người khóa"] = "Closed by", ["Lý do mở lại"] = "Reason for reopening", ["Nhập lý do mở lại."] = "Enter the reason for reopening.",
        ["Mở lại kỳ gần nhất trước."] = "Reopen the most recent period first.", ["Mở lại kỳ này để sửa chứng từ?"] = "Reopen this period to correct documents?", ["Đã mở lại kỳ đến {0}."] = "Period through {0} reopened.",
        ["BẢNG TỒN KHO KHI KHÓA SỔ"] = "INVENTORY AT PERIOD CLOSE", ["Đến hết ngày"] = "Through", ["Tổng giá trị tồn"] = "Total stock value", ["In"] = "Print",
        ["Kho đã khóa sổ đến hết ngày {0} – không ghi được chứng từ ngày {1}. Kế toán / Giám đốc mở lại kỳ nếu cần sửa."] = "Inventory is closed through {0} – a document dated {1} cannot be recorded. Accounting / the Director can reopen the period if a correction is needed.",
        // lô trên phiếu trả, kiểm kê
        ["\"{0}\": lô đã chọn không còn trong kho xuất trả."] = "\"{0}\": the chosen lot is no longer in the return warehouse.", ["\"{0}\": lô {1} chỉ còn {2} trong kho xuất trả."] = "\"{0}\": lot {1} has only {2} left in the return warehouse.",
        // xuất kho theo phiếu trên điện thoại
        ["Đã xuất kho."] = "Stock issued.",
        // nguồn dữ liệu báo cáo tự dựng
        ["Xuất kho, điều chỉnh, chuyển kho"] = "Stock issues, adjustments, transfers", ["Tồn kho khi khóa sổ"] = "Inventory at period close"
    };
}
