using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public class ZaloMap { public string Username { get; set; } = ""; public string ZaloUserId { get; set; } = ""; }

/// <summary>Cấu hình kênh thông báo ngoài. Địa chỉ webhook Teams và token Zalo được mã hóa (Data Protection) trước khi lưu.</summary>
public class ChannelSettings
{
    public string BaseUrl { get; set; } = "";
    public bool TeamsEnabled { get; set; }
    public string TeamsUrlProtected { get; set; } = "";
    public bool ZaloEnabled { get; set; }
    public string ZaloTokenProtected { get; set; } = "";
    /// <summary>Chỉ đẩy ra kênh ngoài thông báo "Cần xử lý" và "Cảnh báo" (mặc định); bật để đẩy cả "Nhắc hạn"</summary>
    public bool IncludeReminders { get; set; }
    public List<ZaloMap> ZaloUsers { get; set; } = new();
}

public static class Channels
{
    public static readonly string[] TeamsHostSuffixes = { ".webhook.office.com", ".logic.azure.com", ".powerplatform.com", ".office.com" };

    /// <summary>Địa chỉ Teams phải là https và thuộc tên miền của Microsoft (Workflows / Incoming Webhook) – tránh dùng làm cổng gửi tới nơi khác</summary>
    public static string? TeamsUrlError(string? url, bool allowAnyHost)
    {
        var e = Webhooks.UrlError(url, allowAnyHost); if (e != null) return e;
        if (allowAnyHost) return null;
        var host = new Uri(url!).Host.ToLowerInvariant();
        return TeamsHostSuffixes.Any(s => host.EndsWith(s)) ? null : I18n.T("Địa chỉ Teams phải thuộc tên miền Microsoft (webhook.office.com, logic.azure.com, powerplatform.com).");
    }

    public static bool Wanted(NotificationKind k, ChannelSettings s) => k is NotificationKind.Action or NotificationKind.Warning || (s.IncludeReminders && k == NotificationKind.Reminder);

    public static string Text(string title, string? message) => string.IsNullOrWhiteSpace(message) ? title : title + "\n" + message;

    /// <summary>Thẻ Adaptive Card cho Teams (Workflows / Incoming Webhook)</summary>
    public static string TeamsPayload(string title, string? message, string? link, bool warning)
    {
        var body = new List<object> { new { type = "TextBlock", text = title, weight = "Bolder", size = "Medium", wrap = true, color = warning ? "Attention" : "Default" } };
        if (!string.IsNullOrWhiteSpace(message)) body.Add(new { type = "TextBlock", text = message, wrap = true, isSubtle = true });
        var card = new Dictionary<string, object?> { ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json", ["type"] = "AdaptiveCard", ["version"] = "1.4", ["body"] = body };
        if (link != null) card["actions"] = new object[] { new { type = "Action.OpenUrl", title = "Mở trong E-Procurement", url = link } };
        return JsonSerializer.Serialize(new { type = "message", attachments = new[] { new { contentType = "application/vnd.microsoft.card.adaptive", contentUrl = (string?)null, content = card } } });
    }

    public static string ZaloPayload(string userId, string text) =>
        JsonSerializer.Serialize(new { recipient = new { user_id = userId }, message = new { text = text.Length > 1900 ? text[..1900] : text } });

    /// <summary>Zalo trả HTTP 200 kèm {"error":0} khi thành công; mã lỗi khác 0 là thất bại (VD token hết hạn)</summary>
    public static string? ZaloError(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            var err = d.RootElement.TryGetProperty("error", out var e) && e.TryGetInt32(out var n) ? n : -1;
            if (err == 0) return null;
            var msg = d.RootElement.TryGetProperty("message", out var m) ? m.GetString() : null;
            return $"Zalo {err}: {msg}";
        }
        catch (JsonException) { return "Zalo: phản hồi không hợp lệ"; }
    }

    public static string? Link(string? baseUrl, string? url)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(url)) return null;
        return Uri.TryCreate(baseUrl.TrimEnd('/') + (url.StartsWith('/') ? url : "/" + url), UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http") ? u.ToString() : null;
    }
}

public class ChannelService
{
    public const string CursorKey = "channels.cursor";
    private readonly EProcDbContext _db; private readonly SettingsStore _store; private readonly IDataProtector _p; private readonly IHttpClientFactory _http; private readonly IConfiguration _cfg;
    public ChannelService(EProcDbContext db, SettingsStore store, IDataProtectionProvider dp, IHttpClientFactory http, IConfiguration cfg)
    { _db = db; _store = store; _p = dp.CreateProtector("EProc.Channels.v1"); _http = http; _cfg = cfg; }

    public bool AllowAnyHost => _cfg.GetValue("Channels:AllowAnyHost", false);
    public string Protect(string s) => _p.Protect(s);
    public string? Unprotect(string s) { try { return string.IsNullOrEmpty(s) ? null : _p.Unprotect(s); } catch { return null; } }
    public Task<ChannelSettings> SettingsAsync() => _store.GetAsync(SettingsStore.Channels, () => new ChannelSettings());

    private async Task LogAsync(string channel, string? to, string title, string? error, int? nid)
    {
        _db.ChannelLogs.Add(new ChannelLog { Channel = channel, Recipient = to, Title = title.Length > 200 ? title[..199] + "…" : title, Success = error == null, Error = error?.Length > 480 ? error[..480] : error, NotificationId = nid });
        await Task.CompletedTask;
    }

