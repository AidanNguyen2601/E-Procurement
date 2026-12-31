using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Chào hàng cạnh tranh (RFQ): mời ≥ N NCC → nhận báo giá trong hạn (niêm phong) → mở báo giá
/// → đánh giá kỹ thuật → so sánh, xếp hạng → đề xuất NCC → (nếu cần) Giám đốc duyệt kết quả → sinh PO → thông báo kết quả.
/// </summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director)]
public partial class RfqsController : ProcControllerBase
{
    public RfqsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(RfqStatus? status, int? year = null, DateTime? from = null, DateTime? to = null, int? buyerId = null, string? keyword = null)
    {
        var range = DateFilter.Resolve(year, from, to);
        var q = Db.Rfqs.Include(r => r.Buyer).Include(r => r.Vendors).Include(r => r.AwardedVendor).Include(r => r.ProposedVendor).Include(r => r.Awards).ThenInclude(a => a.Vendor).Include(r => r.PurchaseRequest).AsNoTracking().Between(r => r.IssueDate, range);
        if (status.HasValue) q = q.Where(r => r.Status == status);
        if (buyerId.HasValue) q = q.Where(r => r.BuyerId == buyerId);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(r => r.Number.Contains(keyword) || r.Title.Contains(keyword));
        ViewBag.Status = status; ViewBag.Range = range; ViewBag.BuyerId = buyerId; ViewBag.Keyword = keyword;
        ViewBag.Buyers = await Db.Users.AsNoTracking().Where(u => u.Role == AppRoles.Buyer || u.Role == AppRoles.Admin).OrderBy(u => u.FullName).Select(u => new KeyValuePair<int, string>(u.Id, u.FullName)).ToListAsync();
        return View(await q.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).PageAsync(this));
    }

    public async Task<IActionResult> Details(int id)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        ViewBag.History = await HistoryAsync(DocType.RFQ, id);
        var rvIds = r.Vendors.Select(v => v.Id).ToList();
        ViewBag.Online = await Db.VendorSubmissions.Where(s => s.RfqVendorId != null && rvIds.Contains(s.RfqVendorId.Value) && s.IsLatest && !s.IsWithdrawn)
            .ToDictionaryAsync(s => s.RfqVendorId!.Value, s => $"Nộp online lần {s.Revision} lúc {s.SubmittedAt:dd/MM HH:mm} · mã {s.Sha256.Substring(0, 10)}…" + (s.UnsealedAt == null ? " · niêm phong" : ""));
        ViewBag.Orders = await Db.PurchaseOrders.AsNoTracking().Where(p => p.RfqId == id && p.Status != PoStatus.Cancelled).OrderBy(p => p.Number).ToListAsync();
        ViewBag.Steps = await StepsOfAsync(StepProcess.Rfq, id);
        return View(r);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int? prId, int? packageId)
    {
        var vm = new RfqCreateViewModel();
        // Lập theo gói mua sắm đã duyệt trong KHLCNT (RFQ không gắn đề nghị = hỏi giá tham khảo, vẫn cho phép)
        var (pkg, err) = await PackageForAsync(packageId, prId, ProcurementMethod.CompetitiveQuotation);
        if (err != null) return BackToPackage(pkg, prId, err);
        if (pkg != null)
        {
            var lead = Packages.Lead(pkg);
            vm.PackageId = pkg.Id; vm.PurchaseRequestId = lead.Id; vm.PurchaseRequest = lead;
            vm.Title = pkg.Title;
            vm.Lines = Packages.Lines(pkg)
                .Select(l => new LineInput { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, Price = l.EstimatedPrice }).ToList();
        }
        if (vm.Lines.Count == 0) vm.Lines.Add(new LineInput());
        var store = HttpContext.RequestServices.GetRequiredService<SettingsStore>();
        vm.CostOfFundsPercent = (await store.WorkflowAsync(Settings)).CostOfFunds; vm.WarrantyPenaltyPercent = (await store.PurchaseChecksAsync()).WarrantyPenaltyPercent;
        await LoadVendorChoicesAsync(vm);
        vm.VendorIds = vm.SuggestedVendors.Take(Settings.MinVendorsPerRfq).Select(v => v.Id).ToList();
        await LoadItemsJsonAsync();
        return View(vm);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RfqCreateViewModel vm, bool publish = false)
    {
        await ValidateFormAsync(vm);
        // Có đề nghị → bắt buộc theo gói đã duyệt; đề nghị / gói lấy lại từ gói, không tin form
        ProcurementPackage? pkg = null;
        if (vm.PackageId.HasValue || vm.PurchaseRequestId.HasValue)
        {
            (pkg, var perr) = await PackageForAsync(vm.PackageId, vm.PurchaseRequestId, ProcurementMethod.CompetitiveQuotation);
            if (perr != null) ModelState.AddModelError(string.Empty, perr);
            if (pkg != null) { vm.PackageId = pkg.Id; vm.PurchaseRequestId = Packages.Lead(pkg).Id; }
        }
        if (!ModelState.IsValid)
        {
            if (vm.Lines.Count == 0) vm.Lines.Add(new LineInput());
            if (vm.PurchaseRequestId.HasValue) vm.PurchaseRequest = await Db.PurchaseRequests.FindAsync(vm.PurchaseRequestId);
            await LoadVendorChoicesAsync(vm);
            await LoadItemsJsonAsync();
            return View(vm);
        }

        var rfq = new Rfq
        {
            Number = await DocNumbers.NextAsync(Db.Rfqs.Select(r => r.Number), "RFQ"), Title = vm.Title, PurchaseRequestId = vm.PurchaseRequestId, PackageId = vm.PackageId,
            BuyerId = Me, Deadline = vm.Deadline, Requirements = vm.Requirements, IssueDate = DateTime.Today,
            Status = publish ? RfqStatus.Open : RfqStatus.Draft, CreatedAt = DateTime.Now,
            AllowSplitAward = vm.AllowSplitAward, EvaluationMethod = vm.EvaluationMethod, PriceWeight = vm.PriceWeight, TechnicalWeight = vm.TechnicalWeight, DeliveryWeight = vm.DeliveryWeight,
            UseEvaluatedPrice = vm.UseEvaluatedPrice, RequiredWarrantyMonths = vm.RequiredWarrantyMonths, CostOfFundsPercent = vm.CostOfFundsPercent, WarrantyPenaltyPercent = vm.WarrantyPenaltyPercent, MinValidityDays = vm.MinValidityDays
        };
        var s = 1;
        foreach (var l in vm.Lines)
            rfq.Lines.Add(new RfqLine { ItemId = l.ItemId, Description = l.Description.Trim(), Unit = l.Unit, Quantity = l.Quantity, SortOrder = s++ });
        foreach (var vid in vm.VendorIds) rfq.Vendors.Add(new RfqVendor { VendorId = vid });
        Db.Rfqs.Add(rfq);
        await Db.SaveChangesAsync();

        Log(DocType.RFQ, rfq.Id, publish ? "Phát hành RFQ" : "Tạo RFQ nháp");
        var announce = publish;
        if (pkg != null)
        {
            foreach (var pr in pkg.PurchaseRequests.Where(r => r.Status == PrStatus.Approved)) Log(DocType.PR, pr.Id, $"Mua hàng lập {rfq.Number} (gói {pkg.Number})");
            Log(DocType.Package, pkg.Id, $"Lập hồ sơ chào giá cạnh tranh {rfq.Number}");
            await Packages.StartAsync(Db, pkg.Id);
        }
        await Db.SaveChangesAsync();
        if (announce) await VendorMail.RfqInvitedAsync(await LoadRfqAsync(rfq.Id) ?? rfq, null, Me);
        TempData["Success"] = I18n.T("Đã tạo {0}, mời {1} nhà cung cấp.", rfq.Number, vm.VendorIds.Count);
        return RedirectToAction(nameof(Details), new { id = rfq.Id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int id)
    {
        var r = await Db.Rfqs.FindAsync(id);
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.Draft) return BadRequest();
        if (r.Deadline < DateTime.Today)
        {
            TempData["Error"] = I18n.T("Hạn nộp báo giá đã qua. Gia hạn trước khi phát hành.");
            return RedirectToAction(nameof(Details), new { id });
        }
        if (r.ParentRfqId != null && await Db.RfqVendors.CountAsync(v => v.RfqId == id) < Settings.MinVendorsPerRfq)
        {
            TempData["Error"] = I18n.T("Cần mời tối thiểu {0} nhà cung cấp để đảm bảo cạnh tranh.", Settings.MinVendorsPerRfq);
            return RedirectToAction(nameof(Edit), new { id });
        }
        // Chào hàng cạnh tranh: thời gian chuẩn bị báo giá tối thiểu theo luật (ngày làm việc)
        var method = r.PackageId.HasValue ? await Db.ProcurementPackages.Where(p => p.Id == r.PackageId).Select(p => (ProcurementMethod?)p.Method).FirstOrDefaultAsync() : null;
        if (method == ProcurementMethod.CompetitiveQuotation)
        {
            var legal = await HttpContext.RequestServices.GetRequiredService<SettingsStore>().LegalAsync();
            var min = LegalTimelines.MinQuotation(legal);
            var earliest = min.EarliestFrom(DateTime.Today);
            if (legal.Enforce && r.Deadline.Date < earliest)
            {
                TempData["Error"] = I18n.T("Chào hàng cạnh tranh cần tối thiểu {0} từ ngày phát hành ({1}): phát hành hôm nay thì hạn nộp báo giá sớm nhất {2}. Gia hạn trước khi phát hành.", min.Text, min.Basis, earliest.ToDate());
                return RedirectToAction(nameof(Details), new { id });
            }
        }
        r.Status = RfqStatus.Open;
        r.IssueDate = DateTime.Today;
        Log(DocType.RFQ, id, "Phát hành RFQ", $"Hạn nộp báo giá {r.Deadline.ToDate()}");
        await Db.SaveChangesAsync();
        await VendorMail.RfqInvitedAsync((await LoadRfqAsync(id))!, null, Me);
        TempData["Success"] = I18n.T("Đã phát hành {0}. In thư mời gửi NCC từ trang chi tiết.", r.Number);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Gia hạn nộp báo giá (bắt buộc lý do; chỉ khi chưa mở báo giá)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ExtendDeadline(int id, DateTime newDeadline, string? reason)
    {
        var r = await Db.Rfqs.FindAsync(id);
        if (r == null) return NotFound();
        if (r.Status is not (RfqStatus.Draft or RfqStatus.Open)) return BadRequest();
        if (newDeadline.Date <= r.Deadline || newDeadline.Date < DateTime.Today)
            TempData["Error"] = I18n.T("Hạn mới phải sau hạn hiện tại và không ở quá khứ.");
        else if (string.IsNullOrWhiteSpace(reason))
            TempData["Error"] = I18n.T("Nhập lý do gia hạn.");
        else
        {
            Log(DocType.RFQ, id, $"Gia hạn nộp báo giá {r.Deadline.ToDate()} → {newDeadline.ToDate()}", reason);
            var was = r.Deadline;
            r.Deadline = newDeadline.Date;
            await Db.SaveChangesAsync();
            if (r.Status == RfqStatus.Open) await VendorMail.RfqExtendedAsync((await LoadRfqAsync(id))!, was, reason, Me);
            TempData["Success"] = I18n.T("Đã gia hạn {0} đến {1}. Thông báo lại cho các NCC được mời.", r.Number, r.Deadline.ToDate());
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Mở báo giá: sau hạn nộp (hoặc khi tất cả NCC đã gửi). Từ đây giá chào được công khai và không sửa được nữa.</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> OpenQuotes(int id)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        if (!RfqEvaluation.CanOpen(r))
        {
            TempData["Error"] = r.Vendors.Any(v => v.Responded)
                ? $"Chưa đến lúc mở: hạn nộp là hết ngày {r.Deadline.ToDate()} và vẫn còn NCC chưa gửi báo giá."
                : "Chưa có báo giá nào. Gia hạn hoặc hủy RFQ.";
            return RedirectToAction(nameof(Details), new { id });
        }
        // Báo giá nộp online: giải niêm phong, kiểm tra mã băm
        var online = await HttpContext.RequestServices.GetRequiredService<SealingService>().UnsealQuotesAsync(r, Me);
        r.Status = RfqStatus.Opened;
        r.OpenedAt = DateTime.Now;
        var summary = string.Join("; ", r.Vendors.Where(v => v.Responded).OrderBy(v => v.GrandTotal)
            .Select(v => $"{v.Vendor?.Name}: {v.GrandTotal.ToMoney()} đ (gồm VAT)"))
            + (online.Count > 0 ? " | Niêm phong online: " + string.Join("; ", online) : "");
        var missing = r.Vendors.Count(v => !v.Responded);
        Log(DocType.RFQ, id, $"Mở báo giá – {r.Vendors.Count(v => v.Responded)} báo giá" + (missing > 0 ? $", {missing} NCC không nộp" : ""), summary);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã mở báo giá. Tiếp theo: đánh giá kỹ thuật từng báo giá.");
        return RedirectToAction(nameof(Evaluate), new { id });
    }

    /// <summary>Đánh giá kỹ thuật: đạt / không đạt (+ điểm khi chấm điểm có trọng số)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Evaluate(int id)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.Opened)
        {
            TempData["Error"] = I18n.T("Chỉ đánh giá kỹ thuật sau khi mở báo giá và trước khi đề xuất kết quả.");
            return RedirectToAction(nameof(Details), new { id });
        }
        return View(new TechnicalEvaluationViewModel
        {
            RfqId = id, Rfq = r,
            Lines = r.Vendors.Where(v => v.Responded).OrderBy(v => v.Vendor!.Name).Select(v => new TechnicalEvaluationLine
                { RfqVendorId = v.Id, VendorName = v.Vendor!.Name, Pass = v.TechnicalPass, Score = v.TechnicalScore, Note = v.TechnicalNote }).ToList()
        });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Evaluate(TechnicalEvaluationViewModel vm)
    {
        var r = await LoadRfqAsync(vm.RfqId, track: true);
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.Opened) return BadRequest();
        foreach (var l in vm.Lines)
        {
            if (l.Pass == null) ModelState.AddModelError(string.Empty, I18n.T("{0}: chọn Đạt hoặc Không đạt.", l.VendorName));
            if (l.Pass == false && string.IsNullOrWhiteSpace(l.Note)) ModelState.AddModelError(string.Empty, I18n.T("{0}: nhập lý do không đạt kỹ thuật.", l.VendorName));
            if (l.Pass == true && r.EvaluationMethod == EvaluationMethod.WeightedScore && l.Score == null)
                ModelState.AddModelError(string.Empty, I18n.T("{0}: nhập điểm kỹ thuật (0–100).", l.VendorName));
        }
        if (!ModelState.IsValid) { vm.Rfq = r; return View(vm); }

        foreach (var l in vm.Lines)
        {
            var rv = r.Vendors.FirstOrDefault(v => v.Id == l.RfqVendorId && v.Responded);
            if (rv == null) continue;
            rv.TechnicalPass = l.Pass;
            rv.TechnicalScore = l.Pass == true ? l.Score : null;
            rv.TechnicalNote = string.IsNullOrWhiteSpace(l.Note) ? null : l.Note.Trim();
        }
        var failed = r.Vendors.Where(v => v.TechnicalPass == false).Select(v => v.Vendor?.Name).ToList();
        Log(DocType.RFQ, r.Id, "Đánh giá kỹ thuật", failed.Count == 0 ? "Tất cả báo giá đạt kỹ thuật" : "Không đạt: " + string.Join(", ", failed));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu đánh giá kỹ thuật. Xem bảng so sánh & xếp hạng để đề xuất NCC.");
        return RedirectToAction(nameof(Compare), new { id = r.Id });
    }

    /// <summary>Thư mời báo giá (in / gửi NCC)</summary>
    public async Task<IActionResult> Invitation(int id, int vendorId)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        var rv = r.Vendors.FirstOrDefault(v => v.VendorId == vendorId);
        if (rv == null) return NotFound();
        ViewBag.Vendor = rv.Vendor;
        return View(r);
    }

    /// <summary>Nhập báo giá nhận được từ một NCC</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> EnterQuote(int rfqVendorId)
    {
        var rv = await Db.RfqVendors.Include(x => x.Vendor).Include(x => x.QuoteLines).ThenInclude(q => q.Tiers).Include(x => x.Rfq).ThenInclude(r => r!.Lines)
            .FirstOrDefaultAsync(x => x.Id == rfqVendorId);
        if (rv == null) return NotFound();
        if (rv.Rfq!.Status != RfqStatus.Open)
        {
            TempData["Error"] = I18n.T("Chỉ nhập báo giá khi RFQ đang mở.");
            return RedirectToAction(nameof(Details), new { id = rv.RfqId });
        }
        if (await Db.VendorSubmissions.AnyAsync(s => s.RfqVendorId == rv.Id && s.IsLatest && !s.IsWithdrawn))
        {
            TempData["Error"] = I18n.T("{0} đã nộp báo giá online (niêm phong) – không nhập thay.", rv.Vendor?.Name);
            return RedirectToAction(nameof(Details), new { id = rv.RfqId });
        }
        return View(new QuoteEntryViewModel
        {
            RfqVendorId = rv.Id, RfqVendor = rv, LeadTimeDays = rv.LeadTimeDays,
            ReceivedDate = rv.RespondedAt?.Date ?? (DateTime.Today > rv.Rfq.Deadline ? rv.Rfq.Deadline : DateTime.Today), PaymentTerms = rv.PaymentTerms ?? rv.Vendor?.PaymentTerms,
            Warranty = rv.Warranty, VatPercent = Math.Round(rv.VatPercent, 0), Note = rv.Note, FullAwardOnly = rv.FullAwardOnly,
            PaymentDays = rv.PaymentDays, WarrantyMonths = rv.WarrantyMonths, ExtraCosts = rv.ExtraCosts, ExtraCostNote = rv.ExtraCostNote, ValidUntil = rv.ValidUntil,
            Tiers = rv.QuoteLines.SelectMany(q => q.Tiers.OrderBy(t => t.MinQuantity).Select(t => new QuoteTierInput { RfqLineId = q.RfqLineId, MinQuantity = t.MinQuantity, UnitPrice = t.UnitPrice })).ToList(),
            Lines = rv.Rfq.Lines.OrderBy(l => l.SortOrder).Select(l => new QuoteEntryLine
            {
                RfqLineId = l.Id, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity,
                UnitPrice = rv.QuoteLines.FirstOrDefault(q => q.RfqLineId == l.Id)?.UnitPrice ?? 0,
                Note = rv.QuoteLines.FirstOrDefault(q => q.RfqLineId == l.Id)?.Note
            }).ToList()
        });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EnterQuote(QuoteEntryViewModel vm)
    {
        var rv = await Db.RfqVendors.Include(x => x.QuoteLines).ThenInclude(q => q.Tiers).Include(x => x.Rfq).ThenInclude(r => r!.Lines)
            .FirstOrDefaultAsync(x => x.Id == vm.RfqVendorId);
        if (rv == null) return NotFound();
        if (rv.Rfq!.Status != RfqStatus.Open) return BadRequest();
        if (await Db.VendorSubmissions.AnyAsync(s => s.RfqVendorId == rv.Id && s.IsLatest && !s.IsWithdrawn)) return BadRequest();
        if (vm.Lines.All(l => l.UnitPrice <= 0)) ModelState.AddModelError(string.Empty, I18n.T("Nhập đơn giá cho ít nhất một dòng."));
        if (vm.ReceivedDate.Date > rv.Rfq.Deadline)
            ModelState.AddModelError(nameof(vm.ReceivedDate), I18n.T("Báo giá gửi sau hạn {0} – không được chấp nhận.", rv.Rfq.Deadline.ToDate()));
        if (vm.ReceivedDate.Date > DateTime.Today || vm.ReceivedDate.Date < rv.Rfq.IssueDate)
            ModelState.AddModelError(nameof(vm.ReceivedDate), I18n.T("Ngày gửi báo giá phải từ ngày phát hành RFQ đến hôm nay."));
        if (QuoteChecks.ValidityProblem(vm.ValidUntil, rv.Rfq) is string vp) ModelState.AddModelError(nameof(vm.ValidUntil), vp);
        var tiers = rv.Rfq.AllowSplitAward ? QuoteTierInput.Clean(vm.Tiers) : new();
        if (SplitAwards.TierProblem(rv.Rfq.Lines, lid => vm.Lines.FirstOrDefault(l => l.RfqLineId == lid)?.UnitPrice ?? 0, tiers) is string tp) ModelState.AddModelError(string.Empty, tp);
        if (!ModelState.IsValid)
        {
            vm.RfqVendor = await Db.RfqVendors.Include(x => x.Vendor).Include(x => x.Rfq).FirstOrDefaultAsync(x => x.Id == vm.RfqVendorId);
            return View(vm);
        }

        Db.VendorQuoteTiers.RemoveRange(rv.QuoteLines.SelectMany(q => q.Tiers).ToList());
        Db.VendorQuoteLines.RemoveRange(rv.QuoteLines);
        rv.QuoteLines.Clear();
        foreach (var l in vm.Lines.Where(l => l.UnitPrice > 0))
        {
            var line = rv.Rfq.Lines.FirstOrDefault(x => x.Id == l.RfqLineId);
            if (line == null) continue;
            rv.QuoteLines.Add(new VendorQuoteLine { RfqLineId = line.Id, UnitPrice = l.UnitPrice, Amount = Math.Round(l.UnitPrice * line.Quantity, 0), Note = l.Note,
                Tiers = tiers.Where(t => t.RfqLineId == line.Id).Select(t => new VendorQuoteTier { MinQuantity = t.MinQuantity, UnitPrice = t.UnitPrice }).ToList() });
        }
        rv.TotalAmount = rv.QuoteLines.Sum(q => q.Amount);
        rv.Responded = true;
        rv.RespondedAt = vm.ReceivedDate.Date;
        rv.LeadTimeDays = vm.LeadTimeDays; rv.PaymentTerms = vm.PaymentTerms; rv.Warranty = vm.Warranty;
        rv.VatPercent = vm.VatPercent; rv.Note = vm.Note; rv.FullAwardOnly = vm.FullAwardOnly;
        rv.PaymentDays = vm.PaymentDays; rv.WarrantyMonths = vm.WarrantyMonths; rv.ExtraCosts = Math.Round(vm.ExtraCosts, 0);
        rv.ExtraCostNote = string.IsNullOrWhiteSpace(vm.ExtraCostNote) ? null : vm.ExtraCostNote.Trim(); rv.ValidUntil = vm.ValidUntil?.Date;
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu báo giá của nhà cung cấp.");
        return RedirectToAction(nameof(Details), new { id = rv.RfqId });
    }

    /// <summary>Bảng so sánh & xếp hạng báo giá – chỉ xem được sau khi mở báo giá (niêm phong)</summary>
    public async Task<IActionResult> Compare(int id)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        if (!RfqEvaluation.IsUnsealed(r))
        {
            TempData["Error"] = I18n.T("Báo giá đang niêm phong – chỉ so sánh được sau khi mở báo giá.");
            return RedirectToAction(nameof(Details), new { id });
        }
        var vm = new ComparisonViewModel { Rfq = r, MinValidQuotes = Settings.MinValidQuotes, Scores = RfqEvaluation.Evaluate(r) };
        vm.Responded = vm.Scores.Select(s => s.Quote).ToList();
        var validIds = vm.Scores.Where(s => s.Valid).Select(s => s.Quote.Id).ToHashSet();
        foreach (var line in r.Lines)
        {
            var prices = vm.Responded.Where(v => validIds.Contains(v.Id)).SelectMany(v => v.QuoteLines)
                .Where(q => q.RfqLineId == line.Id && q.UnitPrice > 0).Select(q => q.UnitPrice).ToList();
            if (prices.Count > 0) vm.LowestByLine[line.Id] = prices.Min();
        }
        vm.CanSplit = User.IsPurchasing() && SplitBlocked(r) == null;
        vm.LowestTotalVendorId = vm.Scores.FirstOrDefault(s => s.Rank == 1)?.Quote.VendorId;
        if (r.PurchaseRequestId.HasValue)
            vm.ReferenceTotal = (await Db.PurchaseRequests.FindAsync(r.PurchaseRequestId))?.EstimatedTotal ?? 0;
        else
            vm.ReferenceTotal = r.Lines.Sum(l => l.Quantity * (l.Item?.ReferencePrice ?? 0));
        // kiểm tra giá: giá mua gần nhất (quy về đơn vị dòng), đơn giá / tổng thấp – cao bất thường
        var checks = await HttpContext.RequestServices.GetRequiredService<SettingsStore>().PurchaseChecksAsync();
        var alerts = await HttpContext.RequestServices.GetRequiredService<NotificationService>().AlertsAsync();
        vm.ValidityReminderDays = alerts.On("quote-validity") ? alerts.Val("quote-validity") : 0;
        var hints = await PurchaseHints.ForItemsAsync(Db, r.Lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).ToList(), convertUnits: checks.ConvertUnits);
        var showLast = ApprovalRules.CanViewOrders(User);
        foreach (var line in r.Lines)
        {
            decimal? last = null;
            if (line.ItemId is int item && hints.TryGetValue(item, out var h) && h.Price.LastPrice is decimal lp && h.FactorOf(line.Unit) is decimal f)
            {
                last = Math.Round(lp * f, 0);
                if (showLast) { vm.LastPriceByLine[line.Id] = last.Value; vm.LastPriceText[line.Id] = h.PriceSummary(line.Unit) ?? ""; }
            }
            foreach (var s in vm.Scores)
                if (s.Quote.QuoteLines.FirstOrDefault(q => q.RfqLineId == line.Id) is { UnitPrice: > 0 } q)
                {
                    var others = vm.Scores.Where(o => o != s && o.Valid).SelectMany(o => o.Quote.QuoteLines).Where(x => x.RfqLineId == line.Id && x.UnitPrice > 0).Select(x => x.UnitPrice).ToList();
                    if (QuoteChecks.LineFlag(q.UnitPrice, others, last, checks) is { } flag) vm.Flags[(s.Quote.Id, line.Id)] = flag;
                }
        }
        vm.Standing = await VendorStanding.LoadAsync(Db, vm.Scores.Select(s => s.Quote.VendorId).ToList());
        foreach (var (vid, st) in vm.Standing) if (st.Concern(checks) is string concern) vm.Concerns[vid] = concern;
        vm.Leads = await CycleTimes.VendorLeadAsync(Db, vm.Scores.Select(s => s.Quote.VendorId).ToList());
        foreach (var s in vm.Scores.Where(s => s.Valid))
            if (QuoteChecks.TotalTooLow(s.Quote.TotalAmount, vm.Scores.Where(o => o != s && o.Valid).Select(o => o.Quote.TotalAmount).ToList(), checks)) vm.TotalTooLow.Add(s.Quote.Id);
        return View(vm);
    }

    /// <summary>
    /// Đề xuất NCC trúng. Chỉ chọn trong các báo giá hợp lệ (đủ dòng, đạt kỹ thuật).
    /// Không chọn hạng 1 hoặc số báo giá hợp lệ ít hơn mức tối thiểu → trình Giám đốc duyệt kết quả;
    /// ngược lại kết quả được duyệt ngay và sinh PO nháp.
    /// </summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Award(int id, int vendorId, string? reason)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.Opened) return BadRequest();
        if (await ConflictBlockAsync(vendorId) is string cb) { TempData["Error"] = cb; return RedirectToAction(nameof(Compare), new { id }); }
        IActionResult Fail(string msg) { TempData["Error"] = msg; return RedirectToAction(nameof(Compare), new { id }); }
        if (string.IsNullOrWhiteSpace(reason)) return Fail(I18n.T("Nhập lý do chọn nhà cung cấp."));
        if (Bafo.Running(r)) return Fail(I18n.T("Đang chờ chào giá cuối – mở giá chào cuối trước khi đề xuất kết quả."));
        if (!RfqEvaluation.AllTechnicallyEvaluated(r)) return Fail(I18n.T("Đánh giá kỹ thuật tất cả báo giá trước khi đề xuất kết quả."));
        var scores = RfqEvaluation.Evaluate(r);
        var chosen = scores.FirstOrDefault(s => s.Quote.VendorId == vendorId);
        if (chosen == null || !chosen.Valid) return Fail(I18n.T("Chỉ chọn được báo giá hợp lệ (chào đủ các dòng và đạt kỹ thuật)."));
        if (QuoteChecks.Expired(chosen.Quote, DateTime.Today))
            return Fail(I18n.T("Báo giá của {0} đã hết hiệu lực ngày {1} – đề nghị NCC gia hạn và ghi nhận gia hạn trước khi chọn.", chosen.Quote.Vendor?.Name, chosen.Quote.ValidUntil!.Value.ToString("dd/MM/yyyy")));

        var approvalReasons = new List<string>();
        if (chosen.Rank != 1) approvalReasons.Add($"Không chọn NCC xếp hạng 1 (chọn hạng {chosen.Rank})");
        var validCount = scores.Count(s => s.Valid);
        if (validCount < Settings.MinValidQuotes) approvalReasons.Add($"Chỉ có {validCount}/{Settings.MinValidQuotes} báo giá hợp lệ");
        var checksA = await HttpContext.RequestServices.GetRequiredService<SettingsStore>().PurchaseChecksAsync();
        if (checksA.AbnormalLowNeedsDirector && QuoteChecks.TotalTooLow(chosen.Quote.TotalAmount, scores.Where(o => o != chosen && o.Valid).Select(o => o.Quote.TotalAmount).ToList(), checksA))
            approvalReasons.Add("Giá chào thấp bất thường so với các báo giá khác");
        approvalReasons.AddRange(await RiskReasonsAsync(new[] { vendorId }));

        r.ProposedVendorId = vendorId;
        r.AwardReason = reason.Trim();
        Log(DocType.RFQ, id, $"Đề xuất NCC trúng: {chosen.Quote.Vendor!.Name} (hạng {chosen.Rank}, {chosen.Quote.GrandTotal.ToMoney()} đ gồm VAT)", reason);

        if (approvalReasons.Count > 0 && !User.IsAdmin())
        {
            r.Status = RfqStatus.PendingApproval;
            r.ResultApprovalReason = string.Join("; ", approvalReasons);
            Log(DocType.RFQ, id, "Trình Giám đốc duyệt kết quả", r.ResultApprovalReason);
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã đề xuất {0}. Kết quả cần Giám đốc duyệt: {1}.", chosen.Quote.Vendor.Name, r.ResultApprovalReason);
            return RedirectToAction(nameof(Details), new { id });
        }
        r.ResultApprovalReason = approvalReasons.Count > 0 ? string.Join("; ", approvalReasons) : null;
        Log(DocType.RFQ, id, approvalReasons.Count > 0 ? "Quản trị duyệt kết quả" : "Duyệt kết quả (NCC hạng 1, đủ báo giá hợp lệ)");
        var po = (await FinalizeAwardAsync(r))[0];
        TempData["Success"] = I18n.T("Đã chọn {0} và tạo đơn mua hàng nháp {1}. Kiểm tra rồi trình duyệt / gửi NCC.", chosen.Quote.Vendor.Name, po.Number);
        return RedirectToAction("Details", "PurchaseOrders", new { id = po.Id });
    }

    /// <summary>NCC rủi ro cao / xếp loại cần lưu ý trong số NCC được chọn → lý do phải trình Giám đốc (theo thiết lập)</summary>
    private async Task<List<string>> RiskReasonsAsync(IEnumerable<int> vendorIds)
    {
        var s = await HttpContext.RequestServices.GetRequiredService<SettingsStore>().PurchaseChecksAsync();
        if (!s.RiskyVendorNeedsDirector) return new();
        var ids = vendorIds.Distinct().ToList();
        var standing = await VendorStanding.LoadAsync(Db, ids);
        var names = await Db.Vendors.Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Name);
        return ids.Select(id => standing[id].Concern(s) is string c ? $"Chọn NCC cần lưu ý: {names.GetValueOrDefault(id)} ({c})" : null).Where(x => x != null).Select(x => x!).ToList();
    }

    /// <summary>Báo giá đã hết hiệu lực trong số NCC được chọn → câu lỗi</summary>
    private static string? ExpiredAmong(Rfq r, IEnumerable<int> vendorIds)
    {
        var ids = vendorIds.ToHashSet();
        var gone = r.Vendors.Where(v => ids.Contains(v.VendorId) && QuoteChecks.Expired(v, DateTime.Today)).ToList();
        return gone.Count == 0 ? null : I18n.T("Báo giá đã hết hiệu lực: {0} – đề nghị NCC gia hạn và ghi nhận gia hạn trước khi duyệt.",
            string.Join(", ", gone.Select(v => v.Vendor?.Name + " (" + v.ValidUntil!.Value.ToString("dd/MM/yyyy") + ")")));
    }

    /// <summary>Ghi nhận NCC gia hạn hiệu lực báo giá (văn bản / email của NCC lưu đính kèm RFQ)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ExtendValidity(int rfqVendorId, DateTime validUntil, string? note)
    {
        var rv = await Db.RfqVendors.Include(x => x.Vendor).Include(x => x.Rfq).FirstOrDefaultAsync(x => x.Id == rfqVendorId);
        if (rv == null) return NotFound();
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Compare), new { id = rv.RfqId }); }
        if (rv.Rfq!.Status is not (RfqStatus.Opened or RfqStatus.PendingApproval or RfqStatus.Awarded)) return Back(I18n.T("Chỉ gia hạn báo giá khi RFQ đã mở và chưa hủy."));
        if (validUntil.Date < DateTime.Today) return Back(I18n.T("Ngày hiệu lực mới phải từ hôm nay trở đi."));
        if (string.IsNullOrWhiteSpace(note)) return Back(I18n.T("Ghi căn cứ gia hạn (văn bản / email của NCC)."));
        var old = rv.ValidUntil;
        rv.ValidUntil = validUntil.Date;
        Log(DocType.RFQ, rv.RfqId, "Gia hạn hiệu lực báo giá",
            VendorMailText.Cut($"{rv.Vendor?.Name}: {old?.ToString("dd/MM/yyyy") ?? "—"} → {validUntil:dd/MM/yyyy}. {note.Trim()}", 1000));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận gia hạn báo giá của {0} đến {1}.", rv.Vendor?.Name, validUntil.ToString("dd/MM/yyyy"));
        return Back();
    }

    /// <summary>Giám đốc duyệt / trả lại kết quả lựa chọn NCC</summary>
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.RFQ)]
    public async Task<IActionResult> DecideResult(int id, bool approve, string? comment, string? returnUrl)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.PendingApproval || r.ProposedVendorId == null) return BadRequest();
        var again = r.Round > 0;   // duyệt chuyển phần còn lại; kết quả trước đó vẫn giữ nguyên
        if (await ConflictBlockAsync((r.IsSplitAward ? r.ShownAwards.Select(a => (int?)a.VendorId) : new[] { r.ProposedVendorId }).Distinct().ToArray()) is string cb) { TempData["Error"] = cb; return RedirectToAction(nameof(Details), new { id }); }
        if (!approve && string.IsNullOrWhiteSpace(comment))
        {
            TempData["Error"] = I18n.T("Nhập lý do trả lại.");
            return RedirectToAction(nameof(Details), new { id });
        }
        if (approve && ExpiredAmong(r, r.IsSplitAward ? r.ShownAwards.Select(a => a.VendorId) : new[] { r.ProposedVendorId!.Value }) is string exp)
        {
            TempData["Error"] = exp;
            return RedirectToAction(nameof(Details), new { id });
        }
        IActionResult Back() => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Details), new { id });
        if (!approve)
        {
            Log(DocType.RFQ, id, "Giám đốc trả lại kết quả", comment);
            r.Status = again ? RfqStatus.Awarded : RfqStatus.Opened;
            r.ResultApprovalReason = null;
            if (!again) { r.ProposedVendorId = null; r.IsSplitAward = false; }
            Db.RfqAwards.RemoveRange(r.Awards.Where(a => a.State == RfqAwardState.Proposed).ToList());
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã trả lại kết quả {0} để đánh giá lại.", r.Number);
            return Back();
        }
        if (again && r.ShownAwards.FirstOrDefault(a => SplitAwards.Declined(r, a.VendorId)) is { } gone)
        {
            TempData["Error"] = I18n.T("Đơn hàng của {0} vừa bị hủy nên không giao thêm được. Trả lại để người mua đề xuất lại.", gone.Vendor?.Name);
            return RedirectToAction(nameof(Details), new { id });
        }
        Log(DocType.RFQ, id, again ? "Giám đốc duyệt kết quả chuyển phần còn lại" : "Giám đốc duyệt kết quả", comment);
        var pos = await FinalizeAwardAsync(r);
        TempData["Success"] = I18n.T("Đã duyệt kết quả {0}, tạo đơn mua hàng nháp {1}.", r.Number, string.Join(", ", pos.Select(p => p.Number)));
        return Back();
    }

    /// <summary>Biên bản mở & đánh giá báo giá (in)</summary>
    public async Task<IActionResult> Report(int id)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        if (!RfqEvaluation.IsUnsealed(r)) return RedirectToAction(nameof(Details), new { id });
        ViewBag.Scores = RfqEvaluation.Evaluate(r);
        ViewBag.History = await HistoryAsync(DocType.RFQ, id);
        ViewBag.MinValidQuotes = Settings.MinValidQuotes;
        return View(r);
    }

    /// <summary>Thông báo kết quả lựa chọn NCC gửi từng NCC tham dự (in)</summary>
    public async Task<IActionResult> ResultNotice(int id, int vendorId)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        var rv = r.Vendors.FirstOrDefault(v => v.VendorId == vendorId && v.Responded);
        if (!r.HasResult || rv == null) return NotFound();
        ViewBag.Quote = rv;
        ViewBag.Score = RfqEvaluation.Evaluate(r).FirstOrDefault(s => s.Quote.VendorId == vendorId);
        return View(r);
    }

    /// <summary>Chốt kết quả: RFQ → Đã chọn NCC, sinh PO nháp theo giá đã chào (chia kết quả: mỗi NCC một đơn, lưu cùng lúc với RFQ)</summary>
    private async Task<List<PurchaseOrder>> FinalizeAwardAsync(Rfq r)
    {
        // Lưu RFQ trước trong cùng giao dịch: hai người duyệt cùng lúc thì người sau gặp xung đột phiên bản (409), không tranh số đơn hàng
        await using var tx = Db.Database.IsRelational() ? await Db.Database.BeginTransactionAsync() : null;
        // chia kết quả: chỉ lập đơn cho các phần vừa được duyệt (chuyển phần còn lại thì các đơn trước giữ nguyên)
        var fresh = r.Awards.Where(a => a.State == RfqAwardState.Proposed).ToList();
        foreach (var a in fresh) a.State = RfqAwardState.Active;
        r.Status = RfqStatus.Awarded;
        if (r.IsSplitAward) r.ProposedVendorId = r.ShownAwards.GroupBy(a => a.VendorId).OrderByDescending(g => g.Sum(a => a.Amount)).First().Key;
        r.AwardedVendorId = r.ProposedVendorId;
        await Db.SaveChangesAsync();
        var winners = r.IsSplitAward
            ? fresh.GroupBy(a => a.VendorId).OrderByDescending(g => g.Sum(a => a.Amount)).Select(g => r.Vendors.First(v => v.VendorId == g.Key)).ToList()
            : r.Vendors.Where(v => v.VendorId == r.ProposedVendorId).ToList();
        var numbers = await DocNumbers.NextManyAsync(Db.PurchaseOrders.Select(p => p.Number), "PO", winners.Count);
        var pos = winners.Select((rv, i) => BuildPo(r, rv, numbers[i], fresh.Where(a => a.VendorId == rv.VendorId).ToList())).ToList();
        Db.PurchaseOrders.AddRange(pos);
        foreach (var a in fresh) a.PurchaseOrder = pos.First(p => p.VendorId == a.VendorId);
        await Db.SaveChangesAsync();
        foreach (var po in pos) Log(DocType.PO, po.Id, $"Tạo từ {r.Number}", pos.Count > 1 ? $"Kết quả chia cho {pos.Count} NCC, cùng các đơn {string.Join(", ", pos.Where(p => p != po).Select(p => p.Number))}" : null);
        await Db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        await VendorMail.RfqResultAsync(r, r.Round > 0 ? fresh.Select(a => a.VendorId).ToHashSet() : null, Me);
        return pos;
    }

    private PurchaseOrder BuildPo(Rfq r, RfqVendor rv, string number, List<RfqAward> parts)
    {
        var po = new PurchaseOrder
        {
            Number = number,
            VendorId = rv.VendorId, RfqId = r.Id, PurchaseRequestId = r.PurchaseRequestId, PackageId = r.PackageId, BuyerId = r.BuyerId, Method = ProcurementMethod.CompetitiveQuotation,
            DeliveryDate = DateTime.Today.AddDays(rv.LeadTimeDays ?? 7), PaymentTerms = rv.PaymentTerms ?? rv.Vendor?.PaymentTerms,
            DeliveryAddress = Settings.DefaultDeliveryAddress, VatPercent = rv.VatPercent,
            Notes = string.IsNullOrEmpty(rv.Warranty) ? null : "Bảo hành: " + rv.Warranty, CreatedAt = DateTime.Now
        };
        var s = 1;
        foreach (var line in r.Lines.OrderBy(l => l.SortOrder))
        {
            var q = rv.QuoteLines.FirstOrDefault(x => x.RfqLineId == line.Id);
            var part = parts.FirstOrDefault(a => a.RfqLineId == line.Id);
            if (q == null || q.UnitPrice <= 0 || (r.IsSplitAward && part == null)) continue;
            po.Lines.Add(new PurchaseOrderLine { ItemId = line.ItemId, Description = line.Description, Unit = line.Unit, Quantity = part?.Quantity ?? line.Quantity, UnitPrice = part?.UnitPrice ?? q.UnitPrice, SortOrder = s++ });
        }
        po.Recalculate();
        return po;
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var r = await Db.Rfqs.FindAsync(id);
        if (r == null) return NotFound();
        if (r.HasResult || r.Status == RfqStatus.Cancelled) return BadRequest();
        var announced = r.Status != RfqStatus.Draft;
        r.Status = RfqStatus.Cancelled;
        if (r.ParentRfqId is int parentId)
        {
            // RFQ bổ sung bị hủy: phần hàng trở lại RFQ gốc để xử lý tiếp
            var parent = await Db.Rfqs.Include(x => x.Remainders).FirstAsync(x => x.Id == parentId);
            Db.RfqRemainders.RemoveRange(parent.Remainders.Where(x => x.FollowUpRfqId == id).ToList());
            parent.RemainderChangedAt = DateTime.Now;
            Log(DocType.RFQ, parentId, $"{r.Number} mời bổ sung bị hủy", "Phần hàng trở lại trạng thái chưa có NCC");
        }
        Log(DocType.RFQ, id, "Hủy RFQ", reason);
        await Db.SaveChangesAsync();
        if (announced) await VendorMail.RfqCancelledAsync((await LoadRfqAsync(id))!, reason, Me);
        TempData["Success"] = I18n.T("Đã hủy {0}.", r.Number);
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<Rfq?> LoadRfqAsync(int id, bool track = false)
    {
        var q = Db.Rfqs.Include(r => r.Buyer).Include(r => r.PurchaseRequest).Include(r => r.AwardedVendor).Include(r => r.ProposedVendor)
            .Include(r => r.Lines).ThenInclude(l => l.Item)
            .Include(r => r.Vendors).ThenInclude(v => v.Vendor)
            .Include(r => r.Vendors).ThenInclude(v => v.QuoteLines).ThenInclude(q => q.Tiers)
            .Include(r => r.ParentRfq).Include(r => r.Remainders).ThenInclude(x => x.FollowUpRfq)
            .Include(r => r.Awards).ThenInclude(a => a.PurchaseOrder).Include(r => r.Awards).ThenInclude(a => a.Vendor).AsSplitQuery();
        var r = track ? await q.FirstOrDefaultAsync(x => x.Id == id) : await q.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (r != null) r.Lines = r.Lines.OrderBy(l => l.SortOrder).ToList();
        return r;
    }

    private async Task LoadVendorChoicesAsync(RfqCreateViewModel vm)
    {
        var itemIds = vm.Lines.Where(l => l.ItemId.HasValue).Select(l => l.ItemId!.Value).ToList();
        var catIds = await Db.Items.Where(i => itemIds.Contains(i.Id) && i.CategoryId != null).Select(i => i.CategoryId!.Value).Distinct().ToListAsync();
        var approved = await Db.Vendors.Include(v => v.Categories).Where(v => v.Status == VendorStatus.Approved)
            .OrderByDescending(v => v.Rating).ToListAsync();
        // NCC còn hiệu lực sơ tuyển đạt cho nhóm hàng của RFQ được ưu tiên mời (xếp trước, theo điểm)
        var prequalified = (await PrequalificationRules.PrequalifiedVendorIds(Db, null, DateTime.Today)
            .Join(Db.PrequalificationApplications.Where(a => catIds.Contains(a.Prequalification!.CategoryId)), id => id, a => a.VendorId, (id, a) => id).Distinct().ToListAsync()).ToHashSet();
        ViewBag.Prequalified = prequalified;
        vm.SuggestedVendors = approved.Where(v => v.Categories.Any(c => catIds.Contains(c.CategoryId)) || prequalified.Contains(v.Id))
            .OrderByDescending(v => prequalified.Contains(v.Id)).ThenByDescending(v => v.Rating).ToList();
        vm.OtherVendors = approved.Except(vm.SuggestedVendors).ToList();
    }
}
