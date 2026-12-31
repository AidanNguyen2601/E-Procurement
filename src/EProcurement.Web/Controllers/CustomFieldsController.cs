using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Trường tùy biến (low-code): quản trị thêm trường thông tin cho form gói mua sắm, đề nghị, gói thầu, hợp đồng, nhà cung cấp – không cần sửa mã</summary>
[Authorize(Roles = AppRoles.Admin)]
public class CustomFieldsController : ProcControllerBase
{
    public CustomFieldsController(EProcDbContext db, Microsoft.Extensions.Options.IOptions<ProcurementSettings> settings) : base(db, settings) { }

    public async Task<IActionResult> Index(CustomFieldTarget? target)
    {
        var q = Db.CustomFields.AsNoTracking().AsQueryable();
        if (target.HasValue) q = q.Where(f => f.Target == target);
        var list = await q.OrderBy(f => f.Target).ThenBy(f => f.SortOrder).ThenBy(f => f.Id).ToListAsync();
        var ids = list.Select(f => f.Id).ToList();
        ViewBag.Used = await Db.CustomFieldValues.AsNoTracking().Where(v => ids.Contains(v.FieldId)).GroupBy(v => v.FieldId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        ViewBag.Target = target;
        ViewData["Title"] = "Trường tùy biến";
        return View(list);
    }

    public IActionResult Create(CustomFieldTarget target = CustomFieldTarget.Package)
    {
        ViewData["Title"] = "Thêm trường tùy biến";
        return View("Form", new CustomField { Target = target });
    }

    public async Task<IActionResult> Edit(int id)
    {
        var f = await Db.CustomFields.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (f == null) return NotFound();
        ViewBag.Used = await Db.CustomFieldValues.CountAsync(v => v.FieldId == id);
        ViewData["Title"] = $"Sửa trường {f.Label}";
        return View("Form", f);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(CustomField m)
    {
        CustomField? f = m.Id == 0 ? null : await Db.CustomFields.FirstOrDefaultAsync(x => x.Id == m.Id);
        if (m.Id != 0 && f == null) return NotFound();
        m.Label = (m.Label ?? "").Trim();
        if (m.Label.Length == 0) ModelState.AddModelError(nameof(m.Label), I18n.T("Nhập tên trường."));
        if (!Enum.IsDefined(m.Target)) ModelState.AddModelError(nameof(m.Target), I18n.T("Chọn loại chứng từ."));
        if (!Enum.IsDefined(m.Type)) ModelState.AddModelError(nameof(m.Type), I18n.T("Chọn kiểu dữ liệu."));
        if (m.Type == CustomFieldType.Select && m.OptionList.Count < 2) ModelState.AddModelError(nameof(m.Options), I18n.T("Kiểu chọn cần ít nhất 2 lựa chọn (mỗi dòng một giá trị)."));
        var used = f == null ? 0 : await Db.CustomFieldValues.CountAsync(v => v.FieldId == f.Id);
        if (f != null && used > 0 && (f.Type != m.Type || f.Target != m.Target))
            ModelState.AddModelError(nameof(m.Type), I18n.T("Trường đã có {0} giá trị – không đổi kiểu dữ liệu / loại chứng từ được. Ngừng dùng trường này rồi tạo trường mới.", used));
        if (f != null && used > 0 && m.Type == CustomFieldType.Select)
        {
            var inUse = await Db.CustomFieldValues.Where(v => v.FieldId == f.Id).Select(v => v.Value).Distinct().ToListAsync();
            var missing = inUse.Where(v => !m.OptionList.Contains(v, StringComparer.OrdinalIgnoreCase)).ToList();
            if (missing.Count > 0) ModelState.AddModelError(nameof(m.Options), I18n.T("Không bỏ được lựa chọn đang được dùng: {0}.", string.Join(", ", missing)));
        }
        if ((await Db.CustomFields.Where(x => x.Target == m.Target && x.Id != m.Id).Select(x => x.Label).ToListAsync()).Contains(m.Label, StringComparer.CurrentCultureIgnoreCase))
            ModelState.AddModelError(nameof(m.Label), I18n.T("Đã có trường \"{0}\" cho {1}.", m.Label, I18n.T(m.Target.GetDisplayName())));
        foreach (var k in new[] { nameof(m.CreatedBy) }) ModelState.Remove(k);
        if (!ModelState.IsValid) { ViewBag.Used = used; ViewData["Title"] = m.Id == 0 ? "Thêm trường tùy biến" : $"Sửa trường {m.Label}"; return View("Form", m); }
        if (f == null)
        {
            f = new CustomField { CreatedById = Me, CreatedAt = DateTime.Now, SortOrder = (await Db.CustomFields.Where(x => x.Target == m.Target).MaxAsync(x => (int?)x.SortOrder) ?? 0) + 1 };
            Db.CustomFields.Add(f);
        }
        f.Target = m.Target; f.Label = m.Label[..Math.Min(100, m.Label.Length)]; f.HelpText = string.IsNullOrWhiteSpace(m.HelpText) ? null : m.HelpText.Trim();
        f.Type = m.Type; f.Options = m.Type == CustomFieldType.Select ? string.Join("\n", m.OptionList) : null;
        f.IsRequired = m.IsRequired; f.IsActive = m.IsActive; f.ShowInList = m.ShowInList;
        f.Width = CustomField.Widths.Contains(m.Width) ? m.Width : (m.Type == CustomFieldType.LongText ? 12 : 4);
        f.Section = string.IsNullOrWhiteSpace(m.Section) ? null : m.Section.Trim()[..Math.Min(100, m.Section.Trim().Length)];
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu trường \"{0}\" cho {1}.", f.Label, I18n.T(f.Target.GetDisplayName()));
        return RedirectToAction(nameof(Index), new { target = f.Target });
    }

    /// <summary>Thiết kế form kéo thả: sắp thứ tự, độ rộng, nhóm, hiện trong danh sách của các trường thuộc một loại chứng từ</summary>
    public async Task<IActionResult> Designer(CustomFieldTarget target = CustomFieldTarget.Package)
    {
        ViewBag.Target = target;
        ViewData["Title"] = "Thiết kế form";
        return View(await CustomFieldStore.DefsAsync(Db, target));
    }

    public record LayoutItem(int Id, int Width, string? Section, bool ShowInList);

    /// <summary>Lưu bố cục từ trình thiết kế (JSON theo thứ tự đã kéo thả)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveLayout(CustomFieldTarget target, string layout)
    {
        List<LayoutItem>? items = null;
        try { items = System.Text.Json.JsonSerializer.Deserialize<List<LayoutItem>>(layout ?? "", new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }); } catch (System.Text.Json.JsonException) { }
        if (items == null) return BadRequest();
        var fields = await Db.CustomFields.Where(f => f.Target == target).ToListAsync();
        var order = 0;
        foreach (var it in items)
        {
            var f = fields.FirstOrDefault(x => x.Id == it.Id);
            if (f == null) continue;
            f.SortOrder = ++order;
            f.Width = CustomField.Widths.Contains(it.Width) ? it.Width : f.Col;
            f.Section = string.IsNullOrWhiteSpace(it.Section) ? null : it.Section.Trim()[..Math.Min(100, it.Section.Trim().Length)];
            f.ShowInList = it.ShowInList;
        }
        foreach (var f in fields.Where(x => items.All(i => i.Id != x.Id))) f.SortOrder = ++order;   // trường ngừng dùng xếp cuối
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu bố cục form {0}.", I18n.T(target.GetDisplayName()));
        return RedirectToAction(nameof(Designer), new { target });
    }

