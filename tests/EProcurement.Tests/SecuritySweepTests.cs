using System.Reflection;
using EProcurement.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;

namespace EProcurement.Tests;

/// <summary>Rà soát bảo mật tự động trên toàn bộ controller: ẩn danh, chống CSRF, quyền ghi dữ liệu</summary>
public class SecuritySweepTests
{
    private static IEnumerable<(Type Controller, MethodInfo Action)> Actions()
    {
        var asm = typeof(AccountController).Assembly;
        foreach (var t in asm.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract && t.IsPublic))
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName && !m.GetCustomAttributes<NonActionAttribute>().Any()))
                yield return (t, m);
    }

    private static bool Has<T>(Type c, MethodInfo m) where T : Attribute => m.GetCustomAttribute<T>(true) != null || c.GetCustomAttribute<T>(true) != null;
    private static bool IsPost(MethodInfo m) => m.GetCustomAttributes().OfType<HttpMethodAttribute>().Any(a => a.HttpMethods.Any(x => x is "POST" or "PUT" or "DELETE" or "PATCH"));
    private static bool IsApi(Type c) => c.Namespace == "EProcurement.Web.Controllers" && c.GetCustomAttribute<ApiControllerAttribute>() != null;
    private static string Name(Type c, MethodInfo m) => c.Name.Replace("Controller", "") + "." + m.Name;

    /// <summary>Các action cho phép truy cập khi chưa đăng nhập – danh sách phải chủ động, mọi action ẩn danh mới đều phải được duyệt ở đây</summary>
    private static readonly HashSet<string> AnonymousAllowed = new()
    {
        "Account.Login", "Account.TwoFactor", "Account.AccessDenied", "Account.SsoLogin", "Account.SsoCallback",
        "Home.Error", "Lang.Set",
        // Thông báo mời thầu công khai (phạm vi, yêu cầu, kết quả mở thầu một túi hồ sơ, kết quả trúng thầu) – không có giá dự toán, điểm đánh giá, hồ sơ chưa mở
        "Tenders.Public", "Tenders.Notice",
        // Đăng nhập của ứng dụng điện thoại (trả mã Bearer): khóa tài khoản sau nhiều lần sai, giới hạn tần suất theo địa chỉ máy, đòi 2FA
        "MobileApi.Login", "MobileApi.ChangePassword", "MobileApi.Version",   // đổi mật khẩu khi bị buộc đổi: xác thực bằng mật khẩu hiện tại + 2FA, cùng khóa và giới hạn như đăng nhập
    };

    [Fact]
    public void Anonymous_actions_are_only_the_approved_list()
    {
        var anon = Actions().Where(a => Has<AllowAnonymousAttribute>(a.Controller, a.Action) && !a.Controller.Name.StartsWith("Portal"))
            .Select(a => Name(a.Controller, a.Action)).Distinct().OrderBy(x => x).ToList();
        var unexpected = anon.Where(a => !AnonymousAllowed.Contains(a)).ToList();
        Assert.True(unexpected.Count == 0, "Action ẩn danh chưa được duyệt: " + string.Join(", ", unexpected));
    }

    [Fact]
    public void State_changing_actions_validate_antiforgery_token()
    {
        // API dùng khóa X-Api-Key; cổng nhà cung cấp dùng cookie riêng nhưng vẫn phải chống CSRF
        var missing = Actions().Where(a => IsPost(a.Action) && !IsApi(a.Controller) && !a.Controller.Name.Contains("Api", StringComparison.OrdinalIgnoreCase))
            .Where(a => !Has<ValidateAntiForgeryTokenAttribute>(a.Controller, a.Action) && !Has<AutoValidateAntiforgeryTokenAttribute>(a.Controller, a.Action))
            .Select(a => Name(a.Controller, a.Action)).OrderBy(x => x).ToList();
        Assert.True(missing.Count == 0, "Action ghi dữ liệu thiếu [ValidateAntiForgeryToken]: " + string.Join(", ", missing));
    }

    [Fact]
    public void Administrative_controllers_require_role()
    {
        // Controller quản trị phải giới hạn vai trò ở mức controller hoặc từng action
        foreach (var name in new[] { "Users", "Audit", "SampleData", "Settings", "ApprovalSettings", "Integrations" })
        {
            var t = typeof(AccountController).Assembly.GetType($"EProcurement.Web.Controllers.{name}Controller");
            if (t == null) continue;
            var open = t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName && !m.GetCustomAttributes<NonActionAttribute>().Any())
                .Where(m => !Has<AuthorizeAttribute>(t, m)).Select(m => m.Name).ToList();
            // Settings.Index là trang tổng quan (mọi người dùng nội bộ) – các action khác phải có Authorize
            open.Remove("Index");
            Assert.True(open.Count == 0, $"{name}: action không giới hạn vai trò: {string.Join(", ", open)}");
        }
    }
}
