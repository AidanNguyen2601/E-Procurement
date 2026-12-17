namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: bút toán kho, ngân sách hàng xuất kho, báo cáo gửi email theo ngôn ngữ, thao tác điện thoại gửi lại</summary>
    private static Dictionary<string, string> Ext30() => new(StringComparer.Ordinal)
    {
        ["Chi phí xuất kho"] = "Stock issue expense", ["Kiểm kê thiếu"] = "Stocktake shortage", ["Kiểm kê thừa"] = "Stocktake surplus", ["Xuất kho / kiểm kê"] = "Stock issues / stocktakes",
        ["Chi phí xuất kho theo phòng ban (mỗi dòng: TÊN PHÒNG BAN=TÀI KHOẢN, ví dụ Phân xưởng 1=6272)"] = "Stock issue expense by department (one per line: DEPARTMENT NAME=ACCOUNT, e.g. Workshop 1=6272)",
        ["{0} phát sinh kho trong kỳ chưa khóa sổ nên chưa xuất (giá vốn chưa chốt). Khóa sổ kho ở Tồn kho → Khóa sổ kho rồi xuất ở đợt sau."] = "{0} stock movements in this range are in a period that is not closed, so they were not exported (cost not final). Close the inventory period under Stock → Inventory period close, then export in a later batch.",
        ["Đã xuất kho"] = "Issued from stock",
        ["Không duyệt được – vượt / chưa có ngân sách: "] = "Cannot approve – over budget / no budget: ",
        ["Phiếu vượt / chưa có ngân sách – nhập ý kiến (lý do chấp thuận) khi duyệt. "] = "The request is over budget / has no budget – enter a comment (reason for approval) when approving. ",
        ["Ngôn ngữ thư"] = "Email language", ["{0} đến {1}"] = "{0} to {1}", ["Từ {0} đến {1}"] = "From {0} to {1}", ["Phòng ban:"] = "Department:", ["Nhóm hàng:"] = "Category:", ["NCC:"] = "Supplier:",
        ["(gồm {0} đơn vị cấp dưới)"] = "(including {0} sub-units)", ["Chỉ tiêu"] = "Indicator", ["Hiển thị {0}/{1} dòng đầu."] = "Showing the first {0} of {1} rows.",
        ["Xem đầy đủ trong tệp Excel đính kèm."] = "See the attached Excel file for everything.", ["Mở báo cáo trên hệ thống"] = "Open the report in the system",
        ["Email gửi theo đăng ký báo cáo định kỳ; thay đổi hoặc hủy ở Báo cáo → Báo cáo gửi email."] = "Sent under a scheduled report subscription; change or cancel it under Reports → Report emails.",
        ["Mã thao tác đã dùng cho việc khác."] = "This action key was already used for something else.",
        ["Mã vạch GS1"] = "GS1 barcode"
    };
}
