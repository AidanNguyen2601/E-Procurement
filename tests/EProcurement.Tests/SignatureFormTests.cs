using System.Reflection;
using System.Text.RegularExpressions;
using EProcurement.Web.Controllers;
using EProcurement.Web.Infrastructure;

namespace EProcurement.Tests;

/// <summary>site.js tự thêm ô mật khẩu ký vào form theo tên action. Action cần ký mà không khớp thì trên web không bao giờ duyệt được.</summary>
public class SignatureFormTests
{
    [Fact]
    public void Every_signed_action_gets_the_password_field_on_the_web()
    {
        var js = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "EProcurement.Web", "wwwroot", "js", "site.js"));
        var m = Regex.Match(js, @"if \(!/(?<p>.+?)/\.test\(action\)");
        Assert.True(m.Success, "Không thấy biểu thức chọn form cần ký trong site.js");
        var pattern = m.Groups["p"].Value.Replace(@"\/", "/");
        var actions = typeof(AccountController).Assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(a => a.GetCustomAttribute<RequireSignatureAttribute>() != null).Select(a => a.Name).Distinct().ToList();
        Assert.True(actions.Count >= 8);
        Assert.All(actions, a => Assert.Matches(pattern, $"/X/{a}/12"));
    }
}
