using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Thao tác ghi của ứng dụng điện thoại có thể được gửi lại (mất mạng giữa chừng, hàng chờ gửi khi có mạng). Ứng dụng gửi kèm
/// header «Idempotency-Key»; lần đầu xử lý bình thường và lưu kết quả, các lần sau cùng mã trả lại đúng kết quả đó mà không làm lại.
/// Lỗi 5xx không được lưu (cho phép thử lại). Kết quả giữ 30 ngày.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class IdempotentAttribute : Attribute, IAsyncActionFilter
{
    public const string Header = "Idempotency-Key";
    public static readonly TimeSpan Keep = TimeSpan.FromDays(30);

    public async Task OnActionExecutionAsync(ActionExecutingContext ctx, ActionExecutionDelegate next)
    {
        var key = ctx.HttpContext.Request.Headers[Header].ToString().Trim();
        if (key.Length is 0 or > 64 || !int.TryParse(ctx.HttpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var user)) { await next(); return; }
        var db = ctx.HttpContext.RequestServices.GetRequiredService<EProcDbContext>();
        var path = ctx.HttpContext.Request.Path.ToString();
        var done = await db.MobileRequestLogs.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user && x.Key == key);
        if (done != null)
        {
            if (!string.Equals(done.Path, path, StringComparison.OrdinalIgnoreCase)) { ctx.Result = new ObjectResult(new { error = I18n.T("Mã thao tác đã dùng cho việc khác.") }) { StatusCode = 422 }; return; }
            ctx.HttpContext.Response.Headers["Idempotent-Replay"] = "true";
            ctx.Result = new ContentResult { StatusCode = done.Status, ContentType = "application/json; charset=utf-8", Content = done.Response ?? "{}" };
            return;
        }
        var executed = await next();
        if (executed.Exception != null && !executed.ExceptionHandled) return;
        var (status, body) = executed.Result switch
        {
            ObjectResult o => (o.StatusCode ?? 200, JsonSerializer.Serialize(o.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web))),
            StatusCodeResult s => (s.StatusCode, "{}"),
            _ => (0, (string?)null)
        };
        if (status is 0 or >= 500) return;
        db.ChangeTracker.Clear();   // chỉ lưu nhật ký, không lưu thay đổi dở của action (đã lưu hoặc đã bỏ)
        db.MobileRequestLogs.Add(new MobileRequestLog { UserId = user, Key = key, Path = path[..Math.Min(200, path.Length)], Status = status, Response = body });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); }   // cùng mã gửi đồng thời: bản kia đã lưu
    }
}
