using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class ServiceLineForm { public string? Description { get; set; } public string? Unit { get; set; } public decimal Quantity { get; set; } = 1; public decimal UnitPrice { get; set; } public string? Note { get; set; } }

public class ServiceEntryForm
{
    public int ContractId { get; set; }
    public int? MilestoneId { get; set; }
    public DateTime PeriodFrom { get; set; } = DateTime.Today.AddDays(-30);
    public DateTime PeriodTo { get; set; } = DateTime.Today;
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public List<ServiceLineForm> Lines { get; set; } = new() { new() };
}

/// <summary>Nghiệm thu dịch vụ theo hợp đồng: lập biên bản (nháp) → người khác nghiệm thu từng hạng mục → đủ điều kiện đề nghị thanh toán đợt</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant + "," + AppRoles.Approver)]
public class ServiceEntriesController : ProcControllerBase
{
    public ServiceEntriesController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(ServiceEntryStatus? status, int? contractId)
    {
        var q = Db.ServiceEntries.AsNoTracking().Include(s => s.Contract).ThenInclude(c => c!.Vendor).Include(s => s.Lines).Include(s => s.Milestone).AsQueryable();
        if (status.HasValue) q = q.Where(s => s.Status == status);
        if (contractId.HasValue) q = q.Where(s => s.ContractId == contractId);
        ViewBag.Status = status; ViewBag.ContractId = contractId;
        ViewBag.Counts = await Db.ServiceEntries.GroupBy(s => s.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        ViewData["Title"] = "Nghiệm thu dịch vụ";
        return View(await q.OrderByDescending(s => s.Id).Take(300).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var e = await Db.ServiceEntries.AsNoTracking().Include(s => s.Contract).ThenInclude(c => c!.Vendor).Include(s => s.Milestone).Include(s => s.Lines).Include(s => s.CreatedBy).Include(s => s.DecidedBy).FirstOrDefaultAsync(s => s.Id == id);
        if (e == null) return NotFound();
        ViewBag.History = await HistoryAsync(DocType.ServiceEntry, id);
        ViewBag.Accepted = await Db.ServiceEntries.Where(s => s.ContractId == e.ContractId && s.Status == ServiceEntryStatus.Confirmed && s.Id != id).SelectMany(s => s.Lines).Where(l => l.Accepted).SumAsync(l => (decimal?)l.Amount) ?? 0;
        ViewBag.Paid = e.MilestoneId.HasValue && await Db.Payments.AnyAsync(p => p.MilestoneId == e.MilestoneId && p.Status != PaymentStatus.Rejected);
        ViewData["Title"] = "Nghiệm thu dịch vụ " + e.Number;
        return View(e);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int contractId, int? milestoneId)
    {
        var c = await Db.Contracts.Include(x => x.Vendor).Include(x => x.Milestones).FirstOrDefaultAsync(x => x.Id == contractId);
        if (c == null) return NotFound();
        ViewBag.Contract = c;
        var f = new ServiceEntryForm { ContractId = contractId, MilestoneId = milestoneId };
        if (milestoneId.HasValue) f.Title = "Nghiệm thu " + c.Milestones.FirstOrDefault(m => m.Id == milestoneId)?.Name;
        return View(f);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ServiceEntryForm f)
    {
        var c = await Db.Contracts.Include(x => x.Vendor).Include(x => x.Milestones).FirstOrDefaultAsync(x => x.Id == f.ContractId);
        if (c == null) return NotFound();
        if (c.Status != ContractStatus.Active) ModelState.AddModelError(string.Empty, I18n.T("Hợp đồng không còn hiệu lực."));
        if (f.MilestoneId.HasValue && c.Milestones.All(m => m.Id != f.MilestoneId)) return BadRequest();
        if (ServiceEntryRules.Validate(f.Title, f.PeriodFrom, f.PeriodTo, f.Lines.Select(l => new ServiceLineInput(l.Description, l.Quantity, l.UnitPrice))) is string err) ModelState.AddModelError(string.Empty, I18n.T(err));
        if (!ModelState.IsValid) { ViewBag.Contract = c; return View(f); }
        var e = new ServiceEntry
        {
            Number = await DocNumbers.NextAsync(Db.ServiceEntries.Select(x => x.Number), "NTDV"), ContractId = c.Id, MilestoneId = f.MilestoneId, PeriodFrom = f.PeriodFrom.Date, PeriodTo = f.PeriodTo.Date,
            Title = f.Title.Trim(), Description = string.IsNullOrWhiteSpace(f.Description) ? null : f.Description.Trim(), CreatedById = Me
        };
        foreach (var l in f.Lines.Where(l => !string.IsNullOrWhiteSpace(l.Description)))
            e.Lines.Add(new ServiceEntryLine { Description = l.Description!.Trim(), Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.UnitPrice, Amount = Math.Round(l.Quantity * l.UnitPrice, 0), Note = l.Note });
        Db.ServiceEntries.Add(e);
        await Db.SaveChangesAsync();
        Log(DocType.ServiceEntry, e.Id, "Lập biên bản nghiệm thu dịch vụ " + e.Number, $"Hợp đồng {c.Number}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lập {0}. Người khác nghiệm thu từng hạng mục để hoàn tất.", e.Number);
        return RedirectToAction(nameof(Details), new { id = e.Id });
    }

    /// <summary>Nghiệm thu: tích hạng mục đạt; ít nhất một hạng mục đạt. Người lập không tự nghiệm thu.</summary>
    [Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Approver)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(int id, bool confirm, List<int>? acceptedLineIds, string? note)
    {
        var e = await Db.ServiceEntries.Include(x => x.Lines).Include(x => x.Contract).FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return NotFound();
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Details), new { id }); }
        if (e.Status != ServiceEntryStatus.Draft) return Back(I18n.T("Biên bản không ở trạng thái nháp."));
        if (!ServiceEntryRules.CanDecide(e.CreatedById, Me, User.IsAdmin())) return Back(I18n.T("Người lập biên bản không tự nghiệm thu."));
        if (await ConflictBlockAsync(e.Contract!.VendorId) is string cb) return Back(cb);
        if (!confirm && string.IsNullOrWhiteSpace(note)) return Back(I18n.T("Nhập lý do từ chối."));
        if (confirm)
        {
            var ids = (acceptedLineIds ?? new()).ToHashSet();
            foreach (var l in e.Lines) l.Accepted = ids.Contains(l.Id);
            var total = ServiceEntryRules.AcceptedTotal(e.Lines);
            if (total <= 0) return Back(I18n.T("Chọn ít nhất một hạng mục đạt; nếu không có hạng mục nào đạt thì từ chối biên bản."));
            var already = await Db.ServiceEntries.Where(s => s.ContractId == e.ContractId && s.Status == ServiceEntryStatus.Confirmed).SelectMany(s => s.Lines).Where(l => l.Accepted).SumAsync(l => (decimal?)l.Amount) ?? 0;
            if (ServiceEntryRules.ValidateCeiling(e.Contract.Value, already, total) is string ce) return Back(I18n.T(ce));
        }
        e.Status = confirm ? ServiceEntryStatus.Confirmed : ServiceEntryStatus.Rejected; e.DecidedById = Me; e.DecidedAt = DateTime.Now; e.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Log(DocType.ServiceEntry, id, confirm ? $"Nghiệm thu {ServiceEntryRules.AcceptedTotal(e.Lines).ToMoney()} đ" : "Từ chối nghiệm thu", e.DecisionNote);
        await Db.SaveChangesAsync();
        TempData["Success"] = confirm ? I18n.T("Đã nghiệm thu.") : I18n.T("Đã từ chối.");
        return Back();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var e = await Db.ServiceEntries.FirstOrDefaultAsync(x => x.Id == id);
        if (e == null) return NotFound();
        if (e.Status != ServiceEntryStatus.Draft) return BadRequest();
        e.Status = ServiceEntryStatus.Cancelled;
        Log(DocType.ServiceEntry, id, "Hủy biên bản");
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }
}
