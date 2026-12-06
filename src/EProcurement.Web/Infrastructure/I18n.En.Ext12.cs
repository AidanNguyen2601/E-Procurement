namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: nhập Excel mở rộng, mật khẩu hết hạn / buộc đổi</summary>
    private static Dictionary<string, string> Ext12() => new(StringComparer.Ordinal)
    {
        ["Hợp đồng đang thực hiện"] = "Contracts in progress",
        ["Đơn mua hàng đang mở"] = "Open purchase orders",
        ["Tồn kho đầu kỳ"] = "Opening stock",
        ["Chỉ Quản trị / Giám đốc nhập loại dữ liệu này (đi thẳng vào trạng thái đang thực hiện, không qua duyệt)."] = "Only Administrators / Directors can import this type (it goes straight to in-progress, without approval).",
        ["Số hợp đồng đã có – bỏ qua"] = "Contract number already exists – skipped",
        ["Số PO đã có – bỏ qua"] = "PO number already exists – skipped",
        ["Mặt hàng đã được theo dõi tồn kho – bỏ qua (sửa tại màn Tồn kho)"] = "Item is already tracked in stock – skipped (edit it in Inventory)",
        ["Tồn đầu kỳ {0}"] = "Opening stock {0}",
        ["Bạn phải đổi mật khẩu trước khi tiếp tục: mật khẩu vừa được quản trị đặt lại, hoặc đã quá hạn theo chính sách."] = "You must change your password before continuing: it was just reset by an administrator, or it has expired under the policy.",
        ["Bắt đổi mật khẩu ở lần đăng nhập tới"] = "Require password change at next sign-in",
        ["Tự bật khi quản trị đặt hoặc đặt lại mật khẩu (theo chính sách bảo mật)."] = "Turned on automatically when an administrator sets or resets the password (per the security policy).",
        ["Mật khẩu"] = "Password",
        ["Hết hạn sau (ngày)"] = "Expires after (days)",
        ["Bắt đổi mật khẩu ngay khi quản trị đặt hoặc đặt lại mật khẩu cho người dùng"] = "Require a password change as soon as an administrator sets or resets a user's password",
        ["Đã bắt {0} người dùng đổi mật khẩu ở lần truy cập tới."] = "{0} users will have to change their password on their next visit.",
        ["Bắt mọi người dùng khác đổi mật khẩu ngay"] = "Force all other users to change their password now",
        ["Bắt mọi người dùng khác đổi mật khẩu ở lần truy cập tới?"] = "Force all other users to change their password on their next visit?",
        ["Cảnh báo ngân sách chỉ hiển thị cho {0} đề nghị đầu; các đề nghị còn lại vẫn được kiểm tra khi mở chi tiết hoặc duyệt."] = "Budget warnings are shown for the first {0} requests only; the rest are still checked when opened or approved.",
    };
}
