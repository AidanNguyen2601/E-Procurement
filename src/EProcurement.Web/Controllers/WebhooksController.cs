using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Tích hợp hai chiều – chiều ra: đăng ký nhận sự kiện (webhook) ký HMAC, có hàng đợi và thử lại</summary>
[Authorize(Roles = AppRoles.Admin)]
public class WebhooksController : Controller
{
    private readonly EProcDbContext _db; private readonly WebhookService _svc;
    public WebhooksController(EProcDbContext db, WebhookService svc) { _db = db; _svc = svc; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Webhook (tích hợp hệ thống ngoài)";
        ViewBag.Subs = await _db.WebhookSubscriptions.AsNoTracking().OrderBy(s => s.Name).ToListAsync();
        ViewBag.Deliveries = await _db.WebhookDeliveries.AsNoTracking().Include(d => d.Subscription).OrderByDescending(d => d.Id).Take(60).ToListAsync();
        ViewBag.AllowPrivate = _svc.AllowPrivate;
        ViewBag.DocTypes = Enum.GetNames<DocType>();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, string name, string url, List<string>? events)
    {
        var err = string.IsNullOrWhiteSpace(name) ? I18n.T("Nhập tên.") : Webhooks.UrlError(url?.Trim(), _svc.AllowPrivate);
        if (err != null) { TempData["Error"] = err; return RedirectToAction(nameof(Index)); }
        var valid = Enum.GetNames<DocType>().ToHashSet();
        var ev = events == null || events.Count == 0 || events.Contains("*") ? "*" : string.Join(',', events.Where(valid.Contains));
        WebhookSubscription s;
        if (id == 0)
        {
            var secret = Webhooks.NewSecret();
            s = new WebhookSubscription { SecretProtected = _svc.Protect(secret) };
            _db.WebhookSubscriptions.Add(s);
            TempData["Secret"] = secret;
        }
        else s = await _db.WebhookSubscriptions.FindAsync(id) ?? throw new InvalidOperationException();
        s.Name = name.Trim(); s.Url = url!.Trim(); s.Events = ev;
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu webhook {0}.", s.Name);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var s = await _db.WebhookSubscriptions.FindAsync(id); if (s == null) return NotFound();
        s.IsActive = !s.IsActive; if (s.IsActive) s.ConsecutiveFailures = 0;
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RotateSecret(int id)
    {
        var s = await _db.WebhookSubscriptions.FindAsync(id); if (s == null) return NotFound();
        var secret = Webhooks.NewSecret(); s.SecretProtected = _svc.Protect(secret);
        await _db.SaveChangesAsync(); TempData["Secret"] = secret;
        TempData["Success"] = I18n.T("Đã đổi khóa ký của {0}. Cập nhật khóa mới ở hệ thống nhận.", s.Name);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var s = await _db.WebhookSubscriptions.FindAsync(id); if (s == null) return NotFound();
        _db.WebhookDeliveries.RemoveRange(_db.WebhookDeliveries.Where(d => d.SubscriptionId == id));
        _db.WebhookSubscriptions.Remove(s); await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xóa webhook {0}.", s.Name);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Gửi thử một sự kiện "ping" ngay lập tức để kiểm tra đường truyền và chữ ký</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Test(int id, CancellationToken ct)
    {
        var s = await _db.WebhookSubscriptions.FindAsync(id); if (s == null) return NotFound();
        var eid = Guid.NewGuid();
        var d = new WebhookDelivery { Subscription = s, SubscriptionId = id, EventId = eid, DocType = "Ping", Action = "ping", Payload = Webhooks.Payload(eid, "Ping", 0, "ping", User.Identity?.Name, DateTime.Now) };
        _db.WebhookDeliveries.Add(d);
        await _svc.SendAsync(d, ct);
        d.Status = d.Status == WebhookStatus.Sent ? WebhookStatus.Sent : WebhookStatus.Failed; // sự kiện thử không thử lại
        await _db.SaveChangesAsync(ct);
        if (d.Status == WebhookStatus.Sent) TempData["Success"] = I18n.T("Gửi thử thành công (HTTP {0}).", d.LastHttpStatus ?? 0);
        else TempData["Error"] = I18n.T("Gửi thử thất bại: {0}", d.LastError ?? "");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Retry(long id)
    {
        var d = await _db.WebhookDeliveries.FindAsync(id); if (d == null) return NotFound();
        if (d.Status == WebhookStatus.Failed) { d.Status = WebhookStatus.Pending; d.Attempts = 0; d.NextAttemptAt = DateTime.Now; await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }
}
