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

    /// <summary>Ngân sách, hợp đồng và đơn hàng nhập trực tiếp ở trạng thái đang thực hiện (không qua quy trình duyệt) nên chỉ Quản trị / Giám đốc được nhập</summary>
    public static bool NeedsDirector(ImportKind k) => k is ImportKind.Budgets or ImportKind.Contracts or ImportKind.Pos or ImportKind.PriceAdjustments or ImportKind.ServiceEntries;
    private bool CanImport(ImportKind k) => !NeedsDirector(k) || User.IsAdmin() || User.IsInRole(AppRoles.Director);

    public IActionResult Index()
    {
        ViewData["Title"] = "Nhập dữ liệu từ Excel";
        ViewBag.Columns = new[] { ImportKind.Vendors, ImportKind.Items, ImportKind.Stock, ImportKind.Budgets, ImportKind.Contracts, ImportKind.Milestones, ImportKind.Guarantees, ImportKind.Clauses, ImportKind.PriceFormula, ImportKind.PriceAdjustments, ImportKind.Obligations, ImportKind.Kpis, ImportKind.KpiReadings, ImportKind.ServiceEntries, ImportKind.Pos }.ToDictionary(k => k, ImportRules.Columns);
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
            ImportKind.Contracts => await PlanContractsAsync(rows),
            ImportKind.Pos => await PlanPosAsync(rows),
            ImportKind.Stock => await PlanStockAsync(rows),
            ImportKind.Milestones => await PlanMilestonesAsync(rows),
            ImportKind.Guarantees => await PlanGuaranteesAsync(rows),
            ImportKind.Clauses => await PlanClausesAsync(rows),
            ImportKind.PriceFormula => await PlanPriceFormulaAsync(rows),
            ImportKind.PriceAdjustments => await PlanPriceAdjustmentsAsync(rows),
            ImportKind.Obligations => await PlanObligationsAsync(rows),
            ImportKind.Kpis => await PlanKpisAsync(rows),
            ImportKind.KpiReadings => await PlanKpiReadingsAsync(rows),
            ImportKind.ServiceEntries => await PlanServiceEntriesAsync(rows),
            _ => await PlanBudgetsAsync(rows)
        };
        page.Lines = plan.Lines;
        if (commit && (page.Errors == 0 || skipErrors) && plan.Apply.Count > 0)
        {
            // Chỉ ghi các dòng đạt; một lần SaveChanges = một giao dịch
            foreach (var l in page.Lines.Where(l => l.Result == Outcome.New)) if (plan.Apply.TryGetValue(l.Row.Line, out var act)) act();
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
        var barcodes = (await _db.Items.AsNoTracking().Where(i => i.Barcode != null).Select(i => i.Barcode!).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("code")} · {r.Get("name")}";
            int catId = 0;
            if (r.Get("cat").Length > 0 && !cats.TryGetValue(ImportRules.Norm(r.Get("cat")), out catId)) r.Errors.Add($"Không có nhóm hàng «{r.Get("cat")}»");
            if (!r.Ok) { lines.Add(Err(r, label)); continue; }
            if (!codes.Add(r.Get("code").ToUpperInvariant())) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Mã hàng đã có – bỏ qua"))); continue; }
            if (r.Get("barcode").Length > 0 && barcodes.Contains(r.Get("barcode"))) { r.Errors.Add(I18n.T("Mã vạch đã gán cho mặt hàng khác")); lines.Add(Err(r, label)); continue; }
            string? N(string k) => r.Get(k).Length == 0 ? null : r.Get(k);
            var cid = catId;
            apply[r.Line] = () => _db.Items.Add(new Item
            {
                Code = r.Get("code"), Name = r.Get("name"), CategoryId = cid, Unit = r.Get("unit"), ReferencePrice = Math.Round(ImportRules.ParseNumber(r.Get("price")) ?? 0),
                Specification = N("spec"), Origin = N("origin"), Brand = N("brand"), InspectOnReceipt = ImportRules.ParseYesNo(r.Get("inspect")) == true, IsActive = true, Barcode = N("barcode")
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

    private static string? N(ImportRow r, string k) => r.Get(k).Length == 0 ? null : r.Get(k);

    private async Task<Dictionary<string, (int Id, string Name)>> VendorsByTaxAsync() =>
        (await _db.Vendors.AsNoTracking().Select(v => new { v.Id, v.Name, v.TaxCode }).ToListAsync()).GroupBy(v => TaxCode.Normalize(v.TaxCode)).ToDictionary(g => g.Key, g => (g.First().Id, g.First().Name));

    private async Task<Plan> PlanContractsAsync(List<ImportRow> rows)
    {
        var vendors = await VendorsByTaxAsync();
        var numbers = (await _db.Contracts.AsNoTracking().Select(c => c.Number).ToListAsync()).Select(x => x.ToUpperInvariant()).ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>(); var me = User.GetUserId();
        foreach (var r in rows)
        {
            var label = $"{r.Get("number")} · {r.Get("title")}";
            (int Id, string Name) v = default;
            if (r.Get("tax").Length > 0 && !vendors.TryGetValue(TaxCode.Normalize(r.Get("tax")), out v)) r.Errors.Add($"Chưa có NCC mã số thuế {r.Get("tax")} – nhập danh sách NCC trước");
            if (!r.Ok) { lines.Add(Err(r, label)); continue; }
            if (!numbers.Add(r.Get("number").ToUpperInvariant())) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Số hợp đồng đã có – bỏ qua"))); continue; }
            var signed = ImportRules.ParseDate(r.Get("signed"))!.Value; var start = ImportRules.ParseDate(r.Get("start")) ?? signed; var end = ImportRules.ParseDate(r.Get("end"))!.Value;
            var value = Math.Round(ImportRules.ParseNumber(r.Get("value"))!.Value); var vat = r.Get("vat").Length == 0 ? 10m : ImportRules.ParseNumber(r.Get("vat"))!.Value;
            var status = ImportRules.ContractStatusOf(r.Get("status")) switch { 2 => ContractStatus.Completed, 3 => ContractStatus.Terminated, 4 => ContractStatus.Liquidated, _ => ContractStatus.Active }; var vid = v.Id;
            apply[r.Line] = () => _db.Contracts.Add(new Contract
            {
                Number = r.Get("number"), Title = r.Get("title"), VendorId = vid, Value = value, VatPercent = vat, SignedDate = signed, StartDate = start, EndDate = end, PaymentTerms = N(r, "terms"),
                IsFramework = ImportRules.ParseYesNo(r.Get("framework")) == true, Status = status, CreatedById = me, CreatedAt = DateTime.Now, Terms = "Nhập từ hệ thống cũ ngày " + DateTime.Today.ToString("dd/MM/yyyy"),
                RetentionPercent = r.Get("retention").Length == 0 ? 0 : ImportRules.ParseNumber(r.Get("retention"))!.Value, RetentionCapPercent = r.Get("retcap").Length == 0 ? 5 : ImportRules.ParseNumber(r.Get("retcap"))!.Value,
                PerformanceSecurityAmount = r.Get("secamount").Length == 0 ? 0 : Math.Round(ImportRules.ParseNumber(r.Get("secamount"))!.Value), PerformanceSecurityRef = N(r, "secref"),
                PerformanceSecurityExpiry = ImportRules.ParseDate(r.Get("secexpiry")), WarrantyEndDate = ImportRules.ParseDate(r.Get("warranty")),
                LatePenaltyPercentPerDay = r.Get("penalty").Length == 0 ? 0.1m : ImportRules.ParseNumber(r.Get("penalty"))!.Value, LatePenaltyCapPercent = r.Get("pencap").Length == 0 ? 8 : ImportRules.ParseNumber(r.Get("pencap"))!.Value,
                AdvanceRecoveryStartPercent = r.Get("advstart").Length == 0 ? 0 : ImportRules.ParseNumber(r.Get("advstart"))!.Value, AdvanceRecoveryEndPercent = r.Get("advend").Length == 0 ? 100 : ImportRules.ParseNumber(r.Get("advend"))!.Value
            });
            lines.Add(new Line(r, Outcome.New, label, $"{v.Name} · {value.ToMoney()} đ"));
        }
        return new Plan(lines, apply);
    }

    private async Task<Plan> PlanStockAsync(List<ImportRow> rows)
    {
        var items = (await _db.Items.AsNoTracking().Select(i => new { i.Id, i.Code, i.Name }).ToListAsync()).ToDictionary(i => i.Code.ToUpperInvariant(), i => (i.Id, i.Name));
        var tracked = (await _db.ItemStockPolicies.AsNoTracking().Select(p => p.ItemId).ToListAsync()).ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = r.Get("item");
            (int Id, string Name) it = default;
            if (r.Get("item").Length > 0 && !items.TryGetValue(r.Get("item").ToUpperInvariant(), out it)) r.Errors.Add($"Không có mặt hàng mã «{r.Get("item")}» – nhập hàng hóa trước");
            if (!r.Ok) { lines.Add(Err(r, label)); continue; }
            label = $"{r.Get("item")} · {it.Name}";
            if (!tracked.Add(it.Id)) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Mặt hàng đã được theo dõi tồn kho – bỏ qua (sửa tại màn Tồn kho)"))); continue; }
            decimal D(string k) => r.Get(k).Length == 0 ? 0 : ImportRules.ParseNumber(r.Get(k))!.Value;
            var iid = it.Id; var from = ImportRules.ParseDate(r.Get("trackfrom")) ?? DateTime.Today; var lead = r.Get("lead").Length == 0 ? 14 : (int)ImportRules.ParseNumber(r.Get("lead"))!.Value;
            apply[r.Line] = () => _db.ItemStockPolicies.Add(new ItemStockPolicy { ItemId = iid, TrackFrom = from, Opening = D("opening"), ReorderPoint = D("reorder"), SafetyStock = D("safety"), ReorderQty = D("reorderqty"), LeadTimeDays = lead, Note = N(r, "note"), IsActive = true, UpdatedAt = DateTime.Now });
            lines.Add(new Line(r, Outcome.New, label, I18n.T("Tồn đầu kỳ {0}", D("opening").ToString("0.##"))));
        }
        return new Plan(lines, apply);
    }

    /// <summary>Mốc thanh toán: gắn vào hợp đồng đang hiệu lực; tổng tỷ lệ (đã có + trong file) của mỗi hợp đồng không quá 100%; số tiền tính từ giá trị hợp đồng gồm VAT như khi thêm tay</summary>
    private async Task<Plan> PlanMilestonesAsync(List<ImportRow> rows)
    {
        var contracts = (await _db.Contracts.AsNoTracking().Select(c => new { c.Id, c.Number, c.Value, c.VatPercent, c.Status }).ToListAsync()).ToDictionary(c => c.Number.ToUpperInvariant());
        var existing = (await _db.ContractMilestones.AsNoTracking().Select(m => new { m.ContractId, m.Name, m.Percent, m.SortOrder }).ToListAsync()).GroupBy(m => m.ContractId).ToDictionary(g => g.Key, g => g.ToList());
        var running = existing.ToDictionary(kv => kv.Key, kv => kv.Value.Sum(m => m.Percent));
        var nextSort = existing.ToDictionary(kv => kv.Key, kv => kv.Value.Max(m => m.SortOrder));
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("contract")} · {r.Get("name")}";
            var c = default(dynamic); var found = false;
            if (r.Get("contract").Length > 0)
            {
                if (contracts.TryGetValue(r.Get("contract").ToUpperInvariant(), out var cc)) { c = cc; found = true; if (cc.Status != ContractStatus.Active) r.Errors.Add("Hợp đồng không còn hiệu lực"); }
                else r.Errors.Add($"Không có hợp đồng số «{r.Get("contract")}» – nhập hợp đồng trước");
            }
            if (!r.Ok || !found) { lines.Add(Err(r, label)); continue; }
            int cid = c!.Id;
            if (existing.TryGetValue(cid, out var have) && have.Any(m => ImportRules.Norm(m.Name) == ImportRules.Norm(r.Get("name")))) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Hợp đồng đã có đợt này – bỏ qua"))); continue; }
            var pct = ImportRules.ParseNumber(r.Get("percent"))!.Value;
            var sum = running.GetValueOrDefault(cid);
            if (sum + pct > 100) { r.Errors.Add($"Tổng tỷ lệ các đợt của hợp đồng sẽ là {sum + pct:0.##}% (vượt 100%)"); lines.Add(Err(r, label)); continue; }
            running[cid] = sum + pct; nextSort[cid] = nextSort.GetValueOrDefault(cid) + 1; var sort = nextSort[cid];
            decimal value = c.Value, vat = c.VatPercent; var gross = Math.Round(value * (1 + vat / 100m), 0);
            var type = ImportRules.MilestoneTypeOf(r.Get("type")) == 1 ? PaymentType.Advance : PaymentType.Milestone;
            var due = ImportRules.ParseDate(r.Get("due")); var name = r.Get("name"); var cond = N(r, "condition");
            apply[r.Line] = () => _db.ContractMilestones.Add(new ContractMilestone { ContractId = cid, Name = name, Type = type, Percent = pct, Amount = Math.Round(gross * pct / 100m, 0), DueDate = due, Condition = cond, SortOrder = sort });
            lines.Add(new Line(r, Outcome.New, label, $"{pct:0.##}% = {Math.Round(gross * pct / 100m, 0).ToMoney()} đ"));
        }
        return new Plan(lines, apply);
    }

    private record ContractRef(int Id, string Number, ContractStatus Status);
    private async Task<Dictionary<string, ContractRef>> ContractsByNumberAsync() =>
        (await _db.Contracts.AsNoTracking().Select(c => new ContractRef(c.Id, c.Number, c.Status)).ToListAsync()).ToDictionary(c => c.Number.ToUpperInvariant());

    /// <summary>Tra hợp đồng của dòng; thêm lỗi nếu không có / đã đóng (chỉ nhận hợp đồng đang hiệu lực hoặc đã hoàn thành, chưa thanh lý)</summary>
    private static ContractRef? FindContract(ImportRow r, Dictionary<string, ContractRef> contracts, bool allowClosed = false)
    {
        if (r.Get("contract").Length == 0) return null;
        if (!contracts.TryGetValue(r.Get("contract").ToUpperInvariant(), out var c)) { r.Errors.Add($"Không có hợp đồng số «{r.Get("contract")}» – nhập hợp đồng trước"); return null; }
        if (!allowClosed && c.Status is not (ContractStatus.Active or ContractStatus.Completed)) { r.Errors.Add("Hợp đồng đã thanh lý / chấm dứt"); return null; }
        return c;
    }

    /// <summary>Bảo lãnh tạm ứng / bảo hành / thực hiện của hợp đồng. Bảo lãnh tạm ứng còn hiệu lực, đủ giá trị là điều kiện để đề nghị thanh toán tạm ứng.</summary>
    private async Task<Plan> PlanGuaranteesAsync(List<ImportRow> rows)
    {
        var contracts = await ContractsByNumberAsync();
        var have = (await _db.ContractGuarantees.AsNoTracking().Select(g => new { g.ContractId, g.Type, g.Reference, g.Amount, g.ExpiryDate }).ToListAsync())
            .Select(g => GKey(g.ContractId, (int)g.Type, g.Reference, g.Amount, g.ExpiryDate)).ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("contract")} · {r.Get("type")} · {r.Get("ref")}";
            var c = FindContract(r, contracts);
            if (!r.Ok || c == null) { lines.Add(Err(r, label)); continue; }
            var type = (GuaranteeType)ImportRules.GuaranteeTypeOf(r.Get("type"))!.Value; var amount = Math.Round(ImportRules.ParseNumber(r.Get("amount"))!.Value);
            var expiry = ImportRules.ParseDate(r.Get("expiry"))!.Value; var released = ImportRules.ParseDate(r.Get("released")); var reference = N(r, "ref");
            if (!have.Add(GKey(c.Id, (int)type, reference, amount, expiry))) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Hợp đồng đã có bảo lãnh này – bỏ qua"))); continue; }
            var cid = c.Id; var bank = N(r, "bank"); var note = N(r, "note");
            apply[r.Line] = () => _db.ContractGuarantees.Add(new ContractGuarantee { ContractId = cid, Type = type, Amount = amount, Reference = reference, Bank = bank, ExpiryDate = expiry, ReleasedAt = released, Note = note ?? "Nhập từ hệ thống cũ" });
            lines.Add(new Line(r, Outcome.New, label, $"{amount.ToMoney()} đ · " + (expiry < DateTime.Today ? I18n.T("đã hết hạn {0:dd/MM/yyyy}", expiry) : I18n.T("hiệu lực đến {0:dd/MM/yyyy}", expiry)) + (released != null ? " · " + I18n.T("đã giải tỏa") : "")));
        }
        return new Plan(lines, apply);
    }
    private static string GKey(int contractId, int type, string? reference, decimal amount, DateTime expiry) =>
        $"{contractId}|{type}|" + (string.IsNullOrWhiteSpace(reference) ? $"{amount:0}|{expiry:yyyyMMdd}" : ImportRules.Norm(reference));

    /// <summary>Điều khoản hợp đồng, kể cả điều khoản phạt chi tiết (phạt chất lượng, vi phạm, thời hạn khắc phục…): ghi thành điều khoản của hợp đồng, in cùng hợp đồng</summary>
    private async Task<Plan> PlanClausesAsync(List<ImportRow> rows)
    {
        var contracts = await ContractsByNumberAsync();
        var have = (await _db.ContractClauses.AsNoTracking().Select(c => new { c.ContractId, c.Title, c.SortOrder }).ToListAsync()).GroupBy(c => c.ContractId).ToDictionary(g => g.Key, g => g.ToList());
        var titles = have.SelectMany(kv => kv.Value.Select(c => (kv.Key, ImportRules.Norm(c.Title)))).ToHashSet();
        var sort = have.ToDictionary(kv => kv.Key, kv => kv.Value.Max(c => c.SortOrder));
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("contract")} · {r.Get("title")}";
            var c = FindContract(r, contracts);
            if (!r.Ok || c == null) { lines.Add(Err(r, label)); continue; }
            if (!titles.Add((c.Id, ImportRules.Norm(r.Get("title"))))) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Hợp đồng đã có điều khoản cùng tiêu đề – bỏ qua"))); continue; }
            sort[c.Id] = sort.GetValueOrDefault(c.Id) + 1; var so = sort[c.Id]; var cid = c.Id; var title = r.Get("title"); var text = r.Get("text");
            apply[r.Line] = () => _db.ContractClauses.Add(new ContractClause { ContractId = cid, Title = title, Text = text, Deviates = false, SortOrder = so });
            lines.Add(new Line(r, Outcome.New, label, null));
        }
        return new Plan(lines, apply);
    }

    /// <summary>Công thức điều chỉnh giá Pn = P0 × (a + Σ bi × Ii/I0i): mỗi dòng một thành phần; tổng tỷ trọng không quá 1</summary>
    private async Task<Plan> PlanPriceFormulaAsync(List<ImportRow> rows)
    {
        var contracts = await ContractsByNumberAsync();
        var have = (await _db.ContractPriceIndices.AsNoTracking().Select(i => new { i.ContractId, i.Name, i.Weight, i.SortOrder }).ToListAsync()).GroupBy(i => i.ContractId).ToDictionary(g => g.Key, g => g.ToList());
        var names = have.SelectMany(kv => kv.Value.Select(i => (kv.Key, ImportRules.Norm(i.Name)))).ToHashSet();
        var weights = have.ToDictionary(kv => kv.Key, kv => kv.Value.Sum(i => i.Weight));
        var sort = have.ToDictionary(kv => kv.Key, kv => kv.Value.Max(i => i.SortOrder));
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("contract")} · {r.Get("name")}";
            var c = FindContract(r, contracts);
            if (!r.Ok || c == null) { lines.Add(Err(r, label)); continue; }
            if (names.Contains((c.Id, ImportRules.Norm(r.Get("name"))))) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Hợp đồng đã có thành phần này – bỏ qua"))); continue; }
            var w = ImportRules.ParseNumber(r.Get("weight"))!.Value; var sum = weights.GetValueOrDefault(c.Id);
            if (sum + w > 1) { r.Errors.Add($"Tổng tỷ trọng các thành phần của hợp đồng sẽ là {sum + w:0.####} (vượt 1)"); lines.Add(Err(r, label)); continue; }
            names.Add((c.Id, ImportRules.Norm(r.Get("name")))); weights[c.Id] = sum + w; sort[c.Id] = sort.GetValueOrDefault(c.Id) + 1; var so = sort[c.Id];
            var cid = c.Id; var name = r.Get("name"); var bi = ImportRules.ParseNumber(r.Get("base"))!.Value;
            apply[r.Line] = () => _db.ContractPriceIndices.Add(new ContractPriceIndex { ContractId = cid, Name = name, Weight = w, BaseIndex = bi, SortOrder = so });
            lines.Add(new Line(r, Outcome.New, label, $"b = {w:0.####} · I0 = {bi:0.####} · " + I18n.T("phần cố định còn {0:0.####}", 1 - weights[c.Id])));
        }
        return new Plan(lines, apply);
    }

    /// <summary>Các kỳ điều chỉnh giá đã phát sinh: hệ số tính từ công thức và chỉ số kỳ như khi lập tay. Mặc định «Chờ duyệt» (đi qua quy trình duyệt); «Đã duyệt» chỉ cho kỳ chưa thanh toán ở hệ thống cũ.</summary>
    private async Task<Plan> PlanPriceAdjustmentsAsync(List<ImportRow> rows)
    {
        var contracts = await ContractsByNumberAsync();
        var indices = (await _db.ContractPriceIndices.AsNoTracking().OrderBy(i => i.SortOrder).ToListAsync()).GroupBy(i => i.ContractId).ToDictionary(g => g.Key, g => g.ToList());
        var settled = (await _db.ContractSettlements.AsNoTracking().Where(s => s.Status != SettlementStatus.Rejected).Select(s => s.ContractId).ToListAsync()).ToHashSet();
        var periods = (await _db.ContractPriceAdjustments.AsNoTracking().Where(a => a.Status != SettlementStatus.Rejected).Select(a => new { a.ContractId, a.Period }).ToListAsync()).Select(a => (a.ContractId, ImportRules.Norm(a.Period))).ToHashSet();
        // đánh số liên tiếp trong cùng một lần nhập (số mới chưa được lưu nên không thể hỏi lại cơ sở dữ liệu cho từng dòng)
        var (head0, digits) = DocNumbers.HeadOf("DCG", DateTime.Today); var head = (LegalEntities.NumberPrefix.Value ?? "") + head0;
        var used = (await _db.ContractPriceAdjustments.IgnoreQueryFilters().AsNoTracking().Select(a => a.Number).ToListAsync()).ToHashSet(); var seq = used.Count(x => x.StartsWith(head)) + 1;
        string NextNo() { string no; do no = head + (seq++).ToString().PadLeft(digits, '0'); while (!used.Add(no)); return no; }
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>(); var me = User.GetUserId();
        foreach (var r in rows)
        {
            var label = $"{r.Get("contract")} · {r.Get("period")}";
            var c = FindContract(r, contracts);
            List<ContractPriceIndex>? idx = null;
            if (c != null)
            {
                if (settled.Contains(c.Id)) r.Errors.Add("Hợp đồng đã quyết toán – không thêm kỳ điều chỉnh");
                else if (!indices.TryGetValue(c.Id, out idx) || idx.Count == 0) r.Errors.Add("Hợp đồng chưa có công thức điều chỉnh giá – nhập công thức trước");
            }
            Dictionary<string, decimal>? cur = null;
            if (r.Ok && c != null && idx != null && r.Get("indices").Length > 0)
            {
                cur = ImportRules.ParseIndices(r.Get("indices")).Values;
                var missing = idx.Where(i => !cur.ContainsKey(ImportRules.Norm(i.Name))).Select(i => i.Name).ToList();
                var unknown = cur.Keys.Where(k => !idx.Any(i => ImportRules.Norm(i.Name) == k)).ToList();
                if (missing.Count > 0) r.Errors.Add("Thiếu chỉ số kỳ cho: " + string.Join(", ", missing));
                if (unknown.Count > 0) r.Errors.Add("Thành phần không có trong công thức: " + string.Join(", ", unknown));
            }
            if (!r.Ok || c == null || idx == null || cur == null) { lines.Add(Err(r, label)); continue; }
            if (!periods.Add((c.Id, ImportRules.Norm(r.Get("period"))))) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Hợp đồng đã có kỳ điều chỉnh này – bỏ qua"))); continue; }
            var byId = idx.ToDictionary(i => i.Id, i => cur[ImportRules.Norm(i.Name)]);
            var factor = ContractClose.Factor(idx, byId); var baseAmount = Math.Round(ImportRules.ParseNumber(r.Get("base"))!.Value);
            var amount = Math.Round(baseAmount * (factor - 1), 0, MidpointRounding.AwayFromZero);
            var approved = ImportRules.AdjustmentStatusOf(r.Get("status")) == 2; var no = NextNo(); var cid = c.Id; var period = r.Get("period");
            var text = ContractClose.IndicesText(idx, byId); var note = N(r, "note");
            apply[r.Line] = () => _db.ContractPriceAdjustments.Add(new ContractPriceAdjustment
            {
                Number = no, ContractId = cid, Period = period.Length > 100 ? period[..100] : period, BaseAmount = baseAmount, Factor = factor, Amount = amount, Indices = text,
                Note = note, Status = approved ? SettlementStatus.Approved : SettlementStatus.Pending, CreatedById = me, CreatedAt = DateTime.Now,
                DecidedById = approved ? me : null, DecidedAt = approved ? DateTime.Now : null, DecisionNote = approved ? "Nhập từ hệ thống cũ (đã duyệt)" : null
            });
            lines.Add(new Line(r, Outcome.New, label, $"{no} · " + I18n.T("hệ số {0}", factor.ToString("0.######")) + $" · {amount.ToMoney()} đ · " + (approved ? I18n.T("đã duyệt") : I18n.T("chờ duyệt"))));
        }
        return new Plan(lines, apply);
    }

    /// <summary>Nghĩa vụ hợp đồng (nộp báo cáo, bảo trì, đào tạo…): chờ / đã hoàn thành / miễn; người phụ trách theo tên đăng nhập</summary>
    private async Task<Plan> PlanObligationsAsync(List<ImportRow> rows)
    {
        var contracts = await ContractsByNumberAsync();
        var users = (await _db.Users.AsNoTracking().Where(u => u.IsActive).Select(u => new { u.Id, u.Username }).ToListAsync()).ToDictionary(u => u.Username.ToUpperInvariant(), u => u.Id);
        var have = (await _db.ContractObligations.AsNoTracking().Select(o => new { o.ContractId, o.Title, o.DueDate }).ToListAsync()).Select(o => (o.ContractId, ImportRules.Norm(o.Title), o.DueDate.Date)).ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("contract")} · {r.Get("title")}";
            var c = FindContract(r, contracts); int? owner = null;
            if (r.Get("owner").Length > 0) { if (users.TryGetValue(r.Get("owner").ToUpperInvariant(), out var uid)) owner = uid; else r.Errors.Add($"Không có người dùng đang hoạt động «{r.Get("owner")}»"); }
            if (!r.Ok || c == null) { lines.Add(Err(r, label)); continue; }
            var due = ImportRules.ParseDate(r.Get("due"))!.Value;
            if (!have.Add((c.Id, ImportRules.Norm(r.Get("title")), due))) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Hợp đồng đã có nghĩa vụ này (cùng hạn) – bỏ qua"))); continue; }
            var party = ImportRules.ObligationPartyOf(r.Get("party")) == 1 ? ObligationParty.Buyer : ObligationParty.Vendor;
            var st = r.Get("status").Length == 0 ? 1 : ImportRules.ObligationStatusOf(r.Get("status"))!.Value;
            var status = st switch { 2 => ObligationStatus.Done, 3 => ObligationStatus.Waived, _ => ObligationStatus.Open };
            var done = st == 1 ? (DateTime?)null : ImportRules.ParseDate(r.Get("completed")) ?? due;
            var repeat = r.Get("repeat").Length == 0 ? 0 : (int)ImportRules.ParseNumber(r.Get("repeat"))!.Value; var cid = c.Id; var title = r.Get("title"); var note = N(r, "note");
            apply[r.Line] = () => _db.ContractObligations.Add(new ContractObligation { ContractId = cid, Title = title, Party = party, DueDate = due, RepeatMonths = repeat, OwnerUserId = owner, Status = status, CompletedAt = done, Note = note });
            lines.Add(new Line(r, Outcome.New, label, $"{due:dd/MM/yyyy} · " + I18n.T(status switch { ObligationStatus.Done => "đã hoàn thành", ObligationStatus.Waived => "miễn / hủy", _ => "đang chờ" })));
        }
        return new Plan(lines, apply);
    }

    /// <summary>Chỉ tiêu KPI / SLA của hợp đồng (định nghĩa; kết quả đo nhập ở loại «Kết quả đo KPI»)</summary>
    private async Task<Plan> PlanKpisAsync(List<ImportRow> rows)
    {
        var contracts = await ContractsByNumberAsync();
        var have = (await _db.ContractKpis.AsNoTracking().Select(k => new { k.ContractId, k.Name }).ToListAsync()).Select(k => (k.ContractId, ImportRules.Norm(k.Name))).ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("contract")} · {r.Get("name")}";
            var c = FindContract(r, contracts);
            if (!r.Ok || c == null) { lines.Add(Err(r, label)); continue; }
            if (!have.Add((c.Id, ImportRules.Norm(r.Get("name"))))) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Hợp đồng đã có chỉ tiêu này – bỏ qua"))); continue; }
            var cid = c.Id; var name = r.Get("name"); var unit = N(r, "unit"); var target = ImportRules.ParseNumber(r.Get("target"))!.Value;
            var higher = r.Get("higher").Length == 0 || ImportRules.ParseYesNo(r.Get("higher")) == true; var pen = r.Get("penalty").Length == 0 ? 0 : ImportRules.ParseNumber(r.Get("penalty"))!.Value;
            apply[r.Line] = () => _db.ContractKpis.Add(new ContractKpi { ContractId = cid, Name = name, Unit = unit, Target = target, HigherIsBetter = higher, PenaltyPercent = pen });
            lines.Add(new Line(r, Outcome.New, label, $"{(higher ? "≥" : "≤")} {target:0.##} {unit}".Trim() + (pen > 0 ? $" · {I18n.T("phạt")} {pen:0.##}%" : "")));
        }
        return new Plan(lines, apply);
    }

    /// <summary>Kết quả đo KPI theo kỳ (mỗi kỳ một kết quả cho mỗi chỉ tiêu); chỉ dùng để gợi ý mức phạt khi quyết toán, không tự trừ tiền</summary>
    private async Task<Plan> PlanKpiReadingsAsync(List<ImportRow> rows)
    {
        var contracts = await ContractsByNumberAsync(); var me = User.GetUserId();
        var kpis = (await _db.ContractKpis.AsNoTracking().Select(k => new { k.Id, k.ContractId, k.Name }).ToListAsync()).GroupBy(k => k.ContractId).ToDictionary(g => g.Key, g => g.ToList());
        var have = (await _db.ContractKpiReadings.AsNoTracking().Select(x => new { x.KpiId, x.Period }).ToListAsync()).Select(x => (x.KpiId, ImportRules.Norm(x.Period))).ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        foreach (var r in rows)
        {
            var label = $"{r.Get("contract")} · {r.Get("kpi")} · {r.Get("period")}";
            var c = FindContract(r, contracts); int kid = 0;
            if (c != null && r.Get("kpi").Length > 0)
            {
                var k = kpis.GetValueOrDefault(c.Id)?.FirstOrDefault(x => ImportRules.Norm(x.Name) == ImportRules.Norm(r.Get("kpi")));
                if (k == null) r.Errors.Add($"Hợp đồng chưa có chỉ tiêu «{r.Get("kpi")}» – nhập chỉ tiêu trước"); else kid = k.Id;
            }
            if (!r.Ok || c == null) { lines.Add(Err(r, label)); continue; }
            if (!have.Add((kid, ImportRules.Norm(r.Get("period"))))) { lines.Add(new Line(r, Outcome.Exists, label, I18n.T("Kỳ này đã có kết quả đo – bỏ qua"))); continue; }
            var value = ImportRules.ParseNumber(r.Get("value"))!.Value; var period = r.Get("period"); var note = N(r, "note");
            apply[r.Line] = () => _db.ContractKpiReadings.Add(new ContractKpiReading { KpiId = kid, Period = period, Value = value, Note = note, EnteredById = me, EnteredAt = DateTime.Now });
            lines.Add(new Line(r, Outcome.New, label, value.ToString("0.####")));
        }
        return new Plan(lines, apply);
    }

    /// <summary>Biên bản nghiệm thu dịch vụ nhiều dòng (gom theo số biên bản). «Đã xác nhận» là căn cứ để đề nghị thanh toán đợt nên chỉ Quản trị / Giám đốc nhập; một dòng lỗi thì cả biên bản không được nhập.</summary>
    private async Task<Plan> PlanServiceEntriesAsync(List<ImportRow> rows)
    {
        var contracts = await ContractsByNumberAsync(); var me = User.GetUserId();
        var existing = (await _db.ServiceEntries.AsNoTracking().Select(s => s.Number).ToListAsync()).Select(x => x.ToUpperInvariant()).ToHashSet();
        var milestones = (await _db.ContractMilestones.AsNoTracking().Select(m => new { m.Id, m.ContractId, m.Name }).ToListAsync()).GroupBy(m => m.ContractId).ToDictionary(g => g.Key, g => g.ToList());
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>();
        string Common(ImportRow r) => string.Join("|", r.Get("contract").ToUpperInvariant(), ImportRules.ParseDate(r.Get("from"))?.ToString("yyyyMMdd") ?? r.Get("from"), ImportRules.ParseDate(r.Get("to"))?.ToString("yyyyMMdd") ?? r.Get("to"), ImportRules.Norm(r.Get("title")), ImportRules.Norm(r.Get("milestone")), ImportRules.ServiceEntryStatusOf(r.Get("status")));
        var groups = rows.GroupBy(r => r.Get("number").ToUpperInvariant()).ToList();
        foreach (var g in groups.Where(g => g.Key.Length > 0))
        {
            var first = g.First();
            foreach (var r in g)
            {
                if (r != first && Common(r) != Common(first)) r.Errors.Add($"Thông tin chung (hợp đồng, kỳ, tiêu đề, đợt, trạng thái) khác dòng {first.Line} cùng biên bản");
                if (r.Get("contract").Length > 0 && !contracts.ContainsKey(r.Get("contract").ToUpperInvariant())) r.Errors.Add($"Không có hợp đồng số «{r.Get("contract")}» – nhập hợp đồng trước");
                else if (r.Get("contract").Length > 0 && contracts[r.Get("contract").ToUpperInvariant()].Status is not (ContractStatus.Active or ContractStatus.Completed)) r.Errors.Add("Hợp đồng đã thanh lý / chấm dứt");
            }
        }
        foreach (var g in groups)
        {
            string RowLabel(ImportRow r) => $"{r.Get("number")} · {r.Get("desc")}";
            if (g.Key.Length == 0) { foreach (var r in g) lines.Add(Err(r, "(thiếu số biên bản)")); continue; }
            var f = g.First(); int? msId = null;
            var bad = g.Where(r => !r.Ok).ToList();
            if (bad.Count == 0 && f.Get("milestone").Length > 0)
            {
                var cid0 = contracts[f.Get("contract").ToUpperInvariant()].Id;
                var m = milestones.GetValueOrDefault(cid0)?.FirstOrDefault(x => ImportRules.Norm(x.Name) == ImportRules.Norm(f.Get("milestone")));
                if (m == null) { f.Errors.Add($"Hợp đồng chưa có đợt thanh toán «{f.Get("milestone")}» – nhập mốc thanh toán trước"); bad = g.Where(r => !r.Ok).ToList(); } else msId = m.Id;
            }
            var specs = bad.Count == 0 ? g.Select((r, i) => new { i, Desc = r.Get("desc"), Unit = N(r, "unit"), Qty = ImportRules.ParseNumber(r.Get("qty"))!.Value, Price = Math.Round(ImportRules.ParseNumber(r.Get("price"))!.Value),
                Ok = r.Get("accepted").Length == 0 || ImportRules.ParseYesNo(r.Get("accepted")) == true, Note = N(r, "note") }).ToList() : null;
            var confirmed = (ImportRules.ServiceEntryStatusOf(f.Get("status")) ?? 2) == 2;
            if (bad.Count == 0 && confirmed && !specs!.Any(s => s.Ok && Math.Round(s.Qty * s.Price) > 0)) { f.Errors.Add("Biên bản «Đã xác nhận» phải có ít nhất một dòng đạt yêu cầu và có giá trị"); bad = g.Where(r => !r.Ok).ToList(); }
            if (bad.Count > 0)
            {
                foreach (var r in g) { if (r.Ok) r.Errors.Add($"Cùng biên bản với dòng {bad[0].Line} đang lỗi – biên bản được nhập nguyên vẹn hoặc không"); lines.Add(Err(r, RowLabel(r))); }
                continue;
            }
            if (!existing.Add(g.Key)) { foreach (var r in g) lines.Add(new Line(r, Outcome.Exists, RowLabel(r), I18n.T("Số biên bản đã có – bỏ qua"))); continue; }
            var cid = contracts[f.Get("contract").ToUpperInvariant()].Id; var num = f.Get("number"); var title = f.Get("title");
            var from = ImportRules.ParseDate(f.Get("from"))!.Value; var to = ImportRules.ParseDate(f.Get("to"))!.Value;
            var total = specs!.Where(s => s.Ok).Sum(s => Math.Round(s.Qty * s.Price)); var status = confirmed ? ServiceEntryStatus.Confirmed : ServiceEntryStatus.Draft; var mid = msId;
            apply[f.Line] = () =>
            {
                var e = new ServiceEntry { Number = num, ContractId = cid, MilestoneId = mid, PeriodFrom = from, PeriodTo = to, Title = title, Description = "Nhập từ hệ thống cũ ngày " + DateTime.Today.ToString("dd/MM/yyyy"), Status = status, CreatedById = me, CreatedAt = DateTime.Now,
                    DecidedById = confirmed ? me : null, DecidedAt = confirmed ? DateTime.Now : null, DecisionNote = confirmed ? "Nhập từ hệ thống cũ (đã xác nhận)" : null };
                foreach (var s in specs!) e.Lines.Add(new ServiceEntryLine { Description = s.Desc, Unit = s.Unit, Quantity = s.Qty, UnitPrice = s.Price, Amount = Math.Round(s.Qty * s.Price), Accepted = s.Ok, Note = s.Note });
                _db.ServiceEntries.Add(e);
            };
            foreach (var r in g) lines.Add(new Line(r, Outcome.New, RowLabel(r), r == f ? $"{specs!.Count} " + I18n.T("dòng") + $" · {total.ToMoney()} đ · " + I18n.T(confirmed ? "đã xác nhận" : "nháp") : null));
        }
        return new Plan(lines.OrderBy(l => l.Row.Line).ToList(), apply);
    }

    /// <summary>PO nhiều dòng: gom theo số PO; thông tin chung phải nhất quán; PO có một dòng lỗi thì cả PO không được nhập</summary>
    private async Task<Plan> PlanPosAsync(List<ImportRow> rows)
    {
        var vendors = await VendorsByTaxAsync();
        var items = (await _db.Items.AsNoTracking().Select(i => new { i.Id, i.Code }).ToListAsync()).ToDictionary(i => i.Code.ToUpperInvariant(), i => i.Id);
        var existing = (await _db.PurchaseOrders.AsNoTracking().Select(p => p.Number).ToListAsync()).Select(x => x.ToUpperInvariant()).ToHashSet();
        var lines = new List<Line>(); var apply = new Dictionary<int, Action>(); var me = User.GetUserId();
        var groups = rows.GroupBy(r => r.Get("number").ToUpperInvariant()).ToList();
        foreach (var g in groups.Where(g => g.Key.Length > 0))
        {
            var first = g.First();
            foreach (var r in g)
            {
                if (r.Get("item").Length > 0 && !items.ContainsKey(r.Get("item").ToUpperInvariant())) r.Errors.Add($"Không có mặt hàng mã «{r.Get("item")}»");
                if (r.Get("tax").Length > 0 && !vendors.ContainsKey(TaxCode.Normalize(r.Get("tax")))) r.Errors.Add($"Chưa có NCC mã số thuế {r.Get("tax")} – nhập danh sách NCC trước");
                if (r != first)
                    foreach (var (k, label) in new[] { ("tax", "mã số thuế NCC"), ("orderdate", "ngày đặt"), ("deliverydate", "ngày giao"), ("vat", "VAT"), ("terms", "điều khoản thanh toán") })
                        if (!string.Equals(Norm2(r, k), Norm2(first, k), StringComparison.OrdinalIgnoreCase)) r.Errors.Add($"Khác {label} so với dòng {first.Line} cùng PO");
            }
        }
        foreach (var g in groups)
        {
            var bad = g.Where(r => !r.Ok).ToList();
            if (g.Key.Length == 0) { foreach (var r in g) lines.Add(Err(r, "(thiếu số PO)")); continue; }
            if (bad.Count > 0)
            {
                foreach (var r in g) { if (r.Ok) r.Errors.Add($"Cùng PO với dòng {bad[0].Line} đang lỗi – PO được nhập nguyên vẹn hoặc không"); lines.Add(Err(r, $"{r.Get("number")} · {r.Get("desc")}")); }
                continue;
            }
            if (!existing.Add(g.Key)) { foreach (var r in g) lines.Add(new Line(r, Outcome.Exists, $"{r.Get("number")} · {r.Get("desc")}", I18n.T("Số PO đã có – bỏ qua"))); continue; }
            var f = g.First(); var vendor = vendors[TaxCode.Normalize(f.Get("tax"))];
            var vat = f.Get("vat").Length == 0 ? 10m : ImportRules.ParseNumber(f.Get("vat"))!.Value;
            var od = ImportRules.ParseDate(f.Get("orderdate"))!.Value; var dl = ImportRules.ParseDate(f.Get("deliverydate"))!.Value;
            var specs = g.Select((r, i) => (r, i)).Select(x => new { x.i, Item = x.r.Get("item").Length == 0 ? (int?)null : items[x.r.Get("item").ToUpperInvariant()], Desc = x.r.Get("desc"), Unit = N(x.r, "unit"),
                Qty = ImportRules.ParseNumber(x.r.Get("qty"))!.Value, Price = Math.Round(ImportRules.ParseNumber(x.r.Get("price"))!.Value), Rec = x.r.Get("received").Length == 0 ? 0 : ImportRules.ParseNumber(x.r.Get("received"))!.Value }).ToList();
            var status = specs.All(s => s.Rec >= s.Qty) ? PoStatus.Received : specs.Any(s => s.Rec > 0) ? PoStatus.PartiallyReceived : PoStatus.Issued;
            var num = f.Get("number"); var terms = N(f, "terms"); var vid = vendor.Id; var note = "Nhập từ hệ thống cũ ngày " + DateTime.Today.ToString("dd/MM/yyyy") + (N(f, "note") is string n ? " – " + n : "");
            apply[f.Line] = () =>
            {
                var po = new PurchaseOrder { Number = num, VendorId = vid, BuyerId = me, OrderDate = od, DeliveryDate = dl, VatPercent = vat, PaymentTerms = terms, Status = status, IssuedAt = od, Notes = note, CreatedAt = DateTime.Now };
                foreach (var s in specs) po.Lines.Add(new PurchaseOrderLine { ItemId = s.Item, Description = s.Desc.Length > 300 ? s.Desc[..300] : s.Desc, Unit = s.Unit, Quantity = s.Qty, UnitPrice = s.Price, ReceivedQuantity = s.Rec, SortOrder = s.i });
                po.Recalculate(); _db.PurchaseOrders.Add(po);
            };
            foreach (var r in g) lines.Add(new Line(r, Outcome.New, $"{r.Get("number")} · {r.Get("desc")}", r == f ? $"{vendor.Name} · {specs.Count} dòng · " + I18n.T(status.GetDisplayName()) : null));
        }
        return new Plan(lines.OrderBy(l => l.Row.Line).ToList(), apply);
    }

    private static string Norm2(ImportRow r, string k) => k is "orderdate" or "deliverydate" ? (ImportRules.ParseDate(r.Get(k))?.ToString("yyyyMMdd") ?? r.Get(k)) : k == "vat" ? (r.Get(k).Length == 0 ? "10" : (ImportRules.ParseNumber(r.Get(k)) ?? 0).ToString("0.##")) : r.Get(k);
}
