using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Sau khi ký: điều khoản chuẩn, nghĩa vụ, chỉ tiêu dịch vụ (KPI / SLA), quyết định gia hạn</summary>
public partial class ContractsController
{
    private const string ManageRoles = AppRoles.Purchasing + "," + AppRoles.Director;

    private IActionResult ToManage(int id, string? error = null, string? ok = null)
    {
        if (error != null) TempData["Error"] = error;
        if (ok != null) TempData["Success"] = ok;
        return RedirectToAction(nameof(Manage), new { id });
    }

    public async Task<IActionResult> Manage(int id)
    {
        var c = await Db.Contracts.Include(x => x.Vendor).Include(x => x.Clauses).Include(x => x.Obligations).ThenInclude(o => o.Owner)
            .Include(x => x.Kpis).ThenInclude(k => k.Readings).AsSplitQuery().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        var library = await Db.ClauseTemplates.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Category).ThenBy(t => t.Code).ToListAsync();
        ViewBag.Library = library;
        ViewBag.Issues = ContractLifecycle.Check(c.Clauses, library);
        ViewBag.Users = await Db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToListAsync();
        ViewBag.Penalty = ContractLifecycle.SuggestedPenalty(c.Kpis, c.Value);
        ViewBag.CanManage = (User.IsPurchasing() || User.IsInRole(AppRoles.Director)) && c.Status is ContractStatus.Active or ContractStatus.Completed;
        ViewData["Title"] = I18n.T("Điều khoản, nghĩa vụ & KPI – {0}", c.Number);
        return View(c);
    }

    // ------------------------------------------------------------------ điều khoản
    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddClauses(int id, List<int>? templateIds)
    {
        var c = await Db.Contracts.Include(x => x.Clauses).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        var ids = (templateIds ?? new()).Except(c.Clauses.Where(x => x.TemplateId.HasValue).Select(x => x.TemplateId!.Value)).ToList();
        if (ids.Count == 0) return ToManage(id, I18n.T("Chọn điều khoản chưa có trong hợp đồng."));
        var sort = c.Clauses.Count;
        foreach (var t in await Db.ClauseTemplates.Where(t => ids.Contains(t.Id) && t.IsActive).OrderBy(t => t.Category).ThenBy(t => t.Code).ToListAsync())
            c.Clauses.Add(new ContractClause { ContractId = id, TemplateId = t.Id, Title = t.Title, Text = t.Text, TemplateVersion = t.Version, SortOrder = ++sort });
        Log(DocType.Contract, id, I18n.T("Chèn {0} điều khoản chuẩn", ids.Count));
        await Db.SaveChangesAsync();
        return ToManage(id, ok: I18n.T("Đã chèn {0} điều khoản.", ids.Count));
    }

    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditClause(int id, int clauseId, string? text, string? reason)
    {
        var cl = await Db.ContractClauses.Include(x => x.Template).FirstOrDefaultAsync(x => x.Id == clauseId && x.ContractId == id);
        if (cl == null) return NotFound();
        if (string.IsNullOrWhiteSpace(text)) return ToManage(id, I18n.T("Nhập nội dung điều khoản."));
        var differs = cl.Template != null && ContractLifecycle.Differs(text, cl.Template);
        if (differs && string.IsNullOrWhiteSpace(reason)) return ToManage(id, I18n.T("Điều khoản khác bản chuẩn – nêu lý do sửa đổi (thương lượng với nhà cung cấp)."));
        var old = cl.Text; cl.Text = text.Trim(); cl.Deviates = differs;
        Log(DocType.Contract, id, differs ? I18n.T("Sửa điều khoản \"{0}\" khác bản chuẩn", cl.Title) : I18n.T("Khôi phục điều khoản \"{0}\" theo bản chuẩn", cl.Title), reason);
        await Db.SaveChangesAsync();
        return ToManage(id, ok: differs ? I18n.T("Đã lưu – điều khoản được đánh dấu khác bản chuẩn.") : I18n.T("Đã lưu."));
    }

    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddCustomClause(int id, string? title, string? text)
    {
        if (!await Db.Contracts.AnyAsync(x => x.Id == id)) return NotFound();
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(text)) return ToManage(id, I18n.T("Nhập tên và nội dung điều khoản."));
        Db.ContractClauses.Add(new ContractClause { ContractId = id, Title = title.Trim(), Text = text.Trim(), Deviates = true, SortOrder = 900 + await Db.ContractClauses.CountAsync(x => x.ContractId == id) });
        Log(DocType.Contract, id, I18n.T("Thêm điều khoản riêng \"{0}\"", title.Trim()));
        await Db.SaveChangesAsync();
        return ToManage(id);
    }

    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveClause(int id, int clauseId)
    {
        await Db.ContractClauses.Where(x => x.Id == clauseId && x.ContractId == id).ExecuteDeleteAsync();
        return ToManage(id);
    }

    // ------------------------------------------------------------------ nghĩa vụ
    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddObligation(int id, string? title, ObligationParty party, DateTime? dueDate, int repeatMonths, int? ownerId)
    {
        if (!await Db.Contracts.AnyAsync(x => x.Id == id)) return NotFound();
        if (string.IsNullOrWhiteSpace(title) || dueDate == null) return ToManage(id, I18n.T("Nhập nghĩa vụ và hạn."));
        if (repeatMonths is < 0 or > 60) return ToManage(id, I18n.T("Chu kỳ lặp từ 0 đến 60 tháng."));
        Db.ContractObligations.Add(new ContractObligation { ContractId = id, Title = title.Trim(), Party = party, DueDate = dueDate.Value.Date, RepeatMonths = repeatMonths, OwnerUserId = ownerId });
        await Db.SaveChangesAsync();
        return ToManage(id);
    }

    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CompleteObligation(int id, int obligationId, bool waive, string? note)
    {
        var o = await Db.ContractObligations.FirstOrDefaultAsync(x => x.Id == obligationId && x.ContractId == id && x.Status == ObligationStatus.Open);
        if (o == null) return ToManage(id, I18n.T("Nghĩa vụ không còn ở trạng thái chờ."));
        if (waive)
        {
            if (string.IsNullOrWhiteSpace(note)) return ToManage(id, I18n.T("Nêu lý do miễn / hủy nghĩa vụ."));
            o.Status = ObligationStatus.Waived; o.CompletedAt = DateTime.Now; o.Note = note.Trim();
        }
        else { var next = ContractLifecycle.Complete(o, DateTime.Now, note); if (next != null) Db.ContractObligations.Add(next); }
        Log(DocType.Contract, id, (waive ? I18n.T("Miễn nghĩa vụ ") : I18n.T("Hoàn thành nghĩa vụ ")) + o.Title, note);
        await Db.SaveChangesAsync();
        return ToManage(id);
    }

    // ------------------------------------------------------------------ KPI / SLA
    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddKpi(int id, string? name, string? unit, decimal target, bool higherIsBetter, decimal penaltyPercent)
    {
        if (!await Db.Contracts.AnyAsync(x => x.Id == id)) return NotFound();
        if (string.IsNullOrWhiteSpace(name)) return ToManage(id, I18n.T("Nhập tên chỉ tiêu."));
        if (penaltyPercent is < 0 or > 100) return ToManage(id, I18n.T("Mức phạt từ 0 đến 100%."));
        Db.ContractKpis.Add(new ContractKpi { ContractId = id, Name = name.Trim(), Unit = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim(), Target = target, HigherIsBetter = higherIsBetter, PenaltyPercent = penaltyPercent });
        await Db.SaveChangesAsync();
        return ToManage(id);
    }

    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteKpi(int id, int kpiId)
    {
        await Db.ContractKpiReadings.Where(r => r.KpiId == kpiId && r.Kpi!.ContractId == id).ExecuteDeleteAsync();
        await Db.ContractKpis.Where(k => k.Id == kpiId && k.ContractId == id).ExecuteDeleteAsync();
        return ToManage(id);
    }

    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddReading(int id, int kpiId, string? period, decimal value, string? note)
    {
        var k = await Db.ContractKpis.Include(x => x.Readings).FirstOrDefaultAsync(x => x.Id == kpiId && x.ContractId == id);
        if (k == null) return NotFound();
        if (string.IsNullOrWhiteSpace(period)) return ToManage(id, I18n.T("Nhập kỳ đo (VD: 2026-11 hoặc Quý 4/2026)."));
        period = period.Trim();
        if (k.Readings.Any(r => r.Period.Equals(period, StringComparison.OrdinalIgnoreCase))) return ToManage(id, I18n.T("Kỳ {0} đã có kết quả đo.", period));
        k.Readings.Add(new ContractKpiReading { Period = period, Value = value, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), EnteredById = Me });
        var met = ContractLifecycle.Met(k, value);
        Log(DocType.Contract, id, I18n.T("Ghi nhận chỉ tiêu \"{0}\" kỳ {1}: {2} – {3}", k.Name, period, value.ToString("0.##"), met ? I18n.T("đạt") : I18n.T("không đạt")));
        await Db.SaveChangesAsync();
        return ToManage(id, met ? null : I18n.T("Kỳ {0} không đạt chỉ tiêu \"{1}\" (mục tiêu {2}).", period, k.Name, k.Target.ToString("0.##")));
    }

    // ------------------------------------------------------------------ ngoại tệ
    /// <summary>Khai báo hợp đồng ngoại tệ: giá trị theo ngoại tệ và tỷ giá khi ký; giá trị VND của hợp đồng không đổi (kiểm tra khớp trong 1%)</summary>
    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetForeign(int id, string? currency, decimal? foreignAmount, decimal? rate, bool clear)
    {
        var c = await Db.Contracts.FindAsync(id);
        if (c == null) return NotFound();
        if (clear) { c.ForeignCurrency = null; c.ForeignAmount = null; c.ExchangeRateAtSigning = null; await Db.SaveChangesAsync(); return ToManage(id, ok: I18n.T("Đã bỏ thông tin ngoại tệ.")); }
        currency = (currency ?? "").Trim().ToUpperInvariant();
        if (!Fx.ValidCode(currency)) return ToManage(id, I18n.T("Mã ngoại tệ gồm 3 chữ cái (VD: USD, EUR), không phải VND."));
        if (foreignAmount is null or <= 0) return ToManage(id, I18n.T("Nhập giá trị hợp đồng theo ngoại tệ."));
        var r = rate ?? Fx.Pick(await Db.ExchangeRates.AsNoTracking().Where(x => x.Currency == currency).ToListAsync(), currency, c.SignedDate)?.Rate;
        if (r is null or <= 0) return ToManage(id, I18n.T("Chưa có tỷ giá {0} – nhập tỷ giá khi ký hoặc bổ sung tại Tỷ giá & rủi ro ngoại tệ.", currency));
        var vnd = Fx.ToVnd(foreignAmount.Value, r.Value);
        if (c.Value > 0 && Math.Abs(vnd - c.Value) * 100m / c.Value > 1m)
            return ToManage(id, I18n.T("Giá trị quy đổi {0} đ lệch giá trị hợp đồng {1} đ quá 1% – kiểm tra giá trị / tỷ giá (hoặc lập phụ lục điều chỉnh).", vnd.ToMoney(), c.Value.ToMoney()));
        c.ForeignCurrency = currency; c.ForeignAmount = Math.Round(foreignAmount.Value, 2); c.ExchangeRateAtSigning = Math.Round(r.Value, 4);
        Log(DocType.Contract, id, I18n.T("Khai báo ngoại tệ: {0} {1} × {2}", foreignAmount.Value.ToString("N2"), currency, r.Value.ToString("N2")));
        await Db.SaveChangesAsync();
        return ToManage(id, ok: I18n.T("Đã lưu thông tin ngoại tệ."));
    }

    // ------------------------------------------------------------------ gia hạn
    [Authorize(Roles = ManageRoles)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetRenewal(int id, int noticeDays, RenewalDecision decision, string? note, string? back)
    {
        var c = await Db.Contracts.FindAsync(id);
        if (c == null) return NotFound();
        IActionResult Back(string? err = null, string? ok = null) { if (err != null) TempData["Error"] = err; if (ok != null) TempData["Success"] = ok; return back == "renewals" ? RedirectToAction(nameof(Renewals)) : RedirectToAction(nameof(Manage), new { id }); }
        if (noticeDays is < 0 or > 365) return Back(I18n.T("Số ngày báo trước từ 0 đến 365."));
        if (c.Status != ContractStatus.Active) return Back(I18n.T("Hợp đồng không còn hiệu lực."));
        if (decision != RenewalDecision.None && string.IsNullOrWhiteSpace(note)) return Back(I18n.T("Nêu căn cứ quyết định (hiệu quả thực hiện, nhu cầu, giá thị trường…)."));
        var changed = c.RenewalDecision != decision;
        c.RenewalNoticeDays = noticeDays; c.RenewalDecision = decision; c.RenewalNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (changed) { c.RenewalDecidedAt = decision == RenewalDecision.None ? null : DateTime.Now; c.RenewalDecidedById = decision == RenewalDecision.None ? null : Me; Log(DocType.Contract, id, I18n.T("Quyết định khi hết hạn: {0}", decision.GetDisplayName()), note); }
        await Db.SaveChangesAsync();
        return Back(ok: decision == RenewalDecision.Renew ? I18n.T("Đã ghi nhận. Lập phụ lục gia hạn tại trang hợp đồng.") : decision == RenewalDecision.Retender ? I18n.T("Đã ghi nhận. Lập gói mua sắm mới để mời thầu lại.") : I18n.T("Đã lưu."));
    }

    /// <summary>Sổ theo dõi hợp đồng sắp hết hạn: thời điểm phải quyết định, kết quả thực hiện (KPI, nghĩa vụ trễ), quyết định đã ghi nhận</summary>
    public async Task<IActionResult> Renewals(int days = 180)
    {
        var today = DateTime.Today;
        var list = await Db.Contracts.Include(x => x.Vendor).Include(x => x.Kpis).ThenInclude(k => k.Readings).Include(x => x.Obligations).AsSplitQuery().AsNoTracking()
            .Where(x => x.Status == ContractStatus.Active && !x.IsFramework || x.Status == ContractStatus.Active && x.IsFramework).ToListAsync();
        var rows = list.Where(c => (c.EndDate.Date - today).Days <= Math.Clamp(days, 30, 720)).OrderBy(c => c.EndDate).ToList();
        ViewBag.Days = days; ViewBag.Today = today;
        ViewBag.Rows = rows.Select(c => (Contract: c, State: ContractLifecycle.Renewal(c, today), Kpi: c.Kpis.Select(k => ContractLifecycle.Summary(k, c.Value)).ToList(),
            Late: c.Obligations.Count(o => o.Status == ObligationStatus.Open && o.DueDate.Date < today))).ToList();
        ViewData["Title"] = "Gia hạn hợp đồng";
        return View();
    }
}
