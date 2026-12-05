using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public class RfxItemForm { public string? Section { get; set; } public string? Text { get; set; } public RfxAnswerType AnswerType { get; set; } = RfxAnswerType.Text; public bool Required { get; set; } = true; public int Weight { get; set; } }

public class RfxTemplateForm
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public RfxKind Kind { get; set; } = RfxKind.RFQ;
    public int? CategoryId { get; set; }
    public string? Description { get; set; }
    public string? Terms { get; set; }
    public List<RfxItemForm> Items { get; set; } = new() { new() };
}

/// <summary>Thư viện mẫu RFx có cấu trúc: tạo một lần, chèn vào yêu cầu của RFQ / gói thầu</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Approver)]
public class RfxTemplatesController : Controller
{
    private readonly EProcDbContext _db;
    public RfxTemplatesController(EProcDbContext db) { _db = db; }

    public async Task<IActionResult> Index(RfxKind? kind, bool inactive = false)
    {
        var q = _db.RfxTemplates.AsNoTracking().Include(t => t.Category).Include(t => t.Items).AsQueryable();
        if (kind != null) q = q.Where(t => t.Kind == kind);
        if (!inactive) q = q.Where(t => t.IsActive);
        ViewBag.Kind = kind; ViewBag.Inactive = inactive; ViewBag.CanEdit = User.IsPurchasing();
        ViewData["Title"] = "Mẫu RFx";
        return View(await q.OrderBy(t => t.Kind).ThenBy(t => t.Name).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var t = await _db.RfxTemplates.AsNoTracking().Include(x => x.Category).Include(x => x.Items).Include(x => x.CreatedBy).FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        ViewBag.Text = RfxRules.Render(t); ViewBag.CanEdit = User.IsPurchasing();
        ViewData["Title"] = t.Name;
        return View(t);
    }

    /// <summary>Nội dung văn bản của mẫu để chèn vào ô yêu cầu (dùng bởi bộ chọn mẫu ở RFQ / gói thầu)</summary>
    public async Task<IActionResult> Render(int id)
    {
        var t = await _db.RfxTemplates.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.IsActive);
        return t == null ? NotFound() : Content(RfxRules.Render(t), "text/plain; charset=utf-8");
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int? id)
    {
        var f = new RfxTemplateForm();
        if (id != null)
        {
            var t = await _db.RfxTemplates.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
            if (t == null) return NotFound();
            f = new RfxTemplateForm { Id = t.Id, Name = t.Name, Kind = t.Kind, CategoryId = t.CategoryId, Description = t.Description, Terms = t.Terms,
                Items = t.Items.OrderBy(i => i.SortOrder).Select(i => new RfxItemForm { Section = i.Section, Text = i.Text, AnswerType = i.AnswerType, Required = i.Required, Weight = i.Weight }).ToList() };
        }
        await LoadAsync();
        return View(f);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(RfxTemplateForm f)
    {
        if (RfxRules.Validate(f.Name, f.Kind, f.Items.Select(i => new RfxRules.ItemInput(i.Section, i.Text, i.AnswerType, i.Required, i.Weight))) is string err) ModelState.AddModelError(string.Empty, I18n.T(err));
        if (!ModelState.IsValid) { await LoadAsync(); return View(f); }
        RfxTemplate t;
        if (f.Id == 0) { t = new RfxTemplate { CreatedById = User.GetUserId() }; _db.RfxTemplates.Add(t); }
        else
        {
            t = await _db.RfxTemplates.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == f.Id) ?? throw new InvalidOperationException();
            _db.RfxTemplateItems.RemoveRange(t.Items); t.Items.Clear();
        }
        t.Name = f.Name.Trim(); t.Kind = f.Kind; t.CategoryId = f.CategoryId; t.Description = f.Description?.Trim(); t.Terms = f.Terms?.Trim(); t.UpdatedAt = DateTime.Now;
        var n = 0;
        foreach (var i in f.Items.Where(i => !string.IsNullOrWhiteSpace(i.Text)))
            t.Items.Add(new RfxTemplateItem { SortOrder = ++n, Section = string.IsNullOrWhiteSpace(i.Section) ? null : i.Section.Trim(), Text = i.Text!.Trim(), AnswerType = i.AnswerType, Required = i.Required, Weight = i.Weight });
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu mẫu {0}.", t.Name);
        return RedirectToAction(nameof(Details), new { id = t.Id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Duplicate(int id)
    {
        var t = await _db.RfxTemplates.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id); if (t == null) return NotFound();
        var c = RfxRules.Clone(t, User.GetUserId()); _db.RfxTemplates.Add(c); await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã nhân bản – chỉnh sửa bản sao.");
        return RedirectToAction(nameof(Edit), new { id = c.Id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var t = await _db.RfxTemplates.FindAsync(id); if (t == null) return NotFound();
        t.IsActive = !t.IsActive; await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> LoadDefaults()
    {
        var have = (await _db.RfxTemplates.Select(t => t.Name).ToListAsync()).ToHashSet();
        var add = RfxRules.Defaults().Where(t => !have.Contains(t.Name)).ToList();
        foreach (var t in add) t.CreatedById = User.GetUserId();
        _db.RfxTemplates.AddRange(add); await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã thêm {0} mẫu có sẵn – rà soát lại cho phù hợp doanh nghiệp.", add.Count);
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadAsync() => ViewBag.Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
}

public class RfxPickerViewComponent : ViewComponent
{
    private readonly EProcDbContext _db;
    public RfxPickerViewComponent(EProcDbContext db) => _db = db;
    public async Task<IViewComponentResult> InvokeAsync(string target, RfxKind? kind = null)
    {
        var q = _db.RfxTemplates.AsNoTracking().Where(t => t.IsActive);
        if (kind != null) q = q.Where(t => t.Kind == kind);
        ViewBag.Target = target;
        return View(await q.OrderBy(t => t.Kind).ThenBy(t => t.Name).Select(t => new { t.Id, t.Name, t.Kind }).ToListAsync().ContinueWith(x => x.Result.Select(r => (r.Id, r.Kind.ToString() + " – " + r.Name)).ToList()));
    }
}
