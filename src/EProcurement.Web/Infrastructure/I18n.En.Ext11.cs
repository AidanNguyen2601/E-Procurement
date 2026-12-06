namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch màn hình lịch sử thay đổi từ điển</summary>
    private static Dictionary<string, string> Ext11() => new(StringComparer.Ordinal)
    {
        ["Lịch sử thay đổi từ viết tắt & quy trình"] = "Abbreviations & processes change history",
        ["Lịch sử thay đổi"] = "Change history",
        ["Lịch sử"] = "History",
        ["Loại"] = "Type",
        ["Mã thuật ngữ / khóa quy trình"] = "Term code / process key",
        ["Người sửa, tóm tắt, tên"] = "Editor, summary, name",
        ["Thời gian"] = "Time",
        ["Người thay đổi"] = "Changed by",
        ["Mục"] = "Item",
        ["Thay đổi"] = "Change",
        ["Xem chi tiết"] = "View details",
        ["Trường"] = "Field",
        ["Trước"] = "Before",
        ["Sau"] = "After",
        ["Thêm"] = "Add",
        ["Xóa"] = "Delete",
        ["Sửa"] = "Edit",
        ["Đã đổi sau đó"] = "Changed since",
        ["Khôi phục về trước"] = "Restore previous",
        ["Chưa có thay đổi nào."] = "No changes yet.",
        ["Đưa mục này về trạng thái trước thay đổi đó?"] = "Return this item to the state before that change?",
        ["Đã khôi phục về trạng thái trước thay đổi #{0}."] = "Restored to the state before change #{0}.",
        ["Không tìm thấy dòng lịch sử."] = "History entry not found.",
        ["Nội dung hiện tại đã giống trạng thái đó, không có gì để khôi phục."] = "The current content already matches that state; nothing to restore.",
        ["Nghĩa đầy đủ"] = "Full meaning",
        ["Các bước sử dụng"] = "Usage steps",
        ["Liên kết"] = "Link",
        ["Hiển thị"] = "Visibility",
        ["Tên quy trình"] = "Process name",
    };
}
