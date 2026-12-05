using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Nhập dữ liệu nền hàng loạt từ Excel (NCC, hàng hóa, ngân sách): kiểm tra từng dòng trước, rồi mới ghi; mặc định "tất cả hoặc không dòng nào"</summary>
[Authorize(Roles = AppRoles.Purchasing)]
public class DataImportController : Controller
{
    private readonly EProcDbContext _db;
    private readonly CatalogService _catalog;
    public DataImportController(EProcDbContext db, CatalogService catalog) { _db = db; _catalog = catalog; }

    public enum Outcome { New, Exists, Error }
    public record Line(ImportRow Row, Outcome Result, string Label, string? Detail);
    public class ResultPage
    {
        public ImportKind Kind { get; set; }
        public string FileName { get; set; } = "";
        public bool Applied { get; set; }
        public bool SkipErrors { get; set; }
        public string? Fatal { get; set; }
        public List<Line> Lines { get; set; } = new();
        public int Created { get; set; }
        public int ToCreate => Lines.Count(l => l.Result == Outcome.New);
        public int Existing => Lines.Count(l => l.Result == Outcome.Exists);
        public int Errors => Lines.Count(l => l.Result == Outcome.Error);
    }

    private bool CanImport(ImportKind k) => k != ImportKind.Budgets || User.IsAdmin() || User.IsInRole(AppRoles.Director);

    public IActionResult Index()
    {
        ViewData["Title"] = "Nhập dữ liệu từ Excel";
        ViewBag.Columns = new[] { ImportKind.Vendors, ImportKind.Items, ImportKind.Budgets }.ToDictionary(k => k, ImportRules.Columns);
        return View();
    }

