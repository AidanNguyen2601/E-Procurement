namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: ứng dụng điện thoại – lỗi tự báo về</summary>
    private static Dictionary<string, string> Ext17() => new(StringComparer.Ordinal)
    {
        ["Lỗi ứng dụng điện thoại"] = "Mobile app errors",
        ["Ứng dụng tự gửi khi gặp lỗi không lường trước; lưu trong hệ thống của bạn, không qua dịch vụ ngoài. Không kèm mật khẩu hay nội dung chứng từ."] = "The app sends these when it hits an unexpected error. They are stored in your own system, not with an external service, and never include passwords or document contents.",
        ["Xóa các báo cáo lỗi?"] = "Delete the error reports?",
        ["Xóa báo cáo cũ hơn 30 ngày"] = "Delete reports older than 30 days",
        ["Xóa tất cả"] = "Delete all",
        ["{0} lỗi trong 30 ngày qua."] = "{0} errors in the last 30 days.",
        ["Người dùng"] = "User",
        ["Phiên bản"] = "Version",
        ["Thiết bị"] = "Device",
        ["Lỗi"] = "Error",
        ["Chi tiết"] = "Details",
        ["Chưa có lỗi nào."] = "No errors yet.",
        ["Đã xóa {0} báo cáo."] = "Deleted {0} reports.",
    };
}
