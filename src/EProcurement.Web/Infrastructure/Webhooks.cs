using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc thuần của webhook gửi ra: ký, kiểm tra URL (chống SSRF), lọc sự kiện, lịch thử lại</summary>
public static class Webhooks
{
    public const int MaxAttempts = 6;

    /// <summary>Chữ ký: HMAC-SHA256 của "{timestamp}.{body}" – người nhận chống phát lại bằng timestamp</summary>
    public static string Sign(string secret, long timestamp, string body)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return "sha256=" + Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
    }

    public static string NewSecret() => "whsec_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    public static bool IsPrivate(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || (ip.GetAddressBytes()[0] & 0xFE) == 0xFC;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 127 || b[0] == 0 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127) || b[0] >= 224;
    }

    /// <summary>Cú pháp URL: bắt buộc https (http chỉ khi cho phép mạng nội bộ), không có thông tin đăng nhập trong URL</summary>
    public static string? UrlError(string? url, bool allowPrivate)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return I18n.T("URL không hợp lệ.");
        if (u.Scheme != "https" && !(allowPrivate && u.Scheme == "http")) return I18n.T("URL phải dùng https.");
        if (!string.IsNullOrEmpty(u.UserInfo)) return I18n.T("URL không được chứa tên đăng nhập / mật khẩu.");
        if (!allowPrivate && IPAddress.TryParse(u.Host, out var ip) && IsPrivate(ip)) return I18n.T("Không cho phép địa chỉ mạng nội bộ.");
        if (!allowPrivate && (u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)))
            return I18n.T("Không cho phép địa chỉ mạng nội bộ.");
        return null;
    }

    /// <summary>Kiểm tra lại sau khi phân giải DNS (chống tên miền trỏ vào IP nội bộ)</summary>
    public static async Task<string?> ResolveErrorAsync(string url, bool allowPrivate, CancellationToken ct)
    {
        if (allowPrivate) return null;
        try
        {
            var host = new Uri(url).Host;
            foreach (var ip in await Dns.GetHostAddressesAsync(host, ct)) if (IsPrivate(ip)) return I18n.T("Tên miền trỏ vào địa chỉ nội bộ.");
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return I18n.T("Không phân giải được tên miền."); }
    }

    public static bool Matches(string? events, string docType)
    {
        if (string.IsNullOrWhiteSpace(events) || events.Trim() == "*") return true;
        return events.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(docType, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Thử lại sau 1, 5, 15, 60, 240 phút</summary>
    public static TimeSpan Backoff(int attempts) => attempts switch { <= 1 => TimeSpan.FromMinutes(1), 2 => TimeSpan.FromMinutes(5), 3 => TimeSpan.FromMinutes(15), 4 => TimeSpan.FromHours(1), _ => TimeSpan.FromHours(4) };

    public static string Payload(Guid eventId, string docType, int docId, string action, string? actor, DateTime at) =>
        JsonSerializer.Serialize(new { id = eventId, type = "document.action", occurredAt = at.ToString("o"), document = new { type = docType, id = docId }, action, actor });
}

public class WebhookService
{
    private const string CursorKey = "webhook.cursor";
    private readonly EProcDbContext _db; private readonly IDataProtector _p; private readonly IHttpClientFactory _http; private readonly IConfiguration _cfg;
    public WebhookService(EProcDbContext db, IDataProtectionProvider dp, IHttpClientFactory http, IConfiguration cfg)
    { _db = db; _p = dp.CreateProtector("EProc.Webhook.v1"); _http = http; _cfg = cfg; }

    public bool AllowPrivate => _cfg.GetValue("Webhooks:AllowPrivateNetworks", false);
    public string Protect(string secret) => _p.Protect(secret);
    private string? Unprotect(string s) { try { return _p.Unprotect(s); } catch { return null; } }

    /// <summary>Biến các dòng nhật ký phê duyệt mới thành sự kiện chờ gửi (lần đầu: chỉ lấy từ thời điểm này, không gửi lại lịch sử)</summary>
    public async Task<int> EnqueueNewAsync()
    {
        var cur = await _db.AppSettings.FindAsync(CursorKey);
        if (cur == null)
        {
            _db.AppSettings.Add(new AppSetting { Key = CursorKey, Value = (await _db.ApprovalHistories.MaxAsync(h => (int?)h.Id) ?? 0).ToString(), UpdatedAt = DateTime.Now });
            await _db.SaveChangesAsync(); return 0;
        }
        var last = int.TryParse(cur.Value, out var n) ? n : 0;
        var subs = await _db.WebhookSubscriptions.Where(s => s.IsActive).ToListAsync();
        var items = await _db.ApprovalHistories.AsNoTracking().Include(h => h.User).Where(h => h.Id > last).OrderBy(h => h.Id).Take(500).ToListAsync();
        if (items.Count == 0) return 0;
        var made = 0;
        foreach (var h in items)
            foreach (var s in subs.Where(s => Webhooks.Matches(s.Events, h.DocumentType.ToString())))
            {
                var id = Guid.NewGuid();
                _db.WebhookDeliveries.Add(new WebhookDelivery
                {
                    SubscriptionId = s.Id, EventId = id, DocType = h.DocumentType.ToString(), DocId = h.DocumentId, Action = h.Action.Length > 120 ? h.Action[..120] : h.Action,
                    Payload = Webhooks.Payload(id, h.DocumentType.ToString(), h.DocumentId, h.Action, h.User?.Username, h.CreatedAt)
                }); made++;
            }
        cur.Value = items[^1].Id.ToString(); cur.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return made;
    }

    /// <summary>Gửi các sự kiện đến hạn; thất bại → thử lại theo lịch, sau 6 lần: đánh dấu thất bại; 10 lần lỗi liên tiếp → tạm ngưng đăng ký</summary>
    public async Task<int> DeliverDueAsync(CancellationToken ct)
    {
        var now = DateTime.Now;
        var due = await _db.WebhookDeliveries.Include(d => d.Subscription).Where(d => d.Status == WebhookStatus.Pending && d.NextAttemptAt <= now && d.Subscription!.IsActive).OrderBy(d => d.Id).Take(50).ToListAsync(ct);
        foreach (var d in due) await SendAsync(d, ct);
        if (due.Count > 0) await _db.SaveChangesAsync(ct);
        return due.Count;
    }

    public async Task SendAsync(WebhookDelivery d, CancellationToken ct)
    {
        var s = d.Subscription!; d.Attempts++;
        var secret = Unprotect(s.SecretProtected);
        var err = Webhooks.UrlError(s.Url, AllowPrivate) ?? await Webhooks.ResolveErrorAsync(s.Url, AllowPrivate, ct);
        if (secret == null) err = I18n.T("Không giải mã được khóa ký.");
        int? code = null;
        if (err == null)
        {
            try
            {
                var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                using var req = new HttpRequestMessage(HttpMethod.Post, s.Url) { Content = new StringContent(d.Payload, Encoding.UTF8, "application/json") };
                req.Headers.Add("X-EProc-Event", d.EventId.ToString()); req.Headers.Add("X-EProc-Timestamp", ts.ToString());
                req.Headers.Add("X-EProc-Signature", Webhooks.Sign(secret!, ts, d.Payload));
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(10));
                using var res = await _http.CreateClient("webhooks").SendAsync(req, cts.Token);
                code = (int)res.StatusCode;
                if (!res.IsSuccessStatusCode) err = "HTTP " + code;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { err = ex.GetType().Name + ": " + ex.Message; }
        }
        d.LastHttpStatus = code; d.LastError = err == null ? null : (err.Length > 480 ? err[..480] : err);
        if (err == null) { d.Status = WebhookStatus.Sent; d.SentAt = DateTime.Now; s.ConsecutiveFailures = 0; s.LastSuccessAt = DateTime.Now; }
        else
        {
            s.ConsecutiveFailures++;
            if (d.Attempts >= Webhooks.MaxAttempts) d.Status = WebhookStatus.Failed; else d.NextAttemptAt = DateTime.Now + Webhooks.Backoff(d.Attempts);
            if (s.ConsecutiveFailures >= 10) s.IsActive = false;
        }
    }
}

public class WebhookWorker : BackgroundService
{
    private readonly IServiceProvider _sp; private readonly ILogger<WebhookWorker> _log;
    public WebhookWorker(IServiceProvider sp, ILogger<WebhookWorker> log) { _sp = sp; _log = log; }
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stop);
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = _sp.CreateScope();
                var svc = scope.ServiceProvider.GetRequiredService<WebhookService>();
                var q = await svc.EnqueueNewAsync(); var s = await svc.DeliverDueAsync(stop);
                if (q + s > 0) _log.LogInformation("Webhook: {Queued} sự kiện mới, {Sent} lượt gửi", q, s);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "Webhook lỗi"); }
            await Task.Delay(TimeSpan.FromSeconds(15), stop);
        }
    }
}
