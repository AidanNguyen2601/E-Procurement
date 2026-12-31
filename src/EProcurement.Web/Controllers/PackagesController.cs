using System.ComponentModel.DataAnnotations;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class PackageForm
{
    public int Id { get; set; }
    public string Number { get; set; } = "(tự sinh khi lưu)";
    [Required(ErrorMessage = "Nhập tên gói"), StringLength(200)][Display(Name = "Tên gói mua sắm")] public string Title { get; set; } = string.Empty;
    [Display(Name = "Đề nghị mua hàng trong gói")] public List<int> PrIds { get; set; } = new();
    [Range(0, 1_000_000_000_000)][Display(Name = "Giá gói (trước VAT)")] public decimal Budget { get; set; }
    [StringLength(200)][Display(Name = "Nguồn vốn")] public string? FundingSource { get; set; } = "Ngân sách hoạt động";
    [Required(ErrorMessage = "Chọn lĩnh vực của gói"), StringLength(100)][Display(Name = "Lĩnh vực mua sắm")] public string? Field { get; set; }
    [Display(Name = "Hình thức lựa chọn NCC")] public ProcurementMethod Method { get; set; } = ProcurementMethod.CompetitiveQuotation;
    [StringLength(1000)][Display(Name = "Lý do chọn hình thức")] public string? MethodReason { get; set; }
    [Display(Name = "Phương thức")] public EnvelopeMethod EnvelopeMethod { get; set; } = EnvelopeMethod.OneEnvelope;
    [Display(Name = "Lĩnh vực khác của gói")] public List<string> ExtraFields { get; set; } = new();
    [StringLength(100)][Display(Name = "Loại hợp đồng")] public string? ContractType { get; set; } = "Trọn gói";
    [Range(1, 3650)][Display(Name = "Thời gian thực hiện HĐ (ngày)")] public int ContractDurationDays { get; set; } = 30;
    [DataType(DataType.Date)][Display(Name = "Thời gian bắt đầu tổ chức LCNT")] public DateTime PlannedStart { get; set; } = DateTime.Today.AddDays(7);
    [StringLength(200)][Display(Name = "Tổ triển khai")] public string? Team { get; set; }
    [StringLength(1000)][Display(Name = "Ghi chú")] public string? Note { get; set; }

    // hiển thị
    public List<PurchaseRequest> Available { get; set; } = new();
    public decimal Estimate { get; set; }
    public ProcurementMethod? Suggested { get; set; }
    public bool HasReference { get; set; }
}

