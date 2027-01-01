using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Chỉ định thầu: PR đã duyệt (hình thức Chỉ định thầu) → lập tờ trình (căn cứ + thuyết minh + tài liệu chứng minh)
/// → thương thảo giá với NCC → trình Giám đốc (luôn bắt buộc) → duyệt → sinh PO nháp theo giá thương thảo.
/// Kiểm soát: hạn mức chỉ định (vượt chỉ khi khẩn cấp), cảnh báo chia nhỏ gói, báo cáo tỷ lệ chỉ định.
/// </summary>
// Người duyệt theo luồng cấu hình (vd. kế toán trưởng) mở được tờ trình mình duyệt; còn lại: mua hàng, Giám đốc
[Authorize]
public class DirectAwardsController : ProcControllerBase
{
    public DirectAwardsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private const string Viewers = AppRoles.Purchasing + "," + AppRoles.Director;
    private async Task<bool> MayViewAsync(int id) => User.IsPurchasing() || User.IsInRole(AppRoles.Director) || await ApprovalFlowService.IsApproverOfAsync(Db, User, DocType.DirectAward, id);

    /// <summary>Danh sách + báo cáo tỷ lệ chỉ định thầu trong năm</summary>
    [Authorize(Roles = Viewers)]
    public async Task<IActionResult> Index(DirectAwardStatus? status, int? year)
    {
        year ??= DateTime.Today.Year;
        var q = Db.DirectAwards.Include(d => d.Vendor).Include(d => d.Buyer).Include(d => d.PurchaseRequest).AsNoTracking();
        if (status.HasValue) q = q.Where(d => d.Status == status);
        ViewBag.Status = status; ViewBag.Year = year;

        // Báo cáo: tờ trình đã duyệt trong năm so với tổng giá trị PO (đã duyệt trở lên) trong năm
        var start = new DateTime(year.Value, 1, 1); var end = start.AddYears(1);
        var approved = await Db.DirectAwards.Include(d => d.Vendor).Include(d => d.PurchaseRequest).AsNoTracking()
            .Where(d => d.Status == DirectAwardStatus.Approved && d.ApprovedAt >= start && d.ApprovedAt < end).ToListAsync();
        ViewBag.ApprovedCount = approved.Count;
        ViewBag.ApprovedValue = approved.Sum(d => d.NegotiatedTotal);
        ViewBag.TotalSpend = await Db.PurchaseOrders.Where(p => p.Status >= PoStatus.Approved && p.Status != PoStatus.Cancelled && p.OrderDate >= start && p.OrderDate < end)
            .SumAsync(p => (decimal?)p.SubTotal) ?? 0m;
        ViewBag.Saving = approved.Sum(d => d.ProposedTotal - d.NegotiatedTotal);
        ViewBag.ByDepartment = approved.GroupBy(d => d.PurchaseRequest?.Department ?? "—")
            .Select(g => (Name: g.Key, Count: g.Count(), Value: g.Sum(d => d.NegotiatedTotal))).OrderByDescending(x => x.Value).ToList();
        ViewBag.ByVendor = approved.GroupBy(d => d.Vendor?.Name ?? "—")
            .Select(g => (Name: g.Key, Count: g.Count(), Value: g.Sum(d => d.NegotiatedTotal))).OrderByDescending(x => x.Value).ToList();
        ViewBag.ByReason = approved.GroupBy(d => d.Reason)
            .Select(g => (Name: g.Key.GetDisplayName(), Count: g.Count(), Value: g.Sum(d => d.NegotiatedTotal))).OrderByDescending(x => x.Value).ToList();
        return View(await q.OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.Id).PageAsync(this));
    }

    public async Task<IActionResult> Details(int id)
    {
        var d = await LoadAsync(id);
        if (d == null) return NotFound();
        if (!await MayViewAsync(id)) return Forbid();
        ViewBag.History = await HistoryAsync(DocType.DirectAward, id);
        ViewBag.CanDecide = d.Status == DirectAwardStatus.PendingApproval && (d.BuyerId != Me || User.IsAdmin()) && await MayDecideDocAsync(DocType.DirectAward, id);
        ViewBag.Attachments = await AttachmentPanelAsync(DocType.DirectAward, id, User.IsPurchasing() && d.Status == DirectAwardStatus.Draft);
        ViewBag.Po = await Db.PurchaseOrders.FirstOrDefaultAsync(p => p.DirectAwardId == id && p.Status != PoStatus.Cancelled);
        ViewBag.Max = Settings.DirectAwardMax;
        ViewBag.Problems = d.Status == DirectAwardStatus.Draft ? await SubmitProblemsAsync(d) : new List<string>();
        ViewBag.SplitWarning = d.Status == DirectAwardStatus.Draft ? await ProcurementRules.SplitWarningAsync(Db, d, Settings) : d.SplitWarning;
        ViewBag.QuoteSubmissions = await Db.VendorSubmissions.AsNoTracking().Where(s => s.DirectAwardId == id).OrderByDescending(s => s.SubmittedAt)
            .Select(s => new VendorSubmission { Id = s.Id, Revision = s.Revision, SubmittedAt = s.SubmittedAt, Sha256 = s.Sha256, IsLatest = s.IsLatest, IsWithdrawn = s.IsWithdrawn, FileName = s.FileName, UnsealedAt = s.UnsealedAt }).ToListAsync();
        ViewBag.VendorHasPortal = await Db.VendorUsers.AnyAsync(u => u.VendorId == d.VendorId && u.IsActive && u.IsApproved);
        if (d.PackageId.HasValue) ViewBag.Package = await Db.ProcurementPackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == d.PackageId);
        return View(d);
    }

    /// <summary>Bản in: tờ trình chỉ định thầu + biên bản thương thảo</summary>
    public async Task<IActionResult> Print(int id)
    {
        var d = await LoadAsync(id);
        if (d == null) return NotFound();
        if (!await MayViewAsync(id)) return Forbid();
        ViewBag.History = await HistoryAsync(DocType.DirectAward, id);
        ViewBag.Files = (await AttachmentPanelAsync(DocType.DirectAward, id, false)).Files;
        return View(d);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int? prId, int? packageId)
    {
        var (pkg, err) = await PackageForAsync(packageId, prId, ProcurementMethod.DirectAward);
        if (err != null || pkg == null) return BackToPackage(pkg, prId, err ?? "Chọn gói mua sắm đã được duyệt trong KHLCNT.");
        var pr = Packages.Lead(pkg);
        var vm = new DirectAwardFormViewModel
        {
            Number = "(tự sinh khi lưu)", PurchaseRequestId = pr.Id, PackageId = pkg.Id, PurchaseRequest = pr, Title = pkg.Title,
            Justification = pkg.MethodReason ?? string.Empty, NegotiationDate = DateTime.Today,
            Lines = Packages.Lines(pkg).Select(l => new DirectAwardLineInput
                { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, EstimatedPrice = l.EstimatedPrice }).ToList()
        };
        await LoadFormAsync(vm);
        return View("Form", vm);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var d = await Db.DirectAwards.Include(x => x.Lines).Include(x => x.PurchaseRequest).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        if (d.Status != DirectAwardStatus.Draft) { TempData["Error"] = I18n.T("Chỉ sửa tờ trình ở trạng thái Nháp."); return RedirectToAction(nameof(Details), new { id }); }
        if (d.PackageId.HasValue) ViewBag.Package = await Packages.LoadAsync(Db, d.PackageId.Value);
        var vm = new DirectAwardFormViewModel
        {
            Id = d.Id, Number = d.Number, PurchaseRequestId = d.PurchaseRequestId, PackageId = d.PackageId, PurchaseRequest = d.PurchaseRequest, Title = d.Title,
            VendorId = d.VendorId, Reason = d.Reason, Justification = d.Justification, NegotiationDate = d.NegotiationDate,
            NegotiationNote = d.NegotiationNote, LeadTimeDays = d.LeadTimeDays, PaymentTerms = d.PaymentTerms, Warranty = d.Warranty,
            VatPercent = Math.Round(d.VatPercent, 0),
            Lines = d.Lines.OrderBy(l => l.SortOrder).Select(l => new DirectAwardLineInput
            {
                ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity,
                EstimatedPrice = l.EstimatedPrice, ProposedPrice = l.ProposedPrice, NegotiatedPrice = l.NegotiatedPrice
            }).ToList()
        };
        await LoadFormAsync(vm);
        ViewData["RowVersion"] = Concurrency.Token(d);
        return View("Form", vm);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(DirectAwardFormViewModel vm, bool submit = false)
    {
        DirectAward? d = null;
        ProcurementPackage? pkg = null;
        PurchaseRequest? pr;
        if (vm.Id != 0)
        {
            d = await Db.DirectAwards.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == vm.Id);
            if (d == null) return NotFound();
            if (d.Status != DirectAwardStatus.Draft) return BadRequest();
            vm.PurchaseRequestId = d.PurchaseRequestId; vm.PackageId = d.PackageId;
            if (d.PackageId.HasValue) ViewBag.Package = pkg = await Packages.LoadAsync(Db, d.PackageId.Value);
            pr = await Db.PurchaseRequests.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == d.PurchaseRequestId);
        }
        else
        {
            (pkg, var perr) = await PackageForAsync(vm.PackageId, vm.PurchaseRequestId, ProcurementMethod.DirectAward);
            if (perr != null || pkg == null) return BackToPackage(pkg, vm.PurchaseRequestId, perr ?? "Chọn gói mua sắm đã được duyệt trong KHLCNT.");
            pr = Packages.Lead(pkg);
            vm.PurchaseRequestId = pr.Id; vm.PackageId = pkg.Id;
        }
        if (pr == null) return NotFound();
        var vendor = vm.VendorId.HasValue ? await Db.Vendors.FindAsync(vm.VendorId) : null;
        if (vendor != null && vendor.Status != VendorStatus.Approved)
            ModelState.AddModelError(nameof(vm.VendorId), I18n.T("NCC đang ở trạng thái \"{0}\", không được chỉ định.", vendor.Status.GetDisplayName()));
        // Dòng hàng lấy theo gói (hoặc PR với tờ trình cũ) – không thêm / bớt; chỉ nhận đơn giá chào & thương thảo từ form
        var prLines = pkg != null ? Packages.Lines(pkg) : pr.Lines.OrderBy(l => l.SortOrder).ToList();
        if (vm.Lines.Count != prLines.Count) ModelState.AddModelError(string.Empty, I18n.T("Dòng hàng không khớp với đề nghị."));
        for (var i = 0; i < Math.Min(vm.Lines.Count, prLines.Count); i++)
        {
            var l = vm.Lines[i];
            if (l.NegotiatedPrice > 0 && l.ProposedPrice > 0 && l.NegotiatedPrice > l.ProposedPrice)
                ModelState.AddModelError(string.Empty, I18n.T("\"{0}\": giá thương thảo không được cao hơn giá NCC chào.", prLines[i].Description));
        }
        if (!ModelState.IsValid)
        {
            vm.PurchaseRequest = pr;
            for (var i = 0; i < Math.Min(vm.Lines.Count, prLines.Count); i++)
            { vm.Lines[i].Description = prLines[i].Description; vm.Lines[i].Unit = prLines[i].Unit; vm.Lines[i].Quantity = prLines[i].Quantity; vm.Lines[i].EstimatedPrice = prLines[i].EstimatedPrice; }
            await LoadFormAsync(vm);
            return View("Form", vm);
        }

        if (d == null)
        {
            d = new DirectAward
            {
                Number = await DocNumbers.NextAsync(Db.DirectAwards.Select(x => x.Number), "DA"),
                PurchaseRequestId = pr.Id, PackageId = pkg?.Id, BuyerId = Me, CreatedAt = DateTime.Now
            };
            Db.DirectAwards.Add(d);
        }
        else
        {
            Db.DirectAwardLines.RemoveRange(d.Lines);
            d.Lines.Clear();
        }
        d.Title = vm.Title; d.VendorId = vm.VendorId!.Value; d.Reason = vm.Reason; d.Justification = vm.Justification.Trim();
        d.NegotiationDate = vm.NegotiationDate; d.NegotiationNote = vm.NegotiationNote; d.LeadTimeDays = vm.LeadTimeDays;
        d.PaymentTerms = vm.PaymentTerms ?? vendor?.PaymentTerms; d.Warranty = vm.Warranty; d.VatPercent = vm.VatPercent;
        for (var i = 0; i < prLines.Count; i++)
        {
            var p = prLines[i];
            d.Lines.Add(new DirectAwardLine
            {
                ItemId = p.ItemId, Description = p.Description, Unit = p.Unit, Quantity = p.Quantity, EstimatedPrice = p.EstimatedPrice,
                ProposedPrice = vm.Lines[i].ProposedPrice, NegotiatedPrice = vm.Lines[i].NegotiatedPrice, SortOrder = i + 1
            });
        }
        d.Recalculate();
        await Db.SaveChangesAsync();

        if (vm.Id == 0)
        {
            Log(DocType.DirectAward, d.Id, "Lập hồ sơ chào giá chỉ định", $"{vendor?.Name} – {d.Reason.GetDisplayName()}");
            if (pkg != null)
            {
                foreach (var r in pkg.PurchaseRequests.Where(r => r.Status == PrStatus.Approved)) Log(DocType.PR, r.Id, $"Mua hàng lập {d.Number} (gói {pkg.Number})");
                Log(DocType.Package, pkg.Id, $"Lập hồ sơ chào giá chỉ định {d.Number}");
                await Packages.StartAsync(Db, pkg.Id);
            }
            await Db.SaveChangesAsync();
        }
        if (submit) return await Submit(d.Id);
        TempData["Success"] = I18n.T("Đã lưu {0}. Đính kèm tài liệu chứng minh rồi trình Giám đốc.", d.Number);
        return RedirectToAction(nameof(Details), new { id = d.Id });
    }

    /// <summary>Trình Giám đốc duyệt (bắt buộc với mọi tờ trình chỉ định)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id)
    {
        var d = await Db.DirectAwards.Include(x => x.Lines).Include(x => x.Vendor).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        if (d.Status != DirectAwardStatus.Draft) return BadRequest();
        var problems = await SubmitProblemsAsync(d);
        if (problems.Count > 0)
        {
            TempData["Error"] = I18n.T("Chưa trình được: ") + string.Join(" ", problems);
            return RedirectToAction(nameof(Details), new { id });
        }
        d.SplitWarning = await ProcurementRules.SplitWarningAsync(Db, d, Settings);
        d.Status = DirectAwardStatus.PendingApproval;
        d.SubmittedAt = DateTime.Now;
        var summary = $"Giá chào {d.ProposedTotal.ToMoney()} → thương thảo {d.NegotiatedTotal.ToMoney()} đ (giảm {d.SavingPercent:0.#}%)" + (d.SplitWarning != null ? ". CẢNH BÁO: " + d.SplitWarning : "");
        // luồng duyệt cấu hình: phòng ban của đề nghị gốc, nhóm hàng của tờ trình, giá trị sau thương thảo gồm VAT
        var dept = await Db.PurchaseRequests.Where(p => p.Id == d.PurchaseRequestId).Select(p => p.Department).FirstOrDefaultAsync();
        var flow = await StartDocFlowAsync(DocType.DirectAward, id, d.CompanyId, d.BuyerId, dept, d.Lines.Select(l => l.ItemId), d.NegotiatedGrandTotal);
        if (flow == null) Log(DocType.DirectAward, id, "Trình Giám đốc duyệt", summary);
        else Log(DocType.DirectAward, id, "Nội dung trình", summary);
        await Db.SaveChangesAsync();
        TempData["Success"] = (flow == null ? I18n.T("Đã trình {0} lên Giám đốc.", d.Number) : I18n.T("Đã trình {0} theo luồng \"{1}\".", d.Number, flow))
            + (d.SplitWarning != null ? I18n.T(" Lưu ý: có cảnh báo nghi chia nhỏ gói.") : "");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Giám đốc (hoặc người duyệt bước cuối của luồng cấu hình) duyệt → sinh PO nháp theo giá thương thảo; trả lại → về Nháp để bổ sung</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.DirectAward)]
    public async Task<IActionResult> Decide(int id, bool approve, string? comment, string? returnUrl)
    {
        var d = await Db.DirectAwards.Include(x => x.Lines).Include(x => x.Vendor).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        if (d.Status != DirectAwardStatus.PendingApproval) return BadRequest();
        // luồng cấu hình đang chạy: người duyệt của bước hiện tại; không có luồng: Giám đốc / Quản trị. Người lập không tự duyệt.
        if (!await MayDecideDocAsync(DocType.DirectAward, id) || (d.BuyerId == Me && !User.IsAdmin())) return Forbid();
        if (await ConflictBlockAsync(d.VendorId) is string cb) { TempData["Error"] = cb; return RedirectToAction(nameof(Details), new { id }); }
        IActionResult Back() => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Details), new { id });
        if (!approve && string.IsNullOrWhiteSpace(comment)) { TempData["Error"] = I18n.T("Nhập lý do trả lại."); return RedirectToAction(nameof(Details), new { id }); }
        var gate = await FlowDecideAsync(DocType.DirectAward, id, approve, comment);
        if (gate.Error != null) { TempData["Error"] = gate.Error; return RedirectToAction(nameof(Details), new { id }); }
        if (gate.Pending)
        {
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã duyệt bước của bạn – {0} chuyển bước duyệt tiếp theo.", d.Number);
            return Back();
        }
        comment = gate.Comment;
        if (!approve)
        {
            d.Status = DirectAwardStatus.Draft;
            Log(DocType.DirectAward, id, gate.Action ?? "Giám đốc trả lại tờ trình", comment);
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã trả lại {0} để bổ sung.", d.Number);
            return Back();
        }
        d.Status = DirectAwardStatus.Approved;
        d.ApprovedAt = DateTime.Now;
        Log(DocType.DirectAward, id, gate.Action ?? "Giám đốc duyệt chỉ định thầu", comment);
        var po = new PurchaseOrder
        {
            Number = await DocNumbers.NextAsync(Db.PurchaseOrders.Select(p => p.Number), "PO"),
            VendorId = d.VendorId, PurchaseRequestId = d.PurchaseRequestId, PackageId = d.PackageId, DirectAwardId = d.Id, BuyerId = d.BuyerId,
            Method = ProcurementMethod.DirectAward, DeliveryDate = DateTime.Today.AddDays(d.LeadTimeDays ?? 7),
            PaymentTerms = d.PaymentTerms ?? d.Vendor?.PaymentTerms, DeliveryAddress = Settings.DefaultDeliveryAddress, VatPercent = d.VatPercent,
            Notes = string.IsNullOrEmpty(d.Warranty) ? null : "Bảo hành: " + d.Warranty, CreatedAt = DateTime.Now
        };
        foreach (var l in d.Lines.OrderBy(l => l.SortOrder))
            po.Lines.Add(new PurchaseOrderLine { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.NegotiatedPrice, SortOrder = l.SortOrder });
        po.Recalculate();
        Db.PurchaseOrders.Add(po);
        await Db.SaveChangesAsync();
        Log(DocType.PO, po.Id, $"Tạo từ tờ trình {d.Number}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã duyệt {0}, tạo đơn mua hàng nháp {1}.", d.Number, po.Number);
        return Back();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var d = await Db.DirectAwards.FindAsync(id);
        if (d == null) return NotFound();
        if (d.Status is not (DirectAwardStatus.Draft or DirectAwardStatus.PendingApproval)) return BadRequest();
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do hủy."); return RedirectToAction(nameof(Details), new { id }); }
        await FlowService.CancelAsync(DocType.DirectAward, id);
        d.Status = DirectAwardStatus.Cancelled;
        Log(DocType.DirectAward, id, "Hủy tờ trình", reason);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã hủy {0}.", d.Number);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Điều kiện trình duyệt: đã thương thảo đủ giá, có tài liệu chứng minh (nếu căn cứ yêu cầu), trong hạn mức (trừ khẩn cấp)</summary>
    // ------------------------------------------------------------------ Báo giá NCC qua cổng
    /// <summary>Gửi hồ sơ chào giá chỉ định tới NCC trên cổng NCC (NCC nộp báo giá niêm phong). Gửi lại = vòng báo giá mới.</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestQuote(int id, DateTime? deadline, string? requirements)
    {
        var d = await Db.DirectAwards.Include(x => x.Vendor).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        IActionResult Fail(string m) { TempData["Error"] = m; return RedirectToAction(nameof(Details), new { id }); }
        if (d.Status != DirectAwardStatus.Draft) return Fail(I18n.T("Chỉ gửi yêu cầu báo giá khi hồ sơ đang soạn."));
        if (deadline == null || deadline <= DateTime.Now) return Fail(I18n.T("Hạn nộp báo giá phải ở tương lai."));
        if (!await Db.VendorUsers.AnyAsync(u => u.VendorId == d.VendorId && u.IsActive && u.IsApproved))
            return Fail(I18n.T("{0} chưa có tài khoản cổng NCC được xác nhận – nhập giá NCC chào thủ công trên hồ sơ.", d.Vendor?.Name));
        var round = d.QuoteRequestedAt.HasValue;
        foreach (var s in await Db.VendorSubmissions.Where(s => s.DirectAwardId == id && s.IsLatest).ToListAsync()) s.IsLatest = false;
        d.QuoteRequestedAt = DateTime.Now; d.QuoteDeadline = deadline; d.QuoteOpenedAt = null;
        d.QuoteRequirements = string.IsNullOrWhiteSpace(requirements) ? null : requirements.Trim();
        Log(DocType.DirectAward, id, round ? "Gửi lại yêu cầu báo giá cho NCC (vòng mới)" : "Gửi hồ sơ chào giá chỉ định cho NCC qua cổng", $"Hạn nộp {deadline.ToDateTime()}");
        await Db.SaveChangesAsync();
        await VendorMail.QuoteRequestedAsync(d, d.Vendor?.Name ?? "", Me);
        TempData["Success"] = I18n.T("Đã gửi yêu cầu báo giá tới {0}. NCC nộp báo giá niêm phong trên cổng NCC trước {1}.", d.Vendor?.Name, deadline.ToDateTime());
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Mở báo giá NCC đã nộp: đưa đơn giá chào vào hồ sơ để thương thảo</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> OpenQuote(int id)
    {
        var d = await Db.DirectAwards.Include(x => x.Vendor).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        if (d.Status != DirectAwardStatus.Draft) return BadRequest();
        var note = await HttpContext.RequestServices.GetRequiredService<SealingService>().UnsealDirectQuoteAsync(d, Me);
        if (note == null) { TempData["Error"] = I18n.T("NCC chưa nộp báo giá online."); return RedirectToAction(nameof(Details), new { id }); }
        Log(DocType.DirectAward, id, "Mở báo giá NCC", note);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã mở báo giá: giá NCC chào {0} đ (trước VAT). Thương thảo và cập nhật giá sau thương thảo.", d.ProposedTotal.ToMoney());
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<List<string>> SubmitProblemsAsync(DirectAward d)
    {
        var p = new List<string>();
        if (d.Lines.Any(l => l.ProposedPrice <= 0 || l.NegotiatedPrice <= 0)) p.Add("Nhập đủ đơn giá NCC chào và đơn giá sau thương thảo cho mọi dòng.");
        if (d.NegotiationDate == null) p.Add("Nhập ngày thương thảo.");
        if (ProcurementRules.RequiresEvidence(d.Reason) && !await Db.Attachments.AnyAsync(a => a.DocumentType == DocType.DirectAward && a.DocumentId == d.Id))
            p.Add($"Căn cứ \"{d.Reason.GetDisplayName()}\" cần đính kèm tài liệu chứng minh.");
        if (d.QuoteRequestedAt.HasValue && d.QuoteOpenedAt == null
            && await Db.VendorSubmissions.AnyAsync(s => s.DirectAwardId == d.Id && s.IsLatest && !s.IsWithdrawn && s.UnsealedAt == null))
            p.Add("NCC đã nộp báo giá online (đang niêm phong) – mở báo giá trước khi trình.");
        if (d.NegotiatedTotal > Settings.DirectAwardMax && d.Reason != DirectAwardReason.Emergency)
            p.Add($"Giá trị {d.NegotiatedTotal.ToMoney()} đ vượt hạn mức chỉ định {Settings.DirectAwardMax.ToMoney()} đ (chỉ được vượt khi khẩn cấp) – chuyển sang chào hàng cạnh tranh.");
        return p;
    }

    private async Task<DirectAward?> LoadAsync(int id)
    {
        var d = await Db.DirectAwards.Include(x => x.Vendor).Include(x => x.Buyer).Include(x => x.PurchaseRequest).ThenInclude(p => p!.Requester)
            .Include(x => x.Lines).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (d != null) d.Lines = d.Lines.OrderBy(l => l.SortOrder).ToList();
        return d;
    }

    private async Task LoadFormAsync(DirectAwardFormViewModel vm)
    {
        ViewBag.Vendors = new SelectList(await Db.Vendors.Where(v => v.Status == VendorStatus.Approved || v.Id == vm.VendorId).OrderBy(v => v.Name)
            .Select(v => new { v.Id, Name = v.Code + " - " + v.Name }).ToListAsync(), "Id", "Name", vm.VendorId);
        ViewBag.Max = Settings.DirectAwardMax;
    }
}
