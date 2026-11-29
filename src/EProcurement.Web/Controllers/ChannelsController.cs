using EProcurement.Web.Models.Entities;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Kênh thông báo ngoài: đẩy thông báo "Cần xử lý" / "Cảnh báo" sang Microsoft Teams (kênh nhóm) và Zalo OA (từng người)</summary>
[Authorize(Roles = AppRoles.Admin)]
public class ChannelsController : Controller
{
    private readonly EProcDbContext _db; private readonly SettingsStore _store; private readonly ChannelService _svc;
    public ChannelsController(EProcDbContext db, SettingsStore store, ChannelService svc) { _db = db; _store = store; _svc = svc; }

    public async Task<IActionResult> Index()
    {
        var s = await _svc.SettingsAsync();
        ViewBag.HasTeams = !string.IsNullOrEmpty(s.TeamsUrlProtected); ViewBag.HasZalo = !string.IsNullOrEmpty(s.ZaloTokenProtected);
        ViewBag.Logs = await _db.ChannelLogs.AsNoTracking().OrderByDescending(l => l.Id).Take(40).ToListAsync();
        ViewBag.Users = await _db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.Username).Select(u => u.Username).ToListAsync();
        ViewData["Title"] = "Kênh thông báo ngoài";
        return View(s);
    }

    /// <summary>Địa chỉ Teams và token Zalo để trống = giữ giá trị đã lưu; zaloMap: mỗi dòng "tên đăng nhập = Zalo user id"</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string? baseUrl, bool teamsEnabled, string? teamsUrl, bool zaloEnabled, string? zaloToken, bool includeReminders, string? zaloMap)
    {
        var s = await _svc.SettingsAsync();
        if (!string.IsNullOrWhiteSpace(baseUrl) && !(Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var bu) && (bu.Scheme is "https" or "http"))) { TempData["Error"] = I18n.T("Địa chỉ gốc của hệ thống không hợp lệ (VD: https://eproc.congty.vn)."); return RedirectToAction(nameof(Index)); }
        if (!string.IsNullOrWhiteSpace(teamsUrl))
        {
            var err = Channels.TeamsUrlError(teamsUrl.Trim(), _svc.AllowAnyHost); if (err != null) { TempData["Error"] = err; return RedirectToAction(nameof(Index)); }
            s.TeamsUrlProtected = _svc.Protect(teamsUrl.Trim());
        }
        if (!string.IsNullOrWhiteSpace(zaloToken)) s.ZaloTokenProtected = _svc.Protect(zaloToken.Trim());
        if (teamsEnabled && string.IsNullOrEmpty(s.TeamsUrlProtected)) { TempData["Error"] = I18n.T("Nhập địa chỉ webhook Teams để bật."); return RedirectToAction(nameof(Index)); }
        if (zaloEnabled && string.IsNullOrEmpty(s.ZaloTokenProtected)) { TempData["Error"] = I18n.T("Nhập token Zalo OA để bật."); return RedirectToAction(nameof(Index)); }
        var users = (await _db.Users.Select(u => u.Username).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var map = new List<ZaloMap>(); var bad = new List<string>();
        foreach (var line in (zaloMap ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (p.Length != 2 || p[1].Length == 0 || !users.Contains(p[0]) || !p[1].All(char.IsDigit)) { bad.Add(line); continue; }
            map.RemoveAll(m => m.Username.Equals(p[0], StringComparison.OrdinalIgnoreCase)); map.Add(new ZaloMap { Username = p[0], ZaloUserId = p[1] });
        }
        if (bad.Count > 0) { TempData["Error"] = I18n.T("Dòng không hợp lệ (cần: tên đăng nhập = Zalo user id, chỉ gồm số): ") + string.Join("; ", bad.Take(3)); return RedirectToAction(nameof(Index)); }
        s.BaseUrl = baseUrl?.Trim().TrimEnd('/') ?? ""; s.TeamsEnabled = teamsEnabled; s.ZaloEnabled = zaloEnabled; s.IncludeReminders = includeReminders; s.ZaloUsers = map;
        await _store.SaveAsync(SettingsStore.Channels, s);
        TempData["Success"] = I18n.T("Đã lưu cấu hình kênh thông báo ngoài.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Test(string channel, string? zaloUserId, CancellationToken ct)
    {
        var s = await _svc.SettingsAsync();
        if (channel == "Zalo" && string.IsNullOrWhiteSpace(zaloUserId)) { TempData["Error"] = I18n.T("Nhập Zalo user id nhận tin thử."); return RedirectToAction(nameof(Index)); }
        var err = await _svc.TestAsync(s, channel == "Zalo" ? "Zalo" : "Teams", zaloUserId?.Trim(), ct);
        if (err == null) TempData["Success"] = I18n.T("Đã gửi tin thử qua {0}.", channel); else TempData["Error"] = I18n.T("Gửi thử thất bại: {0}", err);
        return RedirectToAction(nameof(Index));
    }
}
