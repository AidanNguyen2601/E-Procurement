using System.Globalization;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EProcurement.Web.Controllers;

/// <summary>Ứng dụng điện thoại gửi Accept-Language: en thì thông báo và nhãn của API trả bằng tiếng Anh (dùng cùng từ điển với web)</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class MobileLanguageAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context) => Apply(context.HttpContext);

    /// <summary>Đặt lại trước khi ghi kết quả: danh sách tính lười (Select) được duyệt lúc tuần tự hóa nên cần đúng ngôn ngữ ở bước này</summary>
    public override void OnResultExecuting(ResultExecutingContext context) => Apply(context.HttpContext);

    private static void Apply(Microsoft.AspNetCore.Http.HttpContext http)
    {
        var header = http.Request.Headers.AcceptLanguage.ToString();
        var english = header.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        CultureInfo.CurrentUICulture = new CultureInfo(english ? "en" : "vi");
    }
}
