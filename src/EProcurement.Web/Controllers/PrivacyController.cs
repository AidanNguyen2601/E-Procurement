using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Bảo vệ dữ liệu cá nhân theo Nghị định 13/2023/NĐ-CP: sổ xử lý, đồng ý, yêu cầu của chủ thể (72 giờ), sự cố vi phạm (72 giờ). Quản trị đóng vai trò người phụ trách bảo vệ dữ liệu.</summary>
[Authorize(Roles = AppRoles.Admin)]
public class PrivacyController : Controller
{
    private readonly EProcDbContext _db;
    private readonly PrivacyService _svc;
    public PrivacyController(EProcDbContext db, PrivacyService svc) { _db = db; _svc = svc; }

    private IActionResult Back(string action, string? msg = null, bool error = false, object? route = null)
    {
        if (msg != null) TempData[error ? "Error" : "Success"] = msg;
        return RedirectToAction(action, route);
    }

    public async Task<IActionResult> Index()
    {
        var now = DateTime.Now;
        var reqs = await _db.DataSubjectRequests.AsNoTracking().Where(r => r.Status == DsrStatus.Received || r.Status == DsrStatus.Processing).ToListAsync();
        var breaches = await _db.DataBreaches.AsNoTracking().Where(b => b.Status == BreachStatus.Open).ToListAsync();
        ViewBag.OpenRequests = reqs.Count;
        ViewBag.OverdueRequests = reqs.Count(r => PrivacyRules.RequestOverdue(r.Status, r.DueAt, now));
        ViewBag.OpenBreaches = breaches.Count;
        ViewBag.OverdueBreaches = breaches.Count(b => PrivacyRules.BreachOverdue(b.Status, b.DueAt, now));
        ViewBag.Activities = await _db.DataProcessingActivities.CountAsync(a => a.IsActive);
        ViewBag.CrossBorder = await _db.DataProcessingActivities.CountAsync(a => a.IsActive && a.CrossBorder);
        ViewBag.Consents = await _db.ConsentRecords.CountAsync();
        ViewBag.Anonymized = await _db.Users.CountAsync(u => u.Email != null && u.Email.EndsWith("@anonymized.invalid")) + await _db.VendorUsers.CountAsync(u => u.Email.EndsWith("@anonymized.invalid"));
        ViewBag.Due = reqs.OrderBy(r => r.DueAt).Take(5).ToList();
        ViewData["Title"] = "Bảo vệ dữ liệu cá nhân";
        return View();
    }

