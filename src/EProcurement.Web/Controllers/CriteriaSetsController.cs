using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Bộ tiêu chí đánh giá: thư viện tiêu chí dùng lại cho sơ tuyển NCC, hồ sơ mời thầu (năng lực / kỹ thuật), đánh giá báo giá.
/// Nhân viên mua hàng và Quản trị quản lý.
/// </summary>
[Authorize(Roles = AppRoles.Purchasing)]
public class CriteriaSetsController : Controller
{
    private readonly EProcDbContext _db;
    public CriteriaSetsController(EProcDbContext db) => _db = db;

    public static readonly CriteriaKind[] TenderKinds = { CriteriaKind.TenderQualification, CriteriaKind.TenderTechnical, CriteriaKind.TenderFinancial };

    public class CriteriaForm
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public CriteriaKind Kind { get; set; } = CriteriaKind.Prequalification;
        public int? CategoryId { get; set; }
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
        /// <summary>Lĩnh vực áp dụng; rỗng = chung mọi lĩnh vực</summary>
        public List<string> Fields { get; set; } = new();
        public List<CriteriaItem> Items { get; set; } = new();
    }

    public async Task<IActionResult> Index(string? group, CriteriaKind? kind, string? field, bool inactive = false)
    {
        var q = _db.CriteriaSets.AsNoTracking().Include(s => s.Items).Include(s => s.Fields).Include(s => s.Category).Include(s => s.CreatedBy).AsSplitQuery().AsQueryable();
        if (group == "tender") q = q.Where(s => TenderKinds.Contains(s.Kind));
        if (kind.HasValue) q = q.Where(s => s.Kind == kind);
        if (!inactive) q = q.Where(s => s.IsActive);
        if (field == "-") q = q.Where(s => !s.Fields.Any());
        else if (!string.IsNullOrEmpty(field)) q = q.Where(s => s.Fields.Any(x => x.Field == field));
        ViewBag.Group = group; ViewBag.Kind = kind; ViewBag.Inactive = inactive; ViewBag.Field = field;
        ViewBag.FieldList = await new CatalogService(_db).NamesAsync(CatalogType.ProcurementField);
        ViewData["Title"] = group == "tender" ? "Tiêu chí đánh giá HSDT" : "Bộ tiêu chí đánh giá";
        return View(await q.OrderBy(s => s.Kind).ThenBy(s => s.Name).ToListAsync());
    }

    private async Task LoadAsync(int? categoryId)
    {
        ViewBag.Categories = new SelectList(await _db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(), "Id", "Name", categoryId);
        ViewBag.FieldList = await new CatalogService(_db).NamesAsync(CatalogType.ProcurementField);
    }

    public async Task<IActionResult> Create(CriteriaKind? kind, int? copyFrom)
    {
        var f = new CriteriaForm { Kind = kind ?? CriteriaKind.Prequalification };
        if (copyFrom.HasValue && await _db.CriteriaSets.AsNoTracking().Include(s => s.Items).Include(s => s.Fields).AsSplitQuery().Where(s => s.Id == copyFrom).OrderBy(s => s.Id).FirstOrDefaultAsync() is { } src)
        {
            f.Name = src.Name + " (bản sao)"; f.Kind = src.Kind; f.CategoryId = src.CategoryId; f.Description = src.Description; f.Fields = src.Fields.Select(x => x.Field).ToList();
            f.Items = src.Items.OrderBy(i => i.SortOrder).Select(i => new CriteriaItem { Name = i.Name, Requirement = i.Requirement, IsMandatory = i.IsMandatory, MaxScore = i.MaxScore, DocumentType = i.DocumentType }).ToList();
        }
        if (f.Items.Count == 0) f.Items.Add(new CriteriaItem());
        await LoadAsync(f.CategoryId);
        ViewData["Title"] = "Thêm bộ tiêu chí";
        return View("Form", f);
    }

    public async Task<IActionResult> Edit(int id)
    {
        var s = await _db.CriteriaSets.AsNoTracking().Include(x => x.Items).Include(x => x.Fields).AsSplitQuery().Where(x => x.Id == id).OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (s == null) return NotFound();
        var f = new CriteriaForm { Id = s.Id, Name = s.Name, Kind = s.Kind, CategoryId = s.CategoryId, Description = s.Description, IsActive = s.IsActive, Fields = s.Fields.Select(x => x.Field).OrderBy(x => x).ToList(), Items = s.Items.OrderBy(i => i.SortOrder).ToList() };
        await LoadAsync(f.CategoryId);
        ViewData["Title"] = $"Sửa bộ tiêu chí {s.Name}";
        return View("Form", f);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(CriteriaForm f)
    {
        f.Items = f.Items.Where(i => !string.IsNullOrWhiteSpace(i.Name)).ToList();
        if (string.IsNullOrWhiteSpace(f.Name)) ModelState.AddModelError(nameof(f.Name), I18n.T("Nhập tên bộ tiêu chí."));
        if (f.Items.Count == 0) ModelState.AddModelError(nameof(f.Items), I18n.T("Nhập ít nhất một tiêu chí."));
        if (f.Items.Any(i => i.MaxScore is < 0 or > 100)) ModelState.AddModelError(nameof(f.Items), I18n.T("Điểm tối đa từ 0 đến 100."));
        foreach (var k in ModelState.Keys.Where(k => k.StartsWith("Items[")).ToList()) ModelState.Remove(k);
        if (!ModelState.IsValid) { if (f.Items.Count == 0) f.Items.Add(new CriteriaItem()); await LoadAsync(f.CategoryId); return View("Form", f); }

        CriteriaSet s;
        if (f.Id == 0) { s = new CriteriaSet { CreatedById = User.GetUserId() }; _db.CriteriaSets.Add(s); }
        else
        {
            s = await _db.CriteriaSets.Include(x => x.Items).Include(x => x.Fields).AsSplitQuery().Where(x => x.Id == f.Id).OrderBy(x => x.Id).FirstOrDefaultAsync() ?? throw new KeyNotFoundException();
            _db.CriteriaItems.RemoveRange(s.Items);
            _db.CriteriaSetFields.RemoveRange(s.Fields);
        }
        static string? T(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : v.Trim()[..Math.Min(max, v.Trim().Length)];
        s.Name = T(f.Name, 200)!; s.Kind = Enum.IsDefined(f.Kind) ? f.Kind : CriteriaKind.Prequalification; s.CategoryId = f.CategoryId;
        s.Description = T(f.Description, 1000); s.IsActive = f.IsActive; s.UpdatedAt = DateTime.Now;
        foreach (var fd in (f.Fields ?? new()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()[..Math.Min(100, x.Trim().Length)]).Distinct(StringComparer.OrdinalIgnoreCase))
            s.Fields.Add(new CriteriaSetField { Field = fd });
        var order = 0;
        foreach (var i in f.Items)
            s.Items.Add(new CriteriaItem { Name = T(i.Name, 200)!, Requirement = T(i.Requirement, 1000), IsMandatory = i.IsMandatory, MaxScore = i.IsMandatory ? 0 : i.MaxScore, DocumentType = i.DocumentType, IsSustainability = i.IsSustainability, SortOrder = ++order });
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu bộ tiêu chí \"{0}\" ({1} tiêu chí).", s.Name, s.Items.Count);
        return RedirectToAction(nameof(Index), new { group = TenderKinds.Contains(s.Kind) ? "tender" : null });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var s = await _db.CriteriaSets.Include(x => x.Items).Include(x => x.Fields).AsSplitQuery().Where(x => x.Id == id).OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (s == null) return NotFound();
        _db.CriteriaItems.RemoveRange(s.Items);
        _db.CriteriaSetFields.RemoveRange(s.Fields);
        _db.CriteriaSets.Remove(s);
        await _db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xóa bộ tiêu chí \"{0}\".", s.Name);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Danh sách bộ tiêu chí (JSON) để chèn vào đợt sơ tuyển / hồ sơ mời thầu</summary>
    public async Task<IActionResult> Pick(string kinds, string? fields = null)
    {
        var ks = kinds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(k => Enum.TryParse<CriteriaKind>(k, out var v) ? v : (CriteriaKind?)null).Where(k => k != null).Select(k => k!.Value).ToList();
        // lĩnh vực của gói đang lập: bộ đúng lĩnh vực xếp đầu (match = 0), bộ chung (1), bộ lĩnh vực khác (2)
        var fs = (fields ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var sets = CriteriaTemplates.Order(await CriteriaTemplates.ActiveAsync(_db, ks), fs);
        return Json(sets.Select(s => new
        {
            s.Id, s.Name, Kind = s.Kind.GetDisplayName(), Match = fs.Count == 0 ? 1 : CriteriaTemplates.Rank(s, fs), Fields = s.Fields.Select(x => x.Field).OrderBy(x => x),
            Items = s.Items.OrderBy(i => i.SortOrder).Select(i => new { i.Name, i.Requirement, i.IsMandatory, i.MaxScore, DocumentType = (int?)i.DocumentType })
        }));
    }

    /// <summary>Văn bản tiêu chí (chèn vào ô tiêu chí năng lực / yêu cầu kỹ thuật của HSMT)</summary>
    public static string AsText(IEnumerable<CriteriaItem> items) => string.Join("\n", items.Select((i, n) =>
        $"{n + 1}. {i.Name}" + (i.IsMandatory ? " (bắt buộc – đạt / không đạt)" : i.MaxScore > 0 ? $" ({i.MaxScore} điểm)" : "") + (string.IsNullOrWhiteSpace(i.Requirement) ? "" : ": " + i.Requirement)));
}