    public async Task<string?> SendTeamsAsync(ChannelSettings s, string title, string? message, string? url, bool warning, CancellationToken ct)
    {
        var target = Unprotect(s.TeamsUrlProtected);
        var err = target == null ? I18n.T("Chưa cấu hình địa chỉ webhook Teams.") : Channels.TeamsUrlError(target, AllowAnyHost) ?? await Webhooks.ResolveErrorAsync(target, AllowAnyHost, ct);
        if (err != null) return err;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, target) { Content = new StringContent(Channels.TeamsPayload(title, message, Channels.Link(s.BaseUrl, url), warning), Encoding.UTF8, "application/json") };
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(15));
            using var res = await _http.CreateClient("webhooks").SendAsync(req, cts.Token);
            return res.IsSuccessStatusCode ? null : "HTTP " + (int)res.StatusCode;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { return ex.GetType().Name + ": " + ex.Message; }
    }

    public async Task<string?> SendZaloAsync(ChannelSettings s, string zaloUserId, string text, CancellationToken ct)
    {
        var token = Unprotect(s.ZaloTokenProtected);
        if (token == null) return I18n.T("Chưa cấu hình token Zalo OA.");
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://openapi.zalo.me/v3.0/oa/message/cs") { Content = new StringContent(Channels.ZaloPayload(zaloUserId, text), Encoding.UTF8, "application/json") };
            req.Headers.Add("access_token", token);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(15));
            using var res = await _http.CreateClient("webhooks").SendAsync(req, cts.Token);
            var body = await res.Content.ReadAsStringAsync(cts.Token);
            return res.IsSuccessStatusCode ? Channels.ZaloError(body) : "HTTP " + (int)res.StatusCode;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { return ex.GetType().Name + ": " + ex.Message; }
    }

    /// <summary>Đẩy các thông báo mới (từ lần quét trước) ra Teams / Zalo. Lần đầu chỉ ghi nhận mốc, không gửi lại lịch sử.</summary>
    public async Task<int> PushNewAsync(CancellationToken ct)
    {
        var s = await SettingsAsync();
        var cur = await _db.AppSettings.FindAsync(new object[] { CursorKey }, ct);
        if (cur == null)
        {
            _db.AppSettings.Add(new AppSetting { Key = CursorKey, Value = (await _db.Notifications.MaxAsync(n => (int?)n.Id, ct) ?? 0).ToString(), UpdatedAt = DateTime.Now });
            await _db.SaveChangesAsync(ct); return 0;
        }
        var last = int.TryParse(cur.Value, out var l) ? l : 0;
        var items = await _db.Notifications.AsNoTracking().Include(n => n.User).Where(n => n.Id > last).OrderBy(n => n.Id).Take(100).ToListAsync(ct);
        if (items.Count == 0) return 0;
        var sent = 0;
        if (s.TeamsEnabled || s.ZaloEnabled)
        {
            var wanted = items.Where(n => Channels.Wanted(n.Kind, s)).ToList();
            if (s.TeamsEnabled)
                foreach (var g in wanted.GroupBy(n => (n.Title, n.Message)))     // cùng nội dung gửi cho nhiều người nhận → một thẻ
                {
                    var n = g.First(); var err = await SendTeamsAsync(s, n.Title, n.Message, n.Url, n.Kind == NotificationKind.Warning, ct);
                    await LogAsync("Teams", null, n.Title, err, n.Id); if (err == null) sent++;
                }
            if (s.ZaloEnabled)
                foreach (var n in wanted)
                {
                    var z = s.ZaloUsers.FirstOrDefault(x => x.Username.Equals(n.User?.Username, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(x.ZaloUserId));
                    if (z == null) continue;
                    var link = Channels.Link(s.BaseUrl, n.Url);
                    var err = await SendZaloAsync(s, z.ZaloUserId, Channels.Text(n.Title, n.Message) + (link != null ? "\n" + link : ""), ct);
                    await LogAsync("Zalo", z.Username, n.Title, err, n.Id); if (err == null) sent++;
                }
        }
        cur.Value = items[^1].Id.ToString(); cur.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        return sent;
    }

    public async Task<string?> TestAsync(ChannelSettings s, string channel, string? zaloUserId, CancellationToken ct)
    {
        var title = "E-Procurement – tin nhắn thử"; var msg = "Kết nối kênh thông báo hoạt động.";
        var err = channel == "Teams" ? await SendTeamsAsync(s, title, msg, null, false, ct) : await SendZaloAsync(s, zaloUserId ?? "", title + "\n" + msg, ct);
        await LogAsync(channel, zaloUserId, title, err, null); await _db.SaveChangesAsync(ct);
        return err;
    }
}

public class ChannelWorker : BackgroundService
{
    private readonly IServiceProvider _sp; private readonly ILogger<ChannelWorker> _log;
    public ChannelWorker(IServiceProvider sp, ILogger<ChannelWorker> log) { _sp = sp; _log = log; }
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.Delay(TimeSpan.FromSeconds(40), stop);
        while (!stop.IsCancellationRequested)
        {
            try { using var scope = _sp.CreateScope(); var n = await scope.ServiceProvider.GetRequiredService<ChannelService>().PushNewAsync(stop); if (n > 0) _log.LogInformation("Kênh ngoài: đã đẩy {N} thông báo", n); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "Đẩy thông báo ra kênh ngoài lỗi"); }
            await Task.Delay(TimeSpan.FromSeconds(30), stop);
        }
    }
}
