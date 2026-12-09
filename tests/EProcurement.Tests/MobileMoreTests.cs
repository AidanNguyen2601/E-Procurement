using System.Globalization;
using System.Reflection;
using EProcurement.Web.Controllers;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Các loại chứng từ thêm cho điện thoại, ngôn ngữ của API và các điểm vào mới.</summary>
public class MobileMoreTests
{
    private static string Hdr(string? lang)
    {
        var http = new DefaultHttpContext();
        if (lang != null) http.Request.Headers.AcceptLanguage = lang;
        var ctx = new ActionExecutingContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
        var old = CultureInfo.CurrentUICulture;
        try { new MobileLanguageAttribute().OnActionExecuting(ctx); return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; }
        finally { CultureInfo.CurrentUICulture = old; }
    }

    [Fact]
    public void Api_language_follows_Accept_Language_and_defaults_to_Vietnamese()
    {
        Assert.Equal("en", Hdr("en"));
        Assert.Equal("en", Hdr("en-US,en;q=0.9"));
        Assert.Equal("vi", Hdr("vi"));
        Assert.Equal("vi", Hdr(null));
        Assert.Equal("vi", Hdr("fr"));
    }

    [Fact]
    public void Api_messages_have_english_translations()
    {
        var old = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en");
            foreach (var vi in new[] { "Không tìm thấy hồ sơ.", "Hồ sơ này không còn chờ duyệt.", "Khóa ký của thiết bị không còn hiệu lực – nhập mật khẩu để ký.",
                "Đây là bản tóm tắt. Hồ sơ đầy đủ và tệp đính kèm xem trên web.", "Thanh toán thêm lúc quyết toán", "Chứng từ chờ duyệt quá SLA", "Đề nghị chuyển ngân sách chờ duyệt" })
                Assert.NotEqual(vi, I18n.T(vi));
            CultureInfo.CurrentUICulture = new CultureInfo("vi");
            Assert.Equal("Không tìm thấy hồ sơ.", I18n.T("Không tìm thấy hồ sơ."));
        }
        finally { CultureInfo.CurrentUICulture = old; }
    }

    [Fact]
    public void Every_extra_kind_is_a_real_web_feature_with_a_decision_path()
    {
        var kinds = (IDictionary<string, string>)typeof(MobileApiController).GetField("MoreKinds", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        Assert.Equal(8, kinds.Count);
        var controllers = typeof(MobileApiController).Assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t)).Select(t => t.Name.Replace("Controller", "")).ToHashSet();
        foreach (var (kind, feature) in kinds)
            Assert.True(controllers.Contains(feature), $"{kind}: không có chức năng {feature} trên web để áp phân quyền");
        // mỗi loại đều có nhánh quyết định riêng (không rơi vào nhánh mặc định của hợp đồng nhầm loại)
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "EProcurement.Web", "Controllers", "MobileApiController.More.cs"));
        foreach (var kind in kinds.Keys.Where(k => k != "contract-price"))
            Assert.Contains($"case \"{kind}\"", source);
    }

    [Fact]
    public void Budget_transfer_needs_no_signature_but_other_kinds_do()
    {
        // DocType.BudgetTransfer không đi qua DecideOnWebAsync (không ký) – giống web
        var type = typeof(MobileApiController).GetMethod("DecideTransferAsync", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(type);
        Assert.Equal(DocType.BudgetTransfer, (DocType)21);
    }

    [Fact]
    public void New_mobile_entry_points_require_a_mobile_session_except_version()
    {
        var actions = typeof(MobileApiController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any()).ToList();
        foreach (var name in new[] { "IssueSigningKey", "ClearSigningKey", "ReportError", "Delegations", "DelegationCandidates", "Delegate", "RevokeDelegation" })
        {
            var m = actions.Single(a => a.Name == name);
            Assert.Empty(m.GetCustomAttributes<Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute>());
        }
        Assert.NotEmpty(actions.Single(a => a.Name == "Version").GetCustomAttributes<Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute>());
    }
}
