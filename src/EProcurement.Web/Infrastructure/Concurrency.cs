using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Kiểm soát ghi đồng thời (optimistic concurrency): chứng từ chính có cột rowversion. Form sửa gửi kèm <c>RowVersion</c> đã tải lúc mở;
/// khi lưu, nếu bản ghi đã bị người khác sửa thì ném DbUpdateConcurrencyException thay vì ghi đè âm thầm.
/// </summary>
public static class Concurrency
{
    public static string? Token(IVersioned? e) => e?.RowVersion == null ? null : Convert.ToBase64String(e.RowVersion);

    public static byte[]? Parse(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try { return Convert.FromBase64String(token.Trim()); } catch (FormatException) { return null; }
    }

    /// <summary>Áp token từ form vào thực thể đang theo dõi (đặt giá trị gốc) – dùng khi không muốn dựa vào interceptor</summary>
    public static void Apply(DbContext db, IVersioned entity, string? token)
    {
        var bytes = Parse(token);
        if (bytes != null) db.Entry(entity).Property(nameof(IVersioned.RowVersion)).OriginalValue = bytes;
    }
}

/// <summary>Gắn RowVersion gửi từ form sửa vào thực thể có cùng Id đang được cập nhật (một nơi, không phải sửa từng controller)</summary>
public class ConcurrencyInterceptor : SaveChangesInterceptor
{
    private readonly IHttpContextAccessor _http;
    public ConcurrencyInterceptor(IHttpContextAccessor http) => _http = http;

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> r) { Apply(e.Context); return r; }
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> r, CancellationToken ct = default) { Apply(e.Context); return new(r); }

    public void Apply(DbContext? db)
    {
        var req = _http.HttpContext?.Request;
        if (db == null || req == null || !HttpMethods.IsPost(req.Method) || !req.HasFormContentType) return;
        var token = Concurrency.Parse(req.Form["RowVersion"].ToString());
        if (token == null || !int.TryParse(req.Form["Id"].ToString(), out var id) || id <= 0) return;
        // Mỗi yêu cầu chỉ áp một lần: thao tác lưu hai lần ("Lưu & gửi duyệt") thì lần sau phải dùng phiên bản vừa lưu, không phải bản cũ trên form
        if (_http.HttpContext!.Items.ContainsKey(AppliedKey)) return;
        foreach (var entry in db.ChangeTracker.Entries().Where(x => x.State == EntityState.Modified && x.Entity is IVersioned))
            if (entry.Property("Id").CurrentValue is int cur && cur == id) { entry.Property(nameof(IVersioned.RowVersion)).OriginalValue = token; _http.HttpContext.Items[AppliedKey] = true; break; }
    }
    private const string AppliedKey = "eproc.rowversion-applied";
}

/// <summary>Xung đột ghi đồng thời → thông báo dễ hiểu và quay lại trang trước (API: 409)</summary>
public class ConcurrencyExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext ctx)
    {
        if (ctx.Exception is not DbUpdateConcurrencyException) return;
        var path = ctx.HttpContext.Request.Path;
        if (path.StartsWithSegments("/api"))
        {
            ctx.Result = new ObjectResult(new { error = "conflict", message = I18n.T("Dữ liệu đã bị người khác thay đổi – tải lại rồi thử lại.") }) { StatusCode = StatusCodes.Status409Conflict };
        }
        else
        {
            var tempData = ctx.HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory>().GetTempData(ctx.HttpContext);
            tempData["Error"] = I18n.T("Chứng từ vừa được người khác cập nhật nên thay đổi của bạn chưa được lưu. Tải lại trang để xem bản mới nhất rồi thực hiện lại.");
            var back = ctx.HttpContext.Request.Headers.Referer.ToString();
            ctx.Result = new LocalRedirectResult(Uri.TryCreate(back, UriKind.Absolute, out var u) && u.Host == ctx.HttpContext.Request.Host.Host ? u.PathAndQuery : "/");
        }
        var log = ctx.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Concurrency");
        log.LogWarning("Xung đột ghi đồng thời tại {Path} ({User})", path, ctx.HttpContext.User.Identity?.Name);
        ctx.ExceptionHandled = true;
    }
}