    // ---------------------------------------------------------------- sổ hoạt động xử lý
    public async Task<IActionResult> Activities(int? edit)
    {
        ViewBag.Edit = edit == null ? null : await _db.DataProcessingActivities.FindAsync(edit);
        ViewData["Title"] = "Sổ hoạt động xử lý dữ liệu cá nhân";
        return View(await _db.DataProcessingActivities.AsNoTracking().OrderBy(a => a.Name).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveActivity(int? id, string? name, string? purpose, string? categories, string? subjects, LegalBasis basis, int retentionMonths, string? recipients, bool crossBorder, bool sensitive, string? owner)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(purpose) || string.IsNullOrWhiteSpace(categories)) return Back(nameof(Activities), I18n.T("Nhập tên, mục đích và nhóm dữ liệu."), true, new { edit = id });
        if (retentionMonths < 0 || retentionMonths > 600) return Back(nameof(Activities), I18n.T("Thời gian lưu trữ phải từ 0 đến 600 tháng."), true, new { edit = id });
        var a = id == null ? new DataProcessingActivity() : await _db.DataProcessingActivities.FindAsync(id);
        if (a == null) return NotFound();
        a.Name = name.Trim(); a.Purpose = purpose.Trim(); a.DataCategories = categories.Trim(); a.Subjects = subjects?.Trim(); a.Basis = basis; a.RetentionMonths = retentionMonths;
        a.Recipients = recipients?.Trim(); a.CrossBorder = crossBorder; a.Sensitive = sensitive; a.Owner = owner?.Trim();
        if (id == null) _db.DataProcessingActivities.Add(a);
        await _db.SaveChangesAsync();
        return Back(nameof(Activities), I18n.T("Đã lưu hoạt động xử lý."));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActivity(int id)
    {
        var a = await _db.DataProcessingActivities.FindAsync(id); if (a == null) return NotFound();
        a.IsActive = !a.IsActive; await _db.SaveChangesAsync();
        return Back(nameof(Activities));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> LoadDefaultActivities()
    {
        var have = (await _db.DataProcessingActivities.Select(a => a.Name).ToListAsync()).ToHashSet();
        var add = PrivacyRules.DefaultActivities().Where(a => !have.Contains(a.Name)).ToList();
        _db.DataProcessingActivities.AddRange(add); await _db.SaveChangesAsync();
        return Back(nameof(Activities), I18n.T("Đã thêm {0} hoạt động mặc định – hãy rà soát lại cho đúng thực tế doanh nghiệp.", add.Count));
    }

    // ---------------------------------------------------------------- đồng ý
    public async Task<IActionResult> Consents(PrivacySubject? type, int? id)
    {
        var q = _db.ConsentRecords.AsNoTracking().Include(c => c.RecordedBy).AsQueryable();
        if (type != null) q = q.Where(c => c.SubjectType == type);
        if (id != null) q = q.Where(c => c.SubjectId == id);
        ViewBag.Subjects = await SubjectOptionsAsync();
        ViewBag.Activities = await _db.DataProcessingActivities.AsNoTracking().Where(a => a.IsActive && a.Basis == LegalBasis.Consent).Select(a => a.Purpose).ToListAsync();
        ViewData["Title"] = "Sự đồng ý của chủ thể dữ liệu";
        var list = await q.OrderByDescending(c => c.RecordedAt).Take(300).ToListAsync();
        ViewBag.Names = await NamesAsync(list.Select(c => (c.SubjectType, c.SubjectId)));
        return View(list);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordConsent(string? subject, string? purpose, bool granted, string? source, string? note)
    {
        if (!TryParse(subject, out var t, out var sid)) return Back(nameof(Consents), I18n.T("Chọn chủ thể dữ liệu."), true);
        if (PrivacyRules.ValidateConsent(purpose) is string err) return Back(nameof(Consents), I18n.T(err), true);
        if (await _svc.NameOfAsync(t, sid) == null) return Back(nameof(Consents), I18n.T("Không tìm thấy chủ thể."), true);
        _db.ConsentRecords.Add(new ConsentRecord { SubjectType = t, SubjectId = sid, Purpose = purpose!.Trim(), Granted = granted, Source = string.IsNullOrWhiteSpace(source) ? null : source.Trim(), Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), RecordedById = User.GetUserId() });
        await _db.SaveChangesAsync();
        return Back(nameof(Consents), I18n.T(granted ? "Đã ghi nhận sự đồng ý." : "Đã ghi nhận việc rút lại đồng ý."));
    }

    // ---------------------------------------------------------------- yêu cầu của chủ thể
    public async Task<IActionResult> Requests(DsrStatus? status)
    {
        var q = _db.DataSubjectRequests.AsNoTracking().AsQueryable();
        if (status != null) q = q.Where(r => r.Status == status);
        ViewBag.Subjects = await SubjectOptionsAsync(); ViewBag.Status = status;
        ViewData["Title"] = "Yêu cầu của chủ thể dữ liệu";
        return View(await q.OrderBy(r => r.Status == DsrStatus.Completed || r.Status == DsrStatus.Rejected).ThenBy(r => r.DueAt).Take(300).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateRequest(string? subject, DsrKind kind, string? description)
    {
        if (!TryParse(subject, out var t, out var sid)) return Back(nameof(Requests), I18n.T("Chọn chủ thể dữ liệu."), true);
        if (PrivacyRules.ValidateRequest(kind, description) is string err) return Back(nameof(Requests), I18n.T(err), true);
        var name = await _svc.NameOfAsync(t, sid);
        if (name == null) return Back(nameof(Requests), I18n.T("Không tìm thấy chủ thể."), true);
        var now = DateTime.Now;
        var r = new DataSubjectRequest { Number = await DocNumbers.NextAsync(_db.DataSubjectRequests.Select(x => x.Number), "DSR"), SubjectType = t, SubjectId = sid, SubjectName = name, Kind = kind, Description = description?.Trim(), ReceivedAt = now, DueAt = PrivacyRules.RequestDue(now), CreatedById = User.GetUserId() };
        _db.DataSubjectRequests.Add(r); await _db.SaveChangesAsync();
        return Back(nameof(RequestDetails), I18n.T("Đã tiếp nhận yêu cầu {0}, hạn xử lý {1:dd/MM/yyyy HH:mm}.", r.Number, r.DueAt), false, new { id = r.Id });
    }

    public async Task<IActionResult> RequestDetails(int id)
    {
        var r = await _db.DataSubjectRequests.AsNoTracking().Include(x => x.CreatedBy).Include(x => x.HandledBy).FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        ViewBag.Consents = await _db.ConsentRecords.AsNoTracking().Where(c => c.SubjectType == r.SubjectType && c.SubjectId == r.SubjectId).OrderByDescending(c => c.RecordedAt).ToListAsync();
        ViewData["Title"] = r.Number;
        return View(r);
    }

    public async Task<IActionResult> ExportData(int id)
    {
        var r = await _db.DataSubjectRequests.FindAsync(id); if (r == null) return NotFound();
        var json = await _svc.ExportAsync(r.SubjectType, r.SubjectId);
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/json", $"du-lieu-ca-nhan-{r.Number}.json");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Process(int id, DsrStatus to, string? note)
    {
        var r = await _db.DataSubjectRequests.FindAsync(id); if (r == null) return NotFound();
        if (!PrivacyRules.CanTransition(r.Status, to)) return Back(nameof(RequestDetails), I18n.T("Không chuyển được sang trạng thái này."), true, new { id });
        if (PrivacyRules.ValidateComplete(to, note) is string err) return Back(nameof(RequestDetails), I18n.T(err), true, new { id });
        var result = note?.Trim();
        if (to == DsrStatus.Completed)
        {
            try
            {
                if (r.Kind == DsrKind.Delete) result += " | " + await _svc.AnonymizeAsync(r.SubjectType, r.SubjectId, User.GetUserId());
                else if (r.Kind == DsrKind.WithdrawConsent)
                {
                    var granted = PrivacyRules.CurrentConsent(await _db.ConsentRecords.Where(c => c.SubjectType == r.SubjectType && c.SubjectId == r.SubjectId).ToListAsync()).Where(k => k.Value).Select(k => k.Key).ToList();
                    foreach (var p in granted) _db.ConsentRecords.Add(new ConsentRecord { SubjectType = r.SubjectType, SubjectId = r.SubjectId, Purpose = p, Granted = false, Source = r.Number, RecordedById = User.GetUserId() });
                    result += $" | Đã ghi nhận rút lại đồng ý {granted.Count} mục đích.";
                }
            }
            catch (InvalidOperationException ex) { return Back(nameof(RequestDetails), ex.Message, true, new { id }); }
        }
        r.Status = to; r.HandledById = User.GetUserId();
        if (to is DsrStatus.Completed or DsrStatus.Rejected) { r.CompletedAt = DateTime.Now; r.ResultNote = result != null && result.Length > 1000 ? result[..1000] : result; }
        await _db.SaveChangesAsync();
        return Back(nameof(RequestDetails), I18n.T("Đã cập nhật yêu cầu."), false, new { id });
    }

    // ---------------------------------------------------------------- sự cố
    public async Task<IActionResult> Breaches()
    {
        ViewData["Title"] = "Sự cố vi phạm dữ liệu cá nhân";
        return View(await _db.DataBreaches.AsNoTracking().OrderBy(b => b.Status == BreachStatus.Closed).ThenByDescending(b => b.DetectedAt).Take(200).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateBreach(DateTime? detectedAt, string? description, string? dataAffected, int affectedCount, string? measures)
    {
        var det = detectedAt ?? DateTime.Now;
        if (det > DateTime.Now.AddMinutes(5)) return Back(nameof(Breaches), I18n.T("Thời điểm phát hiện không thể ở tương lai."), true);
        if (PrivacyRules.ValidateBreach(description, affectedCount, false, null, det) is string err) return Back(nameof(Breaches), I18n.T(err), true);
        var b = new DataBreach { Number = await DocNumbers.NextAsync(_db.DataBreaches.Select(x => x.Number), "SC-DLCN"), DetectedAt = det, DueAt = PrivacyRules.BreachDue(det), Description = description!.Trim(), DataAffected = dataAffected?.Trim(), AffectedCount = affectedCount, Measures = measures?.Trim(), CreatedById = User.GetUserId() };
        _db.DataBreaches.Add(b); await _db.SaveChangesAsync();
        return Back(nameof(Breaches), I18n.T("Đã ghi nhận sự cố {0}. Hạn thông báo cơ quan chuyên trách: {1:dd/MM/yyyy HH:mm}.", b.Number, b.DueAt));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateBreach(int id, DateTime? notifiedAt, bool subjectsNotified, string? measures, bool close)
    {
        var b = await _db.DataBreaches.FindAsync(id); if (b == null) return NotFound();
        if (PrivacyRules.ValidateBreach(b.Description, b.AffectedCount, notifiedAt != null, notifiedAt, b.DetectedAt) is string err) return Back(nameof(Breaches), I18n.T(err), true);
        if (notifiedAt != null) { b.AuthorityNotifiedAt = notifiedAt; if (b.Status == BreachStatus.Open) b.Status = BreachStatus.Notified; }
        b.SubjectsNotified = subjectsNotified; if (!string.IsNullOrWhiteSpace(measures)) b.Measures = measures.Trim();
        if (close)
        {
            if (b.AuthorityNotifiedAt == null) return Back(nameof(Breaches), I18n.T("Chưa ghi nhận thông báo cho cơ quan chuyên trách – không đóng được sự cố."), true);
            b.Status = BreachStatus.Closed;
        }
        await _db.SaveChangesAsync();
        return Back(nameof(Breaches), I18n.T("Đã cập nhật sự cố."));
    }

    // ---------------------------------------------------------------- tiện ích
    private static bool TryParse(string? s, out PrivacySubject t, out int id)
    {
        t = default; id = 0;
        var p = (s ?? "").Split(':');
        return p.Length == 2 && Enum.TryParse(p[0], out t) && Enum.IsDefined(t) && int.TryParse(p[1], out id);
    }

    private async Task<List<(string Value, string Label)>> SubjectOptionsAsync()
    {
        var l = new List<(string, string)>();
        l.AddRange((await _db.Users.AsNoTracking().OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName, u.Username }).ToListAsync()).Select(u => ($"User:{u.Id}", $"Nội bộ – {u.FullName} ({u.Username})")));
        l.AddRange((await _db.VendorUsers.AsNoTracking().OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName, u.Email }).ToListAsync()).Select(u => ($"VendorUser:{u.Id}", $"Cổng NCC – {u.FullName} ({u.Email})")));
        l.AddRange((await _db.Vendors.AsNoTracking().Where(v => v.ContactPerson != null).OrderBy(v => v.Name).Select(v => new { v.Id, v.Name, v.ContactPerson }).ToListAsync()).Select(v => ($"VendorContact:{v.Id}", $"Đầu mối NCC – {v.ContactPerson} ({v.Name})")));
        return l;
    }

    private async Task<Dictionary<(PrivacySubject, int), string>> NamesAsync(IEnumerable<(PrivacySubject, int)> keys)
    {
        var d = new Dictionary<(PrivacySubject, int), string>();
        foreach (var k in keys.Distinct()) d[k] = await _svc.NameOfAsync(k.Item1, k.Item2) ?? "?";
        return d;
    }
}
