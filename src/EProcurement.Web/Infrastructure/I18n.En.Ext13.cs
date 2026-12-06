namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: nhập mốc thanh toán, xuất toàn bộ kết quả lọc, đặt lại mật khẩu cổng NCC</summary>
    private static Dictionary<string, string> Ext13() => new(StringComparer.Ordinal)
    {
        ["Mốc thanh toán hợp đồng"] = "Contract payment milestones",
        ["Hợp đồng đã có đợt này – bỏ qua"] = "The contract already has this milestone – skipped",
        ["Xuất toàn bộ kết quả lọc"] = "Export all filtered results",
        ["Xuất Excel toàn bộ kết quả đang lọc (tối đa {0} dòng), không chỉ trang này"] = "Export all filtered results to Excel (up to {0} rows), not just this page",
        ["Đang xuất {0} dòng ra Excel…"] = "Exporting {0} rows to Excel…",
        ["Có {0} dòng khớp bộ lọc nhưng mỗi lần xuất tối đa {1} dòng – thu hẹp bộ lọc để xuất đủ."] = "{0} rows match the filter but each export is limited to {1} rows – narrow the filter to export them all.",
        ["Quay lại danh sách"] = "Back to the list",
        ["Đặt lại mật khẩu"] = "Reset password",
        ["Đặt lại mật khẩu cổng của {0}? Mật khẩu hiện tại sẽ mất hiệu lực."] = "Reset the portal password of {0}? The current password will stop working.",
        ["Mật khẩu tạm của"] = "Temporary password of",
        ["Chỉ hiện một lần. Chuyển cho nhà cung cấp qua kênh an toàn; họ phải đổi mật khẩu ngay khi đăng nhập."] = "Shown only once. Pass it to the vendor through a secure channel; they must change it as soon as they sign in.",
        ["Đã đặt lại mật khẩu cổng cho {0}. Mật khẩu tạm chỉ hiện một lần – chuyển cho NCC qua kênh an toàn; NCC phải đổi ngay khi đăng nhập."] = "Portal password reset for {0}. The temporary password is shown only once – pass it to the vendor securely; they must change it on first sign-in.",
        ["Bạn phải đổi mật khẩu trước khi tiếp tục: mật khẩu vừa được đặt lại hoặc đã quá hạn theo chính sách. Dùng mục «Đổi mật khẩu» bên dưới."] = "You must change your password before continuing: it was just reset or has expired under the policy. Use \"Change password\" below.",
    };
}