    public IActionResult Template(ImportKind kind)
    {
        if (!Enum.IsDefined(kind)) return NotFound();
        return File(ImportRules.Template(kind), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"mau-nhap-{kind.ToString().ToLowerInvariant()}.xlsx");
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(ImportRules.MaxFileBytes + 1024 * 1024)]
    public async Task<IActionResult> Run(ImportKind kind, IFormFile? file, bool commit, bool skipErrors, bool approved)
    {
        IActionResult Back(string m) { TempData["Error"] = m; return RedirectToAction(nameof(Index)); }
        if (!Enum.IsDefined(kind)) return NotFound();
        if (!CanImport(kind)) return Forbid();
        if (file == null || file.Length == 0) return Back(I18n.T("Chọn file Excel (.xlsx) để nhập."));
        if (file.Length > ImportRules.MaxFileBytes) return Back(I18n.T("File tối đa {0} MB.", ImportRules.MaxFileBytes / 1024 / 1024));
        if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase)) return Back(I18n.T("Chỉ nhận file .xlsx – dùng «Tải file mẫu»."));
        List<(int Line, string[] Cols)> sheet;
        try { await using var ms = new MemoryStream(); await file.CopyToAsync(ms); ms.Position = 0; sheet = XlsxReader.Read(ms); }
        catch (InvalidDataException) { return Back(I18n.T("File .xlsx không đọc được hoặc quá lớn (tối đa {0} dòng).", XlsxReader.MaxRows)); }

        var page = new ResultPage { Kind = kind, FileName = file.FileName, SkipErrors = skipErrors };
        var (rows, fatal) = ImportRules.Read(kind, sheet);
        if (fatal != null) { page.Fatal = I18n.T(fatal); ViewData["Title"] = "Kết quả nhập dữ liệu"; return View("Result", page); }

        var plan = kind switch
        {
            ImportKind.Vendors => await PlanVendorsAsync(rows, approved && (User.IsAdmin() || User.IsInRole(AppRoles.Director))),
            ImportKind.Items => await PlanItemsAsync(rows),
            _ => await PlanBudgetsAsync(rows)
        };
        page.Lines = plan.Lines;
        if (commit && (page.Errors == 0 || skipErrors) && plan.Apply.Count > 0)
        {
            // Chỉ ghi các dòng đạt; một lần SaveChanges = một giao dịch
            foreach (var l in page.Lines.Where(l => l.Result == Outcome.New)) plan.Apply[l.Row.Line]();
            await _db.SaveChangesAsync();
            page.Created = page.ToCreate; page.Applied = true;
            TempData["Success"] = I18n.T("Đã nhập {0} dòng ({1}).", page.Created, I18n.T(ImportRules.KindTitle(kind)));
        }
        else if (commit && page.Errors > 0 && !skipErrors) TempData["Error"] = I18n.T("Chưa nhập gì vì còn {0} dòng lỗi – sửa file hoặc chọn «Bỏ qua dòng lỗi».", page.Errors);
        ViewData["Title"] = "Kết quả nhập dữ liệu";
        return View("Result", page);
    }

    private record Plan(List<Line> Lines, Dictionary<int, Action> Apply);

    private static Line Err(ImportRow r, string label) => new(r, Outcome.Error, label, string.Join("; ", r.Errors.Select(I18n.T)));

    private async Task<Dictionary<string, int>> CategoryLookupAsync()
    {
        var d = new Dictionary<string, int>();
        foreach (var c in await _db.Categories.AsNoTracking().ToListAsync()) { d.TryAdd(ImportRules.Norm(c.Code), c.Id); d.TryAdd(ImportRules.Norm(c.Name), c.Id); }
        return d;
    }

    private async Task<Plan> PlanVendorsAsync(List<ImportRow> rows, bool approved)
    {
        var cats = await CategoryLookupAsync();
        var existing = await _db.Vendors.AsNoTracking().Select(v => new { v.Code, v.TaxCode, v.Name }).ToListAsync();
        var taxSet = existing.GroupBy(v => TaxCode.Normalize(v.TaxCode)).ToDictionary(g => g.Key, g => g.First().Name);
        var codes = existing.Select(v => v.Code.ToUpperInvariant()).ToHashSet();
        foreach (var r in rows.Where(x => x.Get("code").Length > 0)) if (r.Ok && codes.Contains(r.Get("code").ToUpperInvariant())) r.Errors.Add("Mã NCC đã tồn tại");
        var next = existing.Count + 1;
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("name")} · {r.Get("tax")}";
            var ids = new List<int>();
            if (r.Get("cats").Length > 0)
                foreach (var n in ImportRules.SplitList(r.Get("cats")))
                    if (cats.TryGetValue(ImportRules.Norm(n), out var id)) ids.Add(id); else r.Errors.Add($"Không có nhóm hàng «{n}»");
            if (!r.Ok) { lines.Add(Err(r, label)); continue; }
            if (taxSet.TryGetValue(TaxCode.Normalize(r.Get("tax")), out var other)) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Đã có NCC cùng mã số thuế: {0} – bỏ qua", other))); continue; }
            string code = r.Get("code");
            if (code.Length == 0) { do code = $"NCC{next++:000}"; while (codes.Contains(code)); }
            codes.Add(code.ToUpperInvariant()); taxSet[TaxCode.Normalize(r.Get("tax"))] = r.Get("name");
            string? N(string k) => r.Get(k).Length == 0 ? null : r.Get(k);
            var ci = code; var cids = ids.Distinct().ToList();
            apply[r.Line] = () => _db.Vendors.Add(new Vendor
            {
                Code = ci, Name = r.Get("name"), TaxCode = r.Get("tax"), Address = N("address"), Phone = N("phone"), Email = N("email"), ContactPerson = N("contact"),
                ContactPhone = N("contactphone"), BankName = N("bankname"), BankAccount = N("bank"), PaymentTerms = N("terms") ?? "Thanh toán 30 ngày sau khi nhận hàng và hóa đơn",
                BusinessSector = N("sector"), Note = N("note"), Status = approved ? VendorStatus.Approved : VendorStatus.Pending, CreatedAt = DateTime.Now,
                Categories = cids.Select(c => new VendorCategory { CategoryId = c }).ToList()
            });
            lines.Add(new Line(r, Outcome.New, label, string.Join("; ", r.Warnings.Select(I18n.T)) is { Length: > 0 } w ? w : I18n.T("Mã {0}", ci)));
        }
        return new Plan(lines, apply);
    }

    private async Task<Plan> PlanItemsAsync(List<ImportRow> rows)
    {
        var cats = await CategoryLookupAsync();
        var codes = (await _db.Items.AsNoTracking().Select(i => i.Code).ToListAsync()).Select(c => c.ToUpperInvariant()).ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("code")} · {r.Get("name")}";
            int catId = 0;
            if (r.Get("cat").Length > 0 && !cats.TryGetValue(ImportRules.Norm(r.Get("cat")), out catId)) r.Errors.Add($"Không có nhóm hàng «{r.Get("cat")}»");
            if (!r.Ok) { lines.Add(Err(r, label)); continue; }
            if (!codes.Add(r.Get("code").ToUpperInvariant())) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Mã hàng đã có – bỏ qua"))); continue; }
            string? N(string k) => r.Get(k).Length == 0 ? null : r.Get(k);
            var cid = catId;
            apply[r.Line] = () => _db.Items.Add(new Item
            {
                Code = r.Get("code"), Name = r.Get("name"), CategoryId = cid, Unit = r.Get("unit"), ReferencePrice = Math.Round(ImportRules.ParseNumber(r.Get("price")) ?? 0),
                Specification = N("spec"), Origin = N("origin"), Brand = N("brand"), InspectOnReceipt = ImportRules.ParseYesNo(r.Get("inspect")) == true, IsActive = true
            });
            lines.Add(new Line(r, Outcome.New, label, null));
        }
        return new Plan(lines, apply);
    }

    private async Task<Plan> PlanBudgetsAsync(List<ImportRow> rows)
    {
        var cats = await CategoryLookupAsync();
        var depts = await _catalog.NamesAsync(CatalogType.Department);
        var have = (await _db.Budgets.AsNoTracking().Select(b => new { b.Year, b.Department, b.CategoryId }).ToListAsync())
            .Select(b => $"{b.Year}|{ImportRules.Norm(b.Department)}|{b.CategoryId}").ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("year")} · {r.Get("dept")}" + (r.Get("cat").Length > 0 ? " · " + r.Get("cat") : "");
            int? catId = null;
            if (r.Get("cat").Length > 0) { if (cats.TryGetValue(ImportRules.Norm(r.Get("cat")), out var id)) catId = id; else r.Errors.Add($"Không có nhóm hàng «{r.Get("cat")}»"); }
            var dept = depts.FirstOrDefault(n => ImportRules.Norm(n) == ImportRules.Norm(r.Get("dept")));
            if (r.Get("dept").Length > 0 && dept == null) r.Errors.Add($"Phòng ban «{r.Get("dept")}» không có trong Danh mục dùng chung");
            if (!r.Ok) { lines.Add(Err(r, label)); continue; }
            var year = (int)ImportRules.ParseNumber(r.Get("year"))!.Value;
            if (!have.Add($"{year}|{ImportRules.Norm(dept)}|{catId}")) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Đã có dòng ngân sách này – bỏ qua (sửa tại màn Ngân sách)"))); continue; }
            var amount = Math.Round(ImportRules.ParseNumber(r.Get("amount"))!.Value); var d = dept!; var cid = catId;
            apply[r.Line] = () => _db.Budgets.Add(new Budget { Year = year, Department = d, CategoryId = cid, Amount = amount, Note = r.Get("note").Length == 0 ? null : r.Get("note"), CreatedAt = DateTime.Now, UpdatedAt = DateTime.Now });
            lines.Add(new Line(r, Outcome.New, label, amount.ToMoney() + " đ"));
        }
        return new Plan(lines, apply);
    }
}
