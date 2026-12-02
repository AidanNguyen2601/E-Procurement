using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>RFI (khảo sát thông tin) / RFP (mời đề xuất): bộ câu hỏi có trọng số, NCC trả lời qua cổng, chấm điểm, chọn danh sách rút gọn và chuyển thành RFQ</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class SourcingController : ProcControllerBase
{
    public SourcingController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private Task<SourcingEvent?> LoadAsync(int id) => Db.SourcingEvents.Include(e => e.Questions).Include(e => e.Invitees).ThenInclude(i => i.Vendor)
        .Include(e => e.Invitees).ThenInclude(i => i.Answers).Include(e => e.Buyer).Include(e => e.Package).Include(e => e.Rfq).FirstOrDefaultAsync(e => e.Id == id);

    public async Task<IActionResult> Index(SourcingKind? kind, SourcingStatus? status, int? year = null, DateTime? from = null, DateTime? to = null, string? keyword = null)
    {
        var range = DateFilter.Resolve(year, from, to); ViewBag.Range = range; ViewBag.Keyword = keyword;
        var q = Db.SourcingEvents.AsNoTracking().Include(e => e.Invitees).Include(e => e.Questions).Between(e => e.CreatedAt, range);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(e => e.Number.Contains(keyword) || e.Title.Contains(keyword));
        if (kind.HasValue) q = q.Where(e => e.Kind == kind); if (status.HasValue) q = q.Where(e => e.Status == status);
        ViewBag.Kind = kind; ViewBag.Status = status; ViewData["Title"] = "RFI / RFP";
        return View(await q.OrderByDescending(e => e.Id).Take(200).ToListAsync());
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public IActionResult Create(SourcingKind kind = SourcingKind.Rfi, int? packageId = null)
    {
        ViewData["Title"] = "Lập RFI / RFP"; return View("Form", new SourcingEvent { Kind = kind, PackageId = packageId });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var e = await Db.SourcingEvents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id); if (e == null) return NotFound();
        if (e.Status != SourcingStatus.Draft) { TempData["Error"] = I18n.T("Chỉ sửa được khi còn là nháp."); return RedirectToAction(nameof(Details), new { id }); }
        ViewData["RowVersion"] = Concurrency.Token(e); ViewData["Title"] = "Sửa RFI / RFP"; return View("Form", e);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(SourcingEvent model)
    {
        ModelState.Remove(nameof(SourcingEvent.Number));
        if (!ModelState.IsValid) { ViewData["Title"] = "Lập RFI / RFP"; return View("Form", model); }
        SourcingEvent e;
        if (model.Id == 0)
        {
            e = model; e.Number = await DocNumbers.NextAsync(Db.SourcingEvents.Select(x => x.Number), model.Kind == SourcingKind.Rfi ? "RFI" : "RFP"); e.BuyerId = Me; e.Status = SourcingStatus.Draft;
            Db.SourcingEvents.Add(e); await Db.SaveChangesAsync(); Log(DocType.Sourcing, e.Id, $"Lập {e.Kind.GetDisplayName().Split(' ')[0]}", e.Title); await Db.SaveChangesAsync();
        }
        else
        {
            e = await Db.SourcingEvents.FirstOrDefaultAsync(x => x.Id == model.Id) ?? throw new InvalidOperationException();
            if (e.Status != SourcingStatus.Draft) { TempData["Error"] = I18n.T("Chỉ sửa được khi còn là nháp."); return RedirectToAction(nameof(Details), new { id = e.Id }); }
            e.Title = model.Title; e.Description = model.Description; e.Deadline = model.Deadline; e.Kind = model.Kind; e.PackageId = model.PackageId;
            await Db.SaveChangesAsync();
        }
        TempData["Success"] = I18n.T("Đã lưu {0}.", e.Number);
        return RedirectToAction(nameof(Details), new { id = e.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        ViewBag.Vendors = await Db.Vendors.AsNoTracking().Where(v => v.Status == VendorStatus.Approved).OrderBy(v => v.Name).ToListAsync();
        ViewBag.History = await Db.ApprovalHistories.AsNoTracking().Include(h => h.User).Where(h => h.DocumentType == DocType.Sourcing && h.DocumentId == id).OrderByDescending(h => h.Id).Take(50).ToListAsync();
        ViewData["Title"] = e.Number; return View(e);
    }

    private IActionResult Back(int id, string? err = null, string? ok = null) { if (err != null) TempData["Error"] = err; if (ok != null) TempData["Success"] = ok; return RedirectToAction(nameof(Details), new { id }); }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddQuestion(int id, string? text, int weight = 10, bool required = true)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status != SourcingStatus.Draft) return Back(id, I18n.T("Chỉ thêm câu hỏi khi còn là nháp."));
        if (string.IsNullOrWhiteSpace(text)) return Back(id, I18n.T("Nhập nội dung câu hỏi."));
        if (weight < 0 || weight > 100) return Back(id, I18n.T("Trọng số từ 0 đến 100."));
        Db.SourcingQuestions.Add(new SourcingQuestion { EventId = id, Text = text.Trim(), Weight = weight, Required = required, SortOrder = e.Questions.Count + 1 });
        await Db.SaveChangesAsync(); return Back(id);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveQuestion(int id, int questionId)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status != SourcingStatus.Draft) return Back(id, I18n.T("Chỉ xóa câu hỏi khi còn là nháp."));
        var q = e.Questions.FirstOrDefault(x => x.Id == questionId); if (q != null) { Db.SourcingQuestions.Remove(q); await Db.SaveChangesAsync(); }
        return Back(id);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite(int id, List<int>? vendorIds)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status is not (SourcingStatus.Draft or SourcingStatus.Open)) return Back(id, I18n.T("Phiên không còn nhận mời thêm."));
        var add = (vendorIds ?? new()).Distinct().Where(v => e.Invitees.All(i => i.VendorId != v)).ToList();
        var ok = await Db.Vendors.Where(v => add.Contains(v.Id) && v.Status == VendorStatus.Approved).Select(v => v.Id).ToListAsync();
        foreach (var v in ok) Db.SourcingInvitees.Add(new SourcingInvitee { EventId = id, VendorId = v });
        if (ok.Count > 0) Log(DocType.Sourcing, id, $"Mời {ok.Count} nhà cung cấp");
        await Db.SaveChangesAsync(); return Back(id);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Uninvite(int id, int inviteeId)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status != SourcingStatus.Draft) return Back(id, I18n.T("Chỉ bỏ mời khi còn là nháp."));
        var i = e.Invitees.FirstOrDefault(x => x.Id == inviteeId); if (i != null) { Db.SourcingInvitees.Remove(i); await Db.SaveChangesAsync(); }
        return Back(id);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Issue(int id)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        var err = SourcingScoring.CheckIssue(e, e.Invitees.Count, DateTime.Today); if (err != null) return Back(id, err);
        e.Status = SourcingStatus.Open; e.IssuedAt = DateTime.Now;
        Log(DocType.Sourcing, id, "Phát hành cho nhà cung cấp", $"{e.Invitees.Count} NCC, hạn {e.Deadline:dd/MM/yyyy}"); await Db.SaveChangesAsync();
        return Back(id, ok: I18n.T("Đã phát hành. Các NCC được mời thấy trong cổng nhà cung cấp."));
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseEvent(int id)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status != SourcingStatus.Open) return Back(id);
        e.Status = SourcingStatus.Closed; Log(DocType.Sourcing, id, "Đóng nhận phản hồi", $"{e.Invitees.Count(i => i.Responded)}/{e.Invitees.Count} NCC đã phản hồi"); await Db.SaveChangesAsync();
        return Back(id);
    }

    /// <summary>Chấm điểm từng câu trả lời (0–10), ghi chú và danh sách rút gọn của một NCC</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Score(int id, int inviteeId, Dictionary<int, decimal?>? scores, string? note, bool shortlisted)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status is not (SourcingStatus.Open or SourcingStatus.Closed)) return Back(id, I18n.T("Chỉ chấm điểm khi đang nhận / đã đóng phản hồi."));
        var i = e.Invitees.FirstOrDefault(x => x.Id == inviteeId); if (i == null || !i.Responded) return Back(id, I18n.T("NCC chưa phản hồi."));
        foreach (var a in i.Answers)
            if (scores != null && scores.TryGetValue(a.QuestionId, out var s)) a.Score = s.HasValue ? Math.Clamp(Math.Round(s.Value, 1), 0, 10) : null;
        i.TotalScore = SourcingScoring.Total(e.Questions, i.Answers); i.ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim(); i.Shortlisted = shortlisted;
        Log(DocType.Sourcing, id, $"Chấm điểm {i.Vendor?.Name}", $"{i.TotalScore:0.0}/100" + (shortlisted ? " – vào danh sách rút gọn" : ""));
        await Db.SaveChangesAsync(); return Back(id);
    }

    /// <summary>Chuyển danh sách rút gọn thành RFQ nháp (mời đúng các NCC đã chọn); người mua bổ sung dòng hàng trong RFQ</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConvertToRfq(int id)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status is not (SourcingStatus.Open or SourcingStatus.Closed)) return Back(id, I18n.T("Chỉ chuyển RFQ khi đang nhận / đã đóng phản hồi."));
        var chosen = e.Invitees.Where(i => i.Shortlisted).ToList();
        if (chosen.Count == 0) return Back(id, I18n.T("Chưa có NCC nào trong danh sách rút gọn."));
        var rfq = new Rfq
        {
            Number = await DocNumbers.NextAsync(Db.Rfqs.Select(r => r.Number), "RFQ"), Title = e.Title, PackageId = e.PackageId, BuyerId = Me, Status = RfqStatus.Draft,
            Requirements = $"Từ {e.Number}. Các NCC đã qua vòng {e.Kind.GetDisplayName().Split(' ')[0]}.", Deadline = DateTime.Today.AddDays(7),
            Lines = { new RfqLine { Description = e.Title, Unit = "gói", Quantity = 1, SortOrder = 1 } }
        };
        foreach (var c in chosen) rfq.Vendors.Add(new RfqVendor { VendorId = c.VendorId });
        Db.Rfqs.Add(rfq); await Db.SaveChangesAsync();
        e.RfqId = rfq.Id; e.Status = SourcingStatus.Converted;
        Log(DocType.Sourcing, id, "Chuyển thành RFQ", $"{rfq.Number} – {chosen.Count} NCC"); Log(DocType.RFQ, rfq.Id, $"Lập từ {e.Number}", $"{chosen.Count} NCC trong danh sách rút gọn");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã tạo RFQ nháp {0}. Bổ sung dòng hàng và điều kiện rồi phát hành.", rfq.Number);
        return RedirectToAction("Details", "Rfqs", new { id = rfq.Id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(int id)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status is not (SourcingStatus.Open or SourcingStatus.Closed)) return Back(id);
        e.Status = SourcingStatus.Completed; Log(DocType.Sourcing, id, "Hoàn tất khảo sát"); await Db.SaveChangesAsync(); return Back(id);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status is SourcingStatus.Converted or SourcingStatus.Completed or SourcingStatus.Cancelled) return Back(id);
        if (string.IsNullOrWhiteSpace(reason)) return Back(id, I18n.T("Nhập lý do hủy."));
        e.Status = SourcingStatus.Cancelled; Log(DocType.Sourcing, id, "Hủy", reason.Trim()); await Db.SaveChangesAsync(); return Back(id);
    }
}
