using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Dùng lại nguyên action của web cho ứng dụng điện thoại, để quy tắc nghiệp vụ chỉ nằm một chỗ.
/// Gọi trực tiếp phương thức nên các bộ lọc MVC KHÔNG chạy: nơi gọi phải tự kiểm vai trò, phân quyền chức năng và chữ ký.
/// </summary>
public partial class MobileApiController
{
    private sealed class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private T Web<T>() where T : ProcControllerBase
    {
        var c = ActivatorUtilities.CreateInstance<T>(HttpContext.RequestServices);
        // ModelState riêng, cùng HttpContext (cùng người dùng, cùng pháp nhân, cùng DbContext)
        c.ControllerContext = new ControllerContext { HttpContext = HttpContext, RouteData = RouteData, ActionDescriptor = ControllerContext.ActionDescriptor };
        c.TempData = new TempDataDictionary(HttpContext, new NoTempData());
        return c;
    }

    /// <summary>Ký → gọi action duyệt của web → lưu chữ ký → thông báo</summary>
    private async Task<IActionResult> DecideOnWebAsync<T>(DocType type, int id, MobileDecision m, Func<T, Task<IActionResult>> action) where T : ProcControllerBase
    {
        if (_settings.RequireSignature && await SignaturePassword.CheckAsync(_db, _hasher, Me, m.Password) is string sign) return Fail(400, sign);
        var web = Web<T>();
        try { await action(web); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Chứng từ vừa được người khác xử lý – tải lại rồi thử lại."); }
        if (web.TempData["Error"] is string error) return Fail(400, error);
        if (!web.HasSavedLog) return Fail(409, "Hồ sơ này không còn chờ duyệt.");
        if (_settings.RequireSignature)
            await Service<SignatureService>().SignAsync(type, id, Me, SignaturePassword.Label(m.Approve, type), HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
        await web.PublishEventsAsync();
        return Ok(new { message = web.TempData["Success"] as string ?? "Đã ghi nhận." });
    }
}