/// <summary>Quản lý gói mua sắm: gom PR đã duyệt → gói (giá gói, hình thức, phương thức…) → đưa vào KHLCNT → lập hồ sơ lựa chọn NCC</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director)]
public partial class PackagesController : ProcControllerBase
{
    public PackagesController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(PackageStatus? status, ProcurementMethod? method, string? q, string? field, int? year = null, DateTime? from = null, DateTime? to = null, int? buyerId = null)
    {
        var range = DateFilter.Resolve(year, from, to);
        var query = Db.ProcurementPackages.AsNoTracking().Include(p => p.SelectionPlan).Include(p => p.Buyer).Between(p => p.CreatedAt, range);
        if (buyerId.HasValue) query = query.Where(p => p.BuyerId == buyerId);
        ViewBag.Range = range; ViewBag.BuyerId = buyerId;
        ViewBag.Buyers = await Db.Users.AsNoTracking().Where(u => u.Role == AppRoles.Buyer || u.Role == AppRoles.Admin).OrderBy(u => u.FullName).Select(u => new KeyValuePair<int, string>(u.Id, u.FullName)).ToListAsync();
        if (status.HasValue) query = query.Where(p => p.Status == status);
        if (method.HasValue) query = query.Where(p => p.Method == method);
        if (!string.IsNullOrEmpty(field)) query = query.Where(p => p.Field == field || p.ExtraFields.Any(f => f.Field == field));
        if (!string.IsNullOrWhiteSpace(q)) { var k = q.Trim(); query = query.Where(p => p.Number.Contains(k) || p.Title.Contains(k) || p.PurchaseRequests.Any(r => r.Number.Contains(k))); }
        ViewBag.Status = status; ViewBag.Method = method; ViewBag.Q = q; ViewBag.Field = field;
        ViewBag.Waiting = await AvailablePrs().CountAsync();
        query = await CustomFilterAsync(CustomFieldTarget.Package, query, p => p.Id);
        var pageItems = await query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).PageAsync(this);
        await CustomValuesAsync(pageItems.Select(p => p.Id));
        // Danh sách chỉ cần số đề nghị của từng gói: nạp riêng (thay vì Include toàn bộ đề nghị của mọi gói)
        var pkgIds = pageItems.Select(p => p.Id).ToList();
        var prNums = await Db.PurchaseRequests.AsNoTracking().Where(r => r.PackageId != null && pkgIds.Contains(r.PackageId.Value)).Select(r => new { r.PackageId, r.Id, r.Number }).ToListAsync();
        foreach (var p in pageItems) p.PurchaseRequests = prNums.Where(r => r.PackageId == p.Id).Select(r => new PurchaseRequest { Id = r.Id, Number = r.Number }).ToList();
        return View(pageItems);
    }

    /// <summary>Giá dự toán – giá chọn – hợp đồng / đơn hàng – giá thực tế của một gói mua sắm (mọi hình thức)</summary>
    public async Task<IActionResult> Actuals(int id, bool csv = false)
    {
        var v = await HttpContext.RequestServices.GetRequiredService<PackageActualsService>().BuildAsync(id);
        if (v == null) return NotFound();
        if (csv)
        {
            var sb = new System.Text.StringBuilder("Mã;Hạng mục;ĐVT;KL dự toán;Đơn giá dự toán;Thành tiền dự toán;KL hợp đồng / đơn hàng;Đơn giá;Thành tiền;KL thực tế;Thành tiền thực tế;Dự toán phần đã làm\r\n");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string Q(string? x) => x != null && (x.Contains(';') || x.Contains('"')) ? "\"" + x.Replace("\"", "\"\"") + "\"" : x ?? "";
            foreach (var r in v.Result.Rows)
                sb.Append(r.Code).Append(';').Append(Q(r.Name)).Append(';').Append(Q(r.IsGroup ? "" : r.Unit)).Append(';')
                  .Append(r.IsGroup ? "" : r.EstQuantity.ToString("0.###", inv)).Append(';').Append(r.IsGroup ? "" : r.EstUnitPrice.ToString("0", inv)).Append(';').Append(r.EstAmount.ToString("0", inv)).Append(';')
                  .Append(r.IsGroup ? "" : r.ContractQuantity.ToString("0.###", inv)).Append(';').Append(r.IsGroup ? "" : r.ContractUnitPrice.ToString("0", inv)).Append(';').Append(r.ContractAmount.ToString("0", inv)).Append(';')
                  .Append(r.IsGroup ? "" : r.ActualQuantity.ToString("0.###", inv)).Append(';').Append(r.ActualAmount.ToString("0", inv)).Append(';').Append(r.EstForActual.ToString("0", inv)).Append("\r\n");
            return File(new System.Text.UTF8Encoding(true).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv; charset=utf-8", $"DuToan-ThucTe-{v.Package.Number}.csv");
        }
        return View(v);
    }

    /// <summary>Tổng hợp dự toán – giá chọn – thực tế của các gói đã chọn được nhà cung cấp, lọc theo hình thức và lĩnh vực</summary>
    public async Task<IActionResult> ActualsSummary(ProcurementMethod? method, string? field)
    {
        ViewBag.Method = method; ViewBag.Field = field;
        return View(await HttpContext.RequestServices.GetRequiredService<PackageActualsService>().SummaryAsync(method, field));
    }

    /// <summary>Theo dõi tiến độ mọi gói: đang ở giai đoạn nào, hạn theo hạn mức, quá hạn bao nhiêu ngày</summary>
    public async Task<IActionResult> Progress(int? stage, string? state, string? tier, string? q, string? field)
    {
        var svc = HttpContext.RequestServices.GetRequiredService<PackageProgressService>();
        var all = await svc.ComputeAsync();
        ViewBag.Tiers = (await svc.TiersAsync()).Tiers;
        ViewBag.All = all;
        var list = all.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q)) { var k = q.Trim(); list = list.Where(x => x.Package.Number.Contains(k, StringComparison.OrdinalIgnoreCase) || x.Package.Title.Contains(k, StringComparison.OrdinalIgnoreCase)); }
        if (!string.IsNullOrEmpty(tier)) list = list.Where(x => x.Progress.Tier.Name == tier);
        if (!string.IsNullOrEmpty(field)) list = list.Where(x => x.Package.AllFields.Contains(field));
        if (stage.HasValue) list = list.Where(x => x.Progress.CurrentIndex == stage && x.Progress.State != ProgressState.Cancelled);
        if (!string.IsNullOrEmpty(state) && Enum.TryParse<ProgressState>(state, out var st)) list = list.Where(x => x.Progress.State == st);
        ViewBag.Stage = stage; ViewBag.State = state; ViewBag.Tier = tier; ViewBag.Q = q; ViewBag.Field = field;
        return View(list.OrderByDescending(x => x.Progress.State == ProgressState.Overdue).ThenByDescending(x => x.Progress.Current?.DaysLate ?? 0).ThenBy(x => x.Progress.Current?.Due ?? DateTime.MaxValue).ToList());
    }

    /// <summary>PR đã duyệt, chưa thuộc gói, không đặt theo hợp đồng khung, chưa có hồ sơ lựa chọn NCC</summary>
    private IQueryable<PurchaseRequest> AvailablePrs(int? packageId = null) =>
        Db.PurchaseRequests.Include(p => p.Lines).Include(p => p.Requester)
            .Where(p => p.ContractId == null && (p.PackageId == null || p.PackageId == packageId)
                        && (p.Status == PrStatus.Approved || (packageId != null && p.PackageId == packageId))
                        && !Db.Rfqs.Any(r => r.PurchaseRequestId == p.Id && r.Status != RfqStatus.Cancelled)
                        && !Db.Tenders.Any(r => r.PurchaseRequestId == p.Id && r.Status != TenderStatus.Cancelled)
                        && !Db.DirectAwards.Any(r => r.PurchaseRequestId == p.Id && r.Status != DirectAwardStatus.Cancelled)
                        && !Db.PurchaseOrders.Any(r => r.PurchaseRequestId == p.Id && r.Status != PoStatus.Cancelled));

    private async Task FillAsync(PackageForm vm)
    {
        vm.Available = await AvailablePrs(vm.Id == 0 ? null : vm.Id).OrderByDescending(p => p.Priority).ThenBy(p => p.NeededDate).ToListAsync();
        var chosen = vm.Available.Where(p => vm.PrIds.Contains(p.Id)).ToList();
        vm.Estimate = Packages.Estimate(chosen);
        if (chosen.Count > 0)
        {
            var temp = new ProcurementPackage { Title = vm.Title, Budget = vm.Budget > 0 ? vm.Budget : vm.Estimate };
            foreach (var p in chosen) temp.PurchaseRequests.Add(p);
            var synthetic = Packages.Synthetic(temp);
            var refs = await ProcurementRules.FindReferencesAsync(Db, synthetic, Settings);
            vm.HasReference = refs.Any(r => r.CoversRequest);
            vm.Suggested = ProcurementRules.Suggest(synthetic, vm.HasReference, Settings);
        }
        ViewBag.Settings = Settings;
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(List<int>? prIds, int? prId)
    {
        var vm = new PackageForm { PrIds = prIds ?? new() };
        if (prId.HasValue) vm.PrIds.Add(prId.Value);
        await FillAsync(vm);
        vm.PrIds = vm.PrIds.Where(id => vm.Available.Any(p => p.Id == id)).Distinct().ToList();
        var first = vm.Available.FirstOrDefault(p => vm.PrIds.Contains(p.Id));
        if (first != null)
        {
            vm.Title = vm.PrIds.Count == 1 ? first.Title : $"{first.Title} và {vm.PrIds.Count - 1} đề nghị khác";
            vm.Budget = vm.Estimate;
            vm.Field = Packages.SuggestField(string.Join(" ", vm.Available.Where(p => vm.PrIds.Contains(p.Id)).SelectMany(p => p.Lines.Select(l => l.Description).Append(p.Title))));
            if (vm.Suggested.HasValue) vm.Method = vm.Suggested.Value;
            vm.ContractDurationDays = Math.Max(1, (vm.Available.Where(p => vm.PrIds.Contains(p.Id)).Min(p => p.NeededDate) - DateTime.Today).Days);
        }
        return View("Form", vm);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await Db.ProcurementPackages.Include(x => x.PurchaseRequests).Include(x => x.ExtraFields).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        if (p.Status != PackageStatus.Draft) { TempData["Error"] = I18n.T("Chỉ sửa gói ở trạng thái Nháp (chưa trình / bị trả lại)."); return RedirectToAction(nameof(Details), new { id }); }
        if (!await PackageAccess.CanEditAsync(Db, User, id)) { TempData["Error"] = PackageAccess.Explain; return RedirectToAction(nameof(Details), new { id }); }
        var vm = new PackageForm
        {
            Id = p.Id, Number = p.Number, Title = p.Title, PrIds = p.PurchaseRequests.Select(r => r.Id).ToList(), Budget = p.Budget, FundingSource = p.FundingSource, Field = p.Field, ExtraFields = p.ExtraFields.Select(f => f.Field).ToList(),
            Method = p.Method, MethodReason = p.MethodReason, EnvelopeMethod = p.EnvelopeMethod, ContractType = p.ContractType,
            ContractDurationDays = p.ContractDurationDays, PlannedStart = p.PlannedStart, Note = p.Note, Team = p.Team
        };
        await FillAsync(vm);
        ViewData["RowVersion"] = Concurrency.Token(p);
        return View("Form", vm);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(PackageForm vm, bool refresh = false)
    {
        ProcurementPackage? p = null;
        if (vm.Id != 0)
        {
            p = await Db.ProcurementPackages.Include(x => x.PurchaseRequests).Include(x => x.ExtraFields).FirstOrDefaultAsync(x => x.Id == vm.Id);
            if (p == null) return NotFound();
            if (p.Status != PackageStatus.Draft) return BadRequest();
            if (!await PackageAccess.CanEditAsync(Db, User, p.Id)) return Forbid();
        }
        vm.PrIds = vm.PrIds.Distinct().ToList();
        await FillAsync(vm);
        if (refresh) { ModelState.Clear(); if (vm.Budget <= 0) vm.Budget = vm.Estimate; return View("Form", vm); }
        var chosen = vm.Available.Where(r => vm.PrIds.Contains(r.Id)).ToList();
        if (chosen.Count == 0) ModelState.AddModelError(nameof(vm.PrIds), I18n.T("Chọn ít nhất một đề nghị mua hàng đã duyệt."));
        if (chosen.Count != vm.PrIds.Count) ModelState.AddModelError(nameof(vm.PrIds), I18n.T("Có đề nghị không còn hợp lệ để đưa vào gói (đã thuộc gói khác hoặc đã có hồ sơ)."));
        if (vm.Budget <= 0) vm.Budget = vm.Estimate;
        if (chosen.Count > 0 && vm.Suggested.HasValue)
            foreach (var e in Packages.MethodProblems(vm.Method, vm.Suggested.Value, vm.MethodReason, vm.HasReference, vm.Budget, vm.Estimate, Settings))
                ModelState.AddModelError(nameof(vm.Method), e);
        if (!string.IsNullOrWhiteSpace(vm.Field) && !await HttpContext.RequestServices.GetRequiredService<CatalogService>().IsValidAsync(CatalogType.ProcurementField, vm.Field, p?.Field))
            ModelState.AddModelError(nameof(vm.Field), I18n.T("Chọn lĩnh vực trong danh mục (Danh mục dùng chung → Lĩnh vực mua sắm)."));
        var cat = HttpContext.RequestServices.GetRequiredService<CatalogService>();
        foreach (var (val, type, prev, prop, label) in new[] { (vm.FundingSource, CatalogType.FundingSource, p?.FundingSource, nameof(vm.FundingSource), "Nguồn vốn"), (vm.ContractType, CatalogType.ContractType, p?.ContractType, nameof(vm.ContractType), "Loại hợp đồng"), (vm.Team, CatalogType.ImplementationTeam, p?.Team, nameof(vm.Team), "Tổ triển khai") })
            if (!string.IsNullOrWhiteSpace(val) && !await cat.IsValidAsync(type, val, prev)) ModelState.AddModelError(prop, I18n.T("Chọn {0} trong danh mục (Danh mục dùng chung).", I18n.T(label).ToLower()));
        vm.ExtraFields = (vm.ExtraFields ?? new()).Select(f => f.Trim()).Where(f => f.Length > 0 && !string.Equals(f, vm.Field?.Trim(), StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var f in vm.ExtraFields)
            if (!await HttpContext.RequestServices.GetRequiredService<CatalogService>().IsValidAsync(CatalogType.ProcurementField, f, p?.ExtraFields.FirstOrDefault(x => x.Field.Equals(f, StringComparison.OrdinalIgnoreCase))?.Field))
            { ModelState.AddModelError(nameof(vm.ExtraFields), I18n.T("Chọn lĩnh vực trong danh mục (Danh mục dùng chung → Lĩnh vực mua sắm).")); break; }
        var custom = await CustomFieldStore.ReadAsync(Db, CustomFieldTarget.Package, Request, ModelState);
        if (!ModelState.IsValid) return View("Form", vm);

        if (p == null)
        {
            p = new ProcurementPackage { Number = await DocNumbers.NextAsync(Db.ProcurementPackages.Select(x => x.Number), "GM"), BuyerId = Me, CreatedAt = DateTime.Now };
            Db.ProcurementPackages.Add(p);
        }
        p.Title = vm.Title.Trim(); p.Budget = vm.Budget; p.FundingSource = string.IsNullOrWhiteSpace(vm.FundingSource) ? null : vm.FundingSource.Trim(); p.Field = vm.Field?.Trim(); p.Method = vm.Method;
        p.MethodReason = string.IsNullOrWhiteSpace(vm.MethodReason) ? null : vm.MethodReason.Trim();
        p.EnvelopeMethod = vm.Method == ProcurementMethod.OpenTender ? vm.EnvelopeMethod : EnvelopeMethod.OneEnvelope;
        p.ContractType = string.IsNullOrWhiteSpace(vm.ContractType) ? null : vm.ContractType.Trim(); p.ContractDurationDays = vm.ContractDurationDays; p.PlannedStart = vm.PlannedStart; p.Note = vm.Note;
        p.Team = string.IsNullOrWhiteSpace(vm.Team) ? null : vm.Team.Trim();
        foreach (var old in p.ExtraFields.Where(o => !vm.ExtraFields.Contains(o.Field, StringComparer.OrdinalIgnoreCase)).ToList()) Db.PackageFields.Remove(old);
        foreach (var f in vm.ExtraFields.Where(f => p.ExtraFields.All(o => !o.Field.Equals(f, StringComparison.OrdinalIgnoreCase)))) p.ExtraFields.Add(new PackageField { Field = f });
        foreach (var r in p.PurchaseRequests.Where(r => !vm.PrIds.Contains(r.Id)).ToList()) { r.PackageId = null; r.Method = null; r.MethodReason = null; }
        var tracked = await Db.PurchaseRequests.Where(r => vm.PrIds.Contains(r.Id)).ToListAsync();
        foreach (var r in tracked) { r.Package = p; r.Method = p.Method; r.MethodReason = p.MethodReason; }
        await Db.SaveChangesAsync();
        var created = vm.Id == 0;
        Log(DocType.Package, p.Id, created ? "Lập gói mua sắm" : "Cập nhật gói mua sắm",
            $"{string.Join(", ", tracked.Select(r => r.Number))} · {p.Method.GetDisplayName()} · giá gói {p.Budget.ToMoney()} đ");
        foreach (var r in tracked) if (created) Log(DocType.PR, r.Id, $"Đưa vào gói mua sắm {p.Number}");
        await Db.SaveChangesAsync();
        if (custom != null) await custom.SaveAsync(Db, p.Id, Me);
        TempData["Success"] = I18n.T("Đã lưu {0}. Đưa gói vào kế hoạch lựa chọn NCC để trình duyệt.", p.Number);
        return RedirectToAction(nameof(Details), new { id = p.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var p = await Packages.LoadAsync(Db, id);
        if (p == null) return NotFound();
        ViewBag.Rfqs = await Db.Rfqs.AsNoTracking().Include(r => r.Awards).ThenInclude(a => a.Vendor).Include(r => r.AwardedVendor).Where(r => r.PackageId == id).ToListAsync();
        ViewBag.Tenders = await Db.Tenders.AsNoTracking().Include(r => r.AwardedVendor).Where(r => r.PackageId == id).ToListAsync();
        ViewBag.DirectAwards = await Db.DirectAwards.AsNoTracking().Include(r => r.Vendor).Where(r => r.PackageId == id).ToListAsync();
        ViewBag.Orders = await Db.PurchaseOrders.AsNoTracking().Include(r => r.Vendor).Where(r => r.PackageId == id).ToListAsync();
        ViewBag.Active = await Packages.HasActiveDocumentAsync(Db, id);
        ViewBag.History = await HistoryAsync(DocType.Package, id);
        ViewBag.Members = await Db.PackageMembers.AsNoTracking().Include(m => m.User).Where(m => m.PackageId == id).OrderBy(m => m.Role).ToListAsync();
        ViewBag.CanEdit = await PackageAccess.CanEditAsync(Db, User, id);
        ViewBag.Progress = (await HttpContext.RequestServices.GetRequiredService<PackageProgressService>().ComputeAsync(new[] { id })).Select(x => x.Progress).FirstOrDefault();
        var boq = await Db.BoqItems.AsNoTracking().Where(b => b.PackageId == id).ToListAsync();
        ViewBag.BoqCount = boq.Count; ViewBag.BoqTotal = BoqCost.Summary(boq, p.BoqOverheadPercent, p.BoqProfitPercent, p.BoqContingencyPercent, p.BoqVatPercent).TotalExVat;
        ViewBag.Risk = await PackageRisk.AssessAsync(Db, p, Settings);
        ViewBag.OpenPlans = User.IsPurchasing() && p.Status == PackageStatus.Draft
            ? await Db.SelectionPlans.Where(x => x.Status == SelectionPlanStatus.Draft || x.Status == SelectionPlanStatus.Returned).OrderByDescending(x => x.CreatedAt).ToListAsync()
            : new List<SelectionPlan>();
        return View(p);
    }

    /// <summary>Hủy gói (không còn hồ sơ đang xử lý): giải phóng các PR để gom lại</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var p = await Db.ProcurementPackages.Include(x => x.PurchaseRequests).FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        IActionResult Fail(string m) { TempData["Error"] = m; return RedirectToAction(nameof(Details), new { id }); }
        if (!await PackageAccess.CanEditAsync(Db, User, id)) return Fail(PackageAccess.Explain);
        if (p.Status is PackageStatus.Completed or PackageStatus.Cancelled or PackageStatus.InPlan) return Fail(I18n.T("Không hủy được gói ở trạng thái hiện tại."));
        if (await Packages.HasActiveDocumentAsync(Db, id)) return Fail(I18n.T("Gói còn hồ sơ lựa chọn NCC / đơn hàng đang xử lý – hủy các chứng từ đó trước."));
        if (string.IsNullOrWhiteSpace(reason)) return Fail(I18n.T("Nhập lý do hủy gói."));
        var prs = p.PurchaseRequests.ToList();
        foreach (var r in prs)
        {
            r.PackageId = null; r.Method = null; r.MethodReason = null;
            if (r.Status == PrStatus.Processing) r.Status = PrStatus.Approved;
            Log(DocType.PR, r.Id, $"Gói {p.Number} bị hủy – đề nghị chờ gom lại vào gói mới");
        }
        p.Status = PackageStatus.Cancelled;
        p.Note = (p.Note + $"\nĐã hủy: {reason.Trim()}. Đề nghị đã giải phóng: {string.Join(", ", prs.Select(r => r.Number))}").Trim();
        Log(DocType.Package, id, "Hủy gói mua sắm", reason.Trim());
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã hủy {0}. Các đề nghị có thể gom vào gói mới.", p.Number);
        return RedirectToAction(nameof(Details), new { id });
    }
}
