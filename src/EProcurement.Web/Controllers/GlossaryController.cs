using EProcurement.Web.Models.Entities;
using EProcurement.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EProcurement.Web.Controllers;

/// <summary>Từ viết tắt &amp; quy trình sử dụng: mọi người dùng nội bộ xem; Quản trị chỉnh nội dung (thêm / sửa / ẩn thuật ngữ và quy trình) ngay trên giao diện.</summary>
public class GlossaryController : Controller
{
    private readonly GlossaryService _svc;
    public GlossaryController(GlossaryService svc) => _svc = svc;
    private int? Uid => int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var i) ? i : null;
    private string Uname => User.Identity?.Name ?? "?";

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Từ viết tắt & quy trình";
        return View(await _svc.ViewAsync());
    }

    public record TermRow(string Abbr, string Full, string Group, GlossaryOrigin Origin);
    public record ProcRow(string Key, string Title, int Steps, GlossaryOrigin Origin);
    public class ManagePage { public List<TermRow> Terms { get; set; } = new(); public List<ProcRow> Processes { get; set; } = new(); public string Tab { get; set; } = "terms"; }
    public class TermForm { public GlossaryTermEdit Edit { get; set; } = new(); public string? Original { get; set; } public bool BuiltIn { get; set; } public List<string> Groups { get; set; } = new(); public string Steps => Edit.Steps; }
    public class ProcForm { public GlossaryProcessEdit Edit { get; set; } = new(); public string? Original { get; set; } public bool BuiltIn { get; set; } public List<string> Terms { get; set; } = new(); }

    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Manage(string tab = "terms")
    {
        var s = await _svc.SettingsAsync(); var page = new ManagePage { Tab = tab };
        var te = s.Terms.ToDictionary(e => e.Abbr, StringComparer.OrdinalIgnoreCase);
        foreach (var t in Glossary.Terms)
            page.Terms.Add(te.TryGetValue(t.Abbr, out var e) ? new TermRow(t.Abbr, e.Full, e.Group, e.Hidden ? GlossaryOrigin.Hidden : GlossaryOrigin.Edited) : new TermRow(t.Abbr, t.Full, t.Group, GlossaryOrigin.BuiltIn));
        var builtIn = Glossary.Terms.Select(t => t.Abbr).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var e in s.Terms.Where(e => !builtIn.Contains(e.Abbr))) page.Terms.Add(new TermRow(e.Abbr, e.Full, e.Group, e.Hidden ? GlossaryOrigin.Hidden : GlossaryOrigin.Custom));
        var pe = s.Processes.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var p in Glossary.Processes)
            page.Processes.Add(pe.TryGetValue(p.Key, out var e) ? new ProcRow(p.Key, e.Title, GlossaryMerge.Lines(e.Steps).Length, e.Hidden ? GlossaryOrigin.Hidden : GlossaryOrigin.Edited) : new ProcRow(p.Key, p.Title, p.Steps.Length, GlossaryOrigin.BuiltIn));
        var bp = Glossary.Processes.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var e in s.Processes.Where(e => !bp.Contains(e.Key))) page.Processes.Add(new ProcRow(e.Key, e.Title, GlossaryMerge.Lines(e.Steps).Length, e.Hidden ? GlossaryOrigin.Hidden : GlossaryOrigin.Custom));
        ViewData["Title"] = "Thiết lập từ viết tắt & quy trình";
        return View(page);
    }

    private IActionResult Back(string tab, string? ok = null, string? err = null)
    {
        if (ok != null) TempData["Success"] = I18n.T(ok); if (err != null) TempData["Error"] = I18n.T(err);
        return RedirectToAction(nameof(Manage), new { tab });
    }

    // ------------------------------------------------------------ thuật ngữ
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> EditTerm(string? abbr)
    {
        var s = await _svc.SettingsAsync(); var view = GlossaryMerge.Build(s);
        GlossaryTermEdit? e = null; var builtIn = false;
        if (!string.IsNullOrEmpty(abbr))
        {
            var b = Glossary.Terms.FirstOrDefault(t => string.Equals(t.Abbr, abbr, StringComparison.OrdinalIgnoreCase)); builtIn = b != null;
            e = s.Terms.FirstOrDefault(x => string.Equals(x.Abbr, abbr, StringComparison.OrdinalIgnoreCase)) ?? (b != null ? GlossaryMerge.ToEdit(b) : null);
            if (e == null) return NotFound();
        }
        ViewData["Title"] = e == null ? "Thêm thuật ngữ" : "Sửa thuật ngữ";
        return View(new TermForm { Edit = e ?? new GlossaryTermEdit { Group = Glossary.G1 }, Original = abbr, BuiltIn = builtIn, Groups = view.Groups.Concat(Glossary.Groups).Distinct().ToList() });
    }

    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTerm([Bind(Prefix = "Edit")] GlossaryTermEdit edit, string? original)
    {
        var s = await _svc.SettingsAsync(); var isNewEntry = string.IsNullOrEmpty(original);
        var builtIn = !isNewEntry && Glossary.Terms.Any(t => string.Equals(t.Abbr, original, StringComparison.OrdinalIgnoreCase));
        if (builtIn) edit.Abbr = original!;                                   // mã của thuật ngữ có sẵn không đổi
        var all = Glossary.Terms.Select(t => t.Abbr).Concat(s.Terms.Select(t => t.Abbr)).Where(a => !string.Equals(a, original, StringComparison.OrdinalIgnoreCase));
        var errs = GlossaryMerge.ValidateTerm(edit, true, all);
        if (errs.Count > 0)
        {
            ViewData["Title"] = isNewEntry ? "Thêm thuật ngữ" : "Sửa thuật ngữ"; ViewBag.Errors = errs.Select(e => I18n.T(e)).ToList();
            return View("EditTerm", new TermForm { Edit = edit, Original = original, BuiltIn = builtIn, Groups = (await _svc.ViewAsync()).Groups.Concat(Glossary.Groups).Distinct().ToList() });
        }
        var old = s.Terms.FirstOrDefault(t => string.Equals(t.Abbr, original ?? edit.Abbr, StringComparison.OrdinalIgnoreCase));
        edit.Hidden = old?.Hidden ?? false;
        s.Terms.RemoveAll(t => string.Equals(t.Abbr, original ?? edit.Abbr, StringComparison.OrdinalIgnoreCase));
        s.Terms.Add(edit);
        await _svc.SaveAsync(s, Uid, Uname);
        return Back("terms", "Đã lưu thuật ngữ {0}.".Replace("{0}", edit.Abbr));
    }

    private async Task<IActionResult> TermAction(string abbr, Action<GlossarySettings, GlossaryTermEdit?, GlossaryTerm?> act, string ok)
    {
        var s = await _svc.SettingsAsync();
        var b = Glossary.Terms.FirstOrDefault(t => string.Equals(t.Abbr, abbr, StringComparison.OrdinalIgnoreCase));
        var e = s.Terms.FirstOrDefault(t => string.Equals(t.Abbr, abbr, StringComparison.OrdinalIgnoreCase));
        if (b == null && e == null) return NotFound();
        act(s, e, b); await _svc.SaveAsync(s, Uid, Uname);
        return Back("terms", ok);
    }

    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> HideTerm(string abbr) => TermAction(abbr, (s, e, b) =>
    {
        if (e == null) { e = GlossaryMerge.ToEdit(b!); s.Terms.Add(e); }
        e.Hidden = true;
    }, "Đã ẩn thuật ngữ.");

    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> ShowTerm(string abbr) => TermAction(abbr, (s, e, b) => { if (e != null) e.Hidden = false; }, "Đã hiện lại thuật ngữ.");

    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> ResetTerm(string abbr) => TermAction(abbr, (s, e, b) => { if (b != null && e != null) s.Terms.Remove(e); }, "Đã khôi phục nội dung có sẵn.");

    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> DeleteTerm(string abbr) => TermAction(abbr, (s, e, b) => { if (b == null && e != null) s.Terms.Remove(e); }, "Đã xóa thuật ngữ.");

    // ------------------------------------------------------------ quy trình
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> EditProcess(string? key)
    {
        var s = await _svc.SettingsAsync(); var view = GlossaryMerge.Build(s);
        GlossaryProcessEdit? e = null; var builtIn = false;
        if (!string.IsNullOrEmpty(key))
        {
            var b = Glossary.Processes.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)); builtIn = b != null;
            e = s.Processes.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase)) ?? (b != null ? GlossaryMerge.ProcToEdit(b) : null);
            if (e == null) return NotFound();
        }
        ViewData["Title"] = e == null ? "Thêm quy trình" : "Sửa quy trình";
        return View(new ProcForm { Edit = e ?? new GlossaryProcessEdit(), Original = key, BuiltIn = builtIn, Terms = view.Terms.Select(t => t.Abbr).ToList() });
    }

    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveProcess([Bind(Prefix = "Edit")] GlossaryProcessEdit edit, string? original)
    {
        var s = await _svc.SettingsAsync(); var view = GlossaryMerge.Build(s); var isNewEntry = string.IsNullOrEmpty(original);
        var builtIn = !isNewEntry && Glossary.Processes.Any(p => string.Equals(p.Key, original, StringComparison.OrdinalIgnoreCase));
        if (!isNewEntry) edit.Key = original!;
        var keys = Glossary.Processes.Select(p => p.Key).Concat(s.Processes.Select(p => p.Key));
        var errs = GlossaryMerge.ValidateProcess(edit, isNewEntry, keys, view.Terms);
        if (errs.Count > 0)
        {
            ViewData["Title"] = isNewEntry ? "Thêm quy trình" : "Sửa quy trình"; ViewBag.Errors = errs.Select(e => I18n.T(e)).ToList();
            return View("EditProcess", new ProcForm { Edit = edit, Original = original, BuiltIn = builtIn, Terms = view.Terms.Select(t => t.Abbr).ToList() });
        }
        var old = s.Processes.FirstOrDefault(p => string.Equals(p.Key, edit.Key, StringComparison.OrdinalIgnoreCase));
        edit.Hidden = old?.Hidden ?? false;
        s.Processes.RemoveAll(p => string.Equals(p.Key, edit.Key, StringComparison.OrdinalIgnoreCase));
        s.Processes.Add(edit);
        await _svc.SaveAsync(s, Uid, Uname);
        return Back("procs", "Đã lưu quy trình.");
    }

    private async Task<IActionResult> ProcAction(string key, Action<GlossarySettings, GlossaryProcessEdit?, GlossaryProcess?> act, string ok)
    {
        var s = await _svc.SettingsAsync();
        var b = Glossary.Processes.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
        var e = s.Processes.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
        if (b == null && e == null) return NotFound();
        act(s, e, b); await _svc.SaveAsync(s, Uid, Uname);
        return Back("procs", ok);
    }

    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> HideProcess(string key) => ProcAction(key, (s, e, b) => { if (e == null) { e = GlossaryMerge.ProcToEdit(b!); s.Processes.Add(e); } e.Hidden = true; }, "Đã ẩn quy trình.");
    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> ShowProcess(string key) => ProcAction(key, (s, e, b) => { if (e != null) e.Hidden = false; }, "Đã hiện lại quy trình.");
    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> ResetProcess(string key) => ProcAction(key, (s, e, b) => { if (b != null && e != null) s.Processes.Remove(e); }, "Đã khôi phục nội dung có sẵn.");
    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> DeleteProcess(string key) => ProcAction(key, (s, e, b) => { if (b == null && e != null) s.Processes.Remove(e); }, "Đã xóa quy trình.");


    // ------------------------------------------------------------ lịch sử
    public class HistoryRow { public GlossaryChange Change { get; set; } = null!; public List<GlossaryFieldChange> Fields { get; set; } = new(); public bool ChangedSince { get; set; } }
    public class HistoryPage { public List<HistoryRow> Rows { get; set; } = new(); public GlossaryKind? Kind { get; set; } public string? Key { get; set; } public string? Q { get; set; } }

    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> History(GlossaryKind? kind, string? key, string? q)
    {
        var list = await _svc.RecentAsync(kind, key, q);
        var s = await _svc.SettingsAsync(); var page = new HistoryPage { Kind = kind, Key = key, Q = q };
        foreach (var c in list)
        {
            var current = c.Kind == GlossaryKind.Term ? GlossaryHistory.EffectiveTerm(s, c.Key) is { } t ? GlossaryHistory.ToJson(t) : null
                                                      : GlossaryHistory.EffectiveProcess(s, c.Key) is { } p ? GlossaryHistory.ToJson(p) : null;
            page.Rows.Add(new HistoryRow { Change = c, Fields = GlossaryHistory.Fields(c.Kind, c.OldJson, c.NewJson), ChangedSince = current != c.NewJson });
        }
        ViewData["Title"] = "Lịch sử thay đổi từ viết tắt & quy trình";
        return View(page);
    }

    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Revert(int id)
    {
        var (ok, err) = await _svc.RevertAsync(id, Uid, Uname);
        if (ok) TempData["Success"] = I18n.T("Đã khôi phục về trạng thái trước thay đổi #{0}.", id); else TempData["Error"] = I18n.T(err ?? "Không khôi phục được.");
        return RedirectToAction(nameof(History));
    }
    [Authorize(Roles = AppRoles.Admin), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetAll()
    {
        await _svc.SaveAsync(new GlossarySettings(), Uid, Uname, "Khôi phục toàn bộ");
        return Back("terms", "Đã khôi phục toàn bộ nội dung có sẵn.");
    }
}
