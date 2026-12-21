using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Danh mục hàng hóa & nhóm hàng (mọi người xem, bộ phận mua hàng cập nhật)</summary>
public class ItemsController : ProcControllerBase
{
    public ItemsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(string? keyword, int? categoryId)
    {
        var q = Db.Items.Include(i => i.Category).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(i => i.Name.Contains(keyword) || i.Code.Contains(keyword));
        var allCats = await Db.Categories.AsNoTracking().ToListAsync();
        if (categoryId.HasValue) { var sub = CategoriesController.SubtreeIds(allCats, categoryId.Value).Select(x => (int?)x).ToList(); q = q.Where(i => sub.Contains(i.CategoryId)); } // gồm nhóm con
        ViewBag.Keyword = keyword;
        ViewBag.Categories = CategoriesController.Options(allCats, categoryId);
        ViewBag.CategoryList = await Db.Categories.OrderBy(c => c.Code).ToListAsync();
        return View(await q.OrderBy(i => i.Code).PageAsync(this));
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create()
    {
        await LoadCategories(null);
        return View("Form", new Item());
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var i = await Db.Items.FindAsync(id);
        if (i == null) return NotFound();
        await LoadCategories(i.CategoryId);
        ViewData["RowVersion"] = Concurrency.Token(i);
        return View("Form", i);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Item model)
    {
        model.Barcode = string.IsNullOrWhiteSpace(model.Barcode) ? null : model.Barcode.Trim();
        if (model.Barcode != null && await Db.Items.AnyAsync(i => i.Barcode == model.Barcode && i.Id != model.Id))
            ModelState.AddModelError(nameof(model.Barcode), I18n.T("Mã vạch đã gán cho mặt hàng khác"));
        if (await Db.Items.AnyAsync(i => i.Code == model.Code && i.Id != model.Id))
            ModelState.AddModelError(nameof(model.Code), I18n.T("Mã hàng đã tồn tại"));
        var oldUnit = model.Id == 0 ? null : await Db.Items.Where(i => i.Id == model.Id).Select(i => i.Unit).FirstOrDefaultAsync();
        if (!await HttpContext.RequestServices.GetRequiredService<CatalogService>().IsValidAsync(CatalogType.Unit, model.Unit, oldUnit))
            ModelState.AddModelError(nameof(model.Unit), I18n.T("Chọn đơn vị tính trong danh mục"));
        var conv = UnitConversion.Parse(model.UnitConversions);
        if (conv.Error != null) ModelState.AddModelError(nameof(model.UnitConversions), conv.Error);
        else if (conv.Map.ContainsKey(model.Unit.Trim().ToLowerInvariant())) ModelState.AddModelError(nameof(model.UnitConversions), I18n.T("Không khai báo quy đổi cho chính đơn vị gốc."));
        model.UnitConversions = conv.Map.Count == 0 ? null : (model.UnitConversions ?? "").Trim().Replace("\r", "");
        if (!ModelState.IsValid)
        {
            await LoadCategories(model.CategoryId);
            return View("Form", model);
        }
        if (model.Id == 0) Db.Items.Add(model);
        else
        {
            var i = await Db.Items.FindAsync(model.Id);
            if (i == null) return NotFound();
            i.Code = model.Code; i.Name = model.Name; i.CategoryId = model.CategoryId; i.Unit = model.Unit;
            i.ReferencePrice = model.ReferencePrice; i.Specification = model.Specification; i.IsActive = model.IsActive; i.InspectOnReceipt = model.InspectOnReceipt;
            i.Barcode = model.Barcode; i.UnitConversions = model.UnitConversions;
            i.Origin = string.IsNullOrWhiteSpace(model.Origin) ? null : model.Origin.Trim(); i.Brand = string.IsNullOrWhiteSpace(model.Brand) ? null : model.Brand.Trim();
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu hàng hóa.");
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveCategory(Category model)
    {
        if (string.IsNullOrWhiteSpace(model.Code) || string.IsNullOrWhiteSpace(model.Name))
            TempData["Error"] = I18n.T("Nhập mã và tên nhóm hàng.");
        else if (await Db.Categories.AnyAsync(c => c.Code == model.Code && c.Id != model.Id))
            TempData["Error"] = I18n.T("Mã nhóm hàng đã tồn tại.");
        else
        {
            if (model.Id == 0) Db.Categories.Add(model);
            else
            {
                var c = await Db.Categories.FindAsync(model.Id);
                if (c == null) return NotFound();
                c.Code = model.Code; c.Name = model.Name;
            }
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã lưu nhóm hàng.");
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadCategories(int? selected) =>
        ViewBag.Categories = CategoriesController.Options(await Db.Categories.AsNoTracking().ToListAsync(), selected);
}