    /// <summary>Đổi thứ tự hiển thị trong form (lên / xuống trong cùng loại chứng từ)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int id, bool up)
    {
        var f = await Db.CustomFields.FirstOrDefaultAsync(x => x.Id == id);
        if (f == null) return NotFound();
        var list = await Db.CustomFields.Where(x => x.Target == f.Target).OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync();
        var i = list.IndexOf(f); var j = up ? i - 1 : i + 1;
        if (j >= 0 && j < list.Count) { (list[i], list[j]) = (list[j], list[i]); for (var k = 0; k < list.Count; k++) list[k].SortOrder = k + 1; await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index), new { target = f.Target });
    }

    /// <summary>Xóa trường chưa có giá trị nào; đã có giá trị thì chỉ ngừng dùng (giữ dữ liệu)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var f = await Db.CustomFields.FirstOrDefaultAsync(x => x.Id == id);
        if (f == null) return NotFound();
        if (await Db.CustomFieldValues.AnyAsync(v => v.FieldId == id))
        {
            f.IsActive = false;
            TempData["Success"] = I18n.T("Trường \"{0}\" đã có dữ liệu nên chỉ ngừng dùng (dữ liệu cũ vẫn giữ và vẫn xem được).", f.Label);
        }
        else { Db.CustomFields.Remove(f); TempData["Success"] = I18n.T("Đã xóa trường \"{0}\".", f.Label); }
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Index), new { target = f.Target });
    }
}

/// <summary>Hiển thị trường tùy biến của một chứng từ: edit = ô nhập trong form (kèm ô ẩn cf.__present), không thì danh sách giá trị đã nhập</summary>
public class CustomFieldsViewComponent : ViewComponent
{
    private readonly EProcDbContext _db;
    public CustomFieldsViewComponent(EProcDbContext db) => _db = db;

    public record Model(CustomFieldTarget Target, List<CustomField> Fields, Dictionary<int, string> Values, bool Edit);

    public async Task<IViewComponentResult> InvokeAsync(CustomFieldTarget target, int? recordId, bool edit = false)
    {
        // xem: cả trường đã ngừng dùng nhưng còn giá trị; sửa: chỉ trường đang dùng
        var fields = await CustomFieldStore.DefsAsync(_db, target, activeOnly: edit);
        var values = recordId is int id && id > 0 ? await CustomFieldStore.ValuesAsync(_db, target, id) : new Dictionary<int, string>();
        if (edit && Request.HasFormContentType && Request.Form.ContainsKey(CustomFieldStore.Marker))
            values = fields.ToDictionary(f => f.Id, f => Request.Form[CustomFieldStore.Prefix + f.Id].FirstOrDefault() ?? "");   // form gửi lỗi: giữ giá trị vừa nhập
        if (!edit) fields = fields.Where(f => values.TryGetValue(f.Id, out var v) && !string.IsNullOrEmpty(v)).ToList();
        if (fields.Count == 0) return Content("");
        return View(new Model(target, fields, values, edit));
    }
}
