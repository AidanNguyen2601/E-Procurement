using System.Globalization;
using System.Runtime.CompilerServices;

namespace EProcurement.Tests;

/// <summary>
/// Chạy test với culture trung tính như trong Docker / CI (Linux không đặt LANG), để kết quả không phụ thuộc ngôn ngữ của máy:
/// Windows tiếng Anh làm I18n trả câu tiếng Anh và định dạng số / ngày khác đi. Test nào cần ngôn ngữ riêng tự đặt lại.
/// </summary>
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void UseInvariant()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    }
}
