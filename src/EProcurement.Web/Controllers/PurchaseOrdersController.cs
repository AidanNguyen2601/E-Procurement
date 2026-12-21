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
/// Đơn mua hàng (PO). Nháp → (vượt ngưỡng: chờ Giám đốc duyệt) → Đã duyệt → Gửi NCC
/// → Nhận một phần / Nhận đủ (qua phiếu nhận hàng) → Đánh giá NCC.
/// </summary>
/// <remarks>
/// Xem đơn hàng: Mua hàng, Giám đốc, Kế toán. Người duyệt theo luồng cấu hình mà không thuộc các vai trò này chỉ mở được
/// trang chi tiết và ra quyết định của đúng đơn được giao (<see cref="OnActionExecutionAsync"/>).
/// </remarks>
[Authorize]
public partial class PurchaseOrdersController : ProcControllerBase
{
    public PurchaseOrdersController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private ApprovalFlowService Flows => HttpContext.RequestServices.GetRequiredService<ApprovalFlowService>();

    public override async Task OnActionExecutionAsync(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context, Microsoft.AspNetCore.Mvc.Filters.ActionExecutionDelegate next)
    {
        if (!ApprovalRules.CanViewOrders(User))
        {
            var action = context.ActionDescriptor.RouteValues.TryGetValue("action", out var a) ? a : null;
            var assigned = action is nameof(Details) or nameof(Decide) && context.ActionArguments.TryGetValue("id", out var v) && v is int id
                           && await ApprovalFlowService.IsApproverOfAsync(Db, User, DocType.PO, id);
            if (!assigned) { context.Result = Forbid(); return; }
        }
        await base.OnActionExecutionAsync(context, next);
    }

    public async Task<IActionResult> Index(PoStatus? status, string? keyword, bool late = false, int? year = null, DateTime? from = null, DateTime? to = null, int? vendorId = null, ProcurementMethod? method = null)
    {
        var range = DateFilter.Resolve(year, from, to);
        var q = Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Buyer).AsNoTracking().Between(p => p.OrderDate, range);
        if (vendorId.HasValue) q = q.Where(p => p.VendorId == vendorId);
        if (method.HasValue) q = q.Where(p => p.Method == method);
        ViewBag.Range = range; ViewBag.VendorId = vendorId; ViewBag.Method = method;
        ViewBag.Vendors = await Db.Vendors.AsNoTracking().OrderBy(v => v.Name).Select(v => new KeyValuePair<int, string>(v.Id, v.Name)).ToListAsync();
        if (status.HasValue) q = q.Where(p => p.Status == status);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(p => p.Number.Contains(keyword) || (p.Vendor != null && p.Vendor.Name.Contains(keyword)));
        if (late) q = q.Where(p => (p.Status == PoStatus.Issued || p.Status == PoStatus.PartiallyReceived) && p.DeliveryDate < DateTime.Today);
        ViewBag.Status = status; ViewBag.Keyword = keyword; ViewBag.Late = late;
        return View(await q.OrderByDescending(p => p.OrderDate).ThenByDescending(p => p.Id).PageAsync(this));
    }

    /// <summary>Gợi ý giá khi chọn hàng / nhập đơn giá trên form đơn hàng</summary>
    [HttpGet]
    public async Task<IActionResult> ItemHint(int itemId, decimal? price, int? docId, string? unit = null)
    {
        if (!ApprovalRules.CanViewOrders(User)) return Forbid();
        var s = await Checks();
        var h = (await PurchaseHints.ForItemsAsync(Db, new[] { itemId }, excludePoId: docId, convertUnits: s.ConvertUnits)).GetValueOrDefault(itemId);
        var alert = h == null || price == null ? null : h.PriceAlert(price.Value, unit, s.PriceAlertPercent);
        return Json(new { messages = alert == null ? new List<string>() : new List<string> { alert }, price = h?.PriceSummary(unit) });
    }

    private Task<PurchaseCheckSettings> Checks() => HttpContext.RequestServices.GetRequiredService<SettingsStore>().PurchaseChecksAsync();

    public async Task<IActionResult> Details(int id)
    {
        var po = await LoadPoAsync(id);
        if (po == null) return NotFound();
        ViewBag.History = await HistoryAsync(DocType.PO, id);
        ViewBag.PoWarehouses = await Db.Warehouses.AsNoTracking().Where(w => w.IsActive || w.Id == po.WarehouseId).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).ToListAsync();
        ViewBag.Receipts = await Db.GoodsReceipts.Include(g => g.ReceivedBy).Include(g => g.Lines).Where(g => g.PurchaseOrderId == id).OrderBy(g => g.ReceiptDate).ToListAsync();
        ViewBag.Evaluation = await Db.VendorEvaluations.Include(e => e.Evaluator).FirstOrDefaultAsync(e => e.PurchaseOrderId == id);
        ViewBag.Shipments = await Db.PoShipments.Include(s => s.VendorUser).Where(s => s.PurchaseOrderId == id).OrderBy(s => s.CreatedAt).ToListAsync();
        ViewBag.Threshold = await Matrix.PoDirectorAsync(po.PurchaseRequest?.Department);
        ViewBag.OverCeiling = await OverCeilingAsync(po);
        ViewBag.CanDecide = await Flows.CanDecideOrderAsync(po, User);
        ViewBag.HasFlow = await Db.ApprovalTasks.AnyAsync(t => t.DocumentType == DocType.PO && t.DocumentId == id);
        ViewBag.PriceGap = await PriceSettlement.LoadAsync(Db, id);
        ViewBag.Changes = await Db.PurchaseOrderChanges.AsNoTracking().Include(c => c.Lines).Include(c => c.RequestedBy).Include(c => c.DecidedBy)
            .Where(c => c.PurchaseOrderId == id).OrderByDescending(c => c.Revision).ToListAsync();
        if (po.Status is PoStatus.Draft or PoStatus.PendingApproval or PoStatus.Approved)
        {
            var checks = await Checks();
            ViewBag.CheckPolicy = po.ContractId == null ? checks.PoPricePolicy : CheckPolicy.Warn;
            var hints = await PurchaseHints.ForItemsAsync(Db, po.Lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).ToList(), excludePoId: po.Id, convertUnits: checks.ConvertUnits);
            // PO đặt theo hợp đồng khung / từ PR đã kiểm: chỉ xét giá
            ViewBag.Hints = po.Lines.Where(l => l.ItemId != null && hints.ContainsKey(l.ItemId.Value))
                .Select(l => { var h = hints[l.ItemId!.Value]; return (l.Description, new List<string>(), h.PriceSummary(l.Unit), h.PriceAlert(l.UnitPrice, l.Unit, checks.PriceAlertPercent)); }).ToList();
        }
        return View(po);
    }

    /// <summary>Bản in đơn đặt hàng gửi NCC</summary>
    public async Task<IActionResult> Print(int id)
    {
        var po = await LoadPoAsync(id);
        return po == null ? NotFound() : View(po);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    /// <param name="prId">Lập từ đề nghị (bắt buộc PR đã chọn hình thức Mua sắm trực tiếp)</param>
    /// <param name="refPoId">PO tham chiếu cho mua sắm trực tiếp; để trống → hiện danh sách để chọn</param>
    public async Task<IActionResult> Create(int? prId, int? packageId, int? refPoId)
    {
        var vm = new PoFormViewModel { Number = "(tự sinh khi lưu)", DeliveryAddress = Settings.DefaultDeliveryAddress };
        if (prId.HasValue || packageId.HasValue)
        {
            // Mua sắm trực tiếp theo gói đã duyệt trong KHLCNT (các hình thức khác: PO sinh từ hồ sơ lựa chọn NCC)
            var (pkg, err) = await PackageForAsync(packageId, prId, ProcurementMethod.DirectPurchase);
            if (err != null || pkg == null) return BackToPackage(pkg, prId, err ?? "Không tìm thấy gói mua sắm.");
            var pr = Packages.Synthetic(pkg);
            var lead = Packages.Lead(pkg);
            vm.PurchaseRequestId = lead.Id; vm.PackageId = pkg.Id;
            pr.Id = lead.Id; pr.Number = pkg.Number; pr.NeededDate = pkg.PurchaseRequests.Min(r => r.NeededDate);

            var refs = await ProcurementRules.FindReferencesAsync(Db, pr, Settings);
            var chosen = refs.FirstOrDefault(r => r.Po.Id == refPoId);
            if (chosen == null || !chosen.CoversRequest)
            {
                ViewBag.PurchaseRequest = pr;
                ViewBag.Months = Settings.DirectPurchaseMonths;
                ViewBag.MaxPercent = Settings.DirectPurchaseMaxQuantityPercent;
                return View("SelectReference", refs);
            }

            vm.ReferencePoId = chosen.Po.Id;
            vm.VendorId = chosen.Po.VendorId;
            vm.PaymentTerms = chosen.Po.PaymentTerms;
            vm.VatPercent = Math.Round(chosen.Po.VatPercent, 0);
            vm.DeliveryDate = pr.NeededDate;
            // Đơn giá mặc định = đơn giá PO tham chiếu (không vượt giá đã mua)
            vm.Lines = pr.Lines.OrderBy(l => l.SortOrder)
                .Select(l => new LineInput { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, Price = chosen.PriceByItem[l.ItemId!.Value] }).ToList();
        }
        if (vm.Lines.Count == 0) vm.Lines.Add(new LineInput());
        await LoadFormAsync(vm);
        return View("Form", vm);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var po = await Db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);
        if (po == null) return NotFound();
        if (po.Status != PoStatus.Draft)
        {
            TempData["Error"] = I18n.T("Chỉ sửa được PO ở trạng thái Nháp.");
            return RedirectToAction(nameof(Details), new { id });
        }
        var vm = new PoFormViewModel
        {
            Id = po.Id, Number = po.Number, VendorId = po.VendorId, PurchaseRequestId = po.PurchaseRequestId, PackageId = po.PackageId, RfqId = po.RfqId,
            OrderDate = po.OrderDate, DeliveryDate = po.DeliveryDate, DeliveryAddress = po.DeliveryAddress, PaymentTerms = po.PaymentTerms, WarehouseId = po.WarehouseId,
            VatPercent = Math.Round(po.VatPercent, 0), Notes = po.Notes, ReferencePoId = po.ReferencePoId, PriceDeviationReason = po.PriceDeviationReason, StandardPriceReason = po.StandardPriceReason, OrderType = po.OrderType,
            Lines = po.Lines.OrderBy(l => l.SortOrder).Select(l => new LineInput { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, Price = l.UnitPrice }).ToList()
        };
        await LoadFormAsync(vm);
        ViewData["RowVersion"] = Concurrency.Token(po);
        return View("Form", vm);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(PoFormViewModel vm, bool submit = false)
    {
        vm.Lines = CleanLines(vm.Lines);
        if (vm.DeliveryDate < vm.OrderDate) ModelState.AddModelError(nameof(vm.DeliveryDate), I18n.T("Ngày giao hàng phải sau ngày đặt hàng"));
        var vendor = vm.VendorId.HasValue ? await Db.Vendors.FindAsync(vm.VendorId) : null;
        if (vendor != null && vendor.Status != VendorStatus.Approved)
            ModelState.AddModelError(nameof(vm.VendorId), I18n.T("NCC đang ở trạng thái \"{0}\", không được đặt hàng.", vendor.Status.GetDisplayName()));

        // Hình thức + PO tham chiếu: khi sửa lấy theo PO đã lưu, khi tạo mới lấy theo PR (không tin dữ liệu form)
        var existing = vm.Id == 0 ? null : await Db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(p => p.Id == vm.Id);
        ProcurementMethod? method;
        ProcurementPackage? pkg = null;
        if (existing != null) { method = existing.Method; vm.ReferencePoId = existing.ReferencePoId; vm.PurchaseRequestId = existing.PurchaseRequestId; vm.PackageId = existing.PackageId; }
        else if (vm.PurchaseRequestId.HasValue || vm.PackageId.HasValue)
        {
            // Lập từ đề nghị = mua sắm trực tiếp theo gói đã duyệt
            method = ProcurementMethod.DirectPurchase;
            (pkg, var perr) = await PackageForAsync(vm.PackageId, vm.PurchaseRequestId, ProcurementMethod.DirectPurchase);
            if (perr != null) ModelState.AddModelError(string.Empty, perr);
            if (pkg != null) { vm.PackageId = pkg.Id; vm.PurchaseRequestId = Packages.Lead(pkg).Id; }
        }
        else { method = null; vm.ReferencePoId = null; }

        var priceDeviation = false;
        if (method == ProcurementMethod.DirectPurchase)
            priceDeviation = await ValidateDirectPurchaseAsync(vm);

        // Bảng giá tiêu chuẩn: đơn lập tay có dòng vượt giá trần phải nêu lý do (đơn sinh từ hồ sơ lựa chọn NCC: lý do tự ghi khi trình)
        var sourced = vm.RfqId.HasValue || existing?.DirectAwardId != null || existing?.ContractId != null;
        if (!sourced && string.IsNullOrWhiteSpace(vm.StandardPriceReason))
        {
            var ids = vm.Lines.Where(l => l.ItemId.HasValue).Select(l => l.ItemId!.Value).Distinct().ToList();
            var std = await StandardPrices.CurrentAsync(Db, ids, vm.OrderDate);
            foreach (var o in StandardPrices.Exceeding(vm.Lines.Select(l => (l.ItemId, l.Description, l.Price)), std))
                ModelState.AddModelError(nameof(vm.StandardPriceReason), I18n.T("\"{0}\": {1} vượt giá trần {2} ({3}) – nhập lý do vượt giá trần.", o.Description, o.Price.ToMoney(), o.Std.Ceiling.ToMoney(), o.Std.ListNumber));
        }

        if (vm.WarehouseId.HasValue && !await Db.Warehouses.AnyAsync(w => w.Id == vm.WarehouseId && w.IsActive)) ModelState.AddModelError(nameof(vm.WarehouseId), I18n.T("Chọn kho đang dùng."));
        if (!ModelState.IsValid)
        {
            if (vm.Lines.Count == 0) vm.Lines.Add(new LineInput());
            await LoadFormAsync(vm);
            return View("Form", vm);
        }

        PurchaseOrder po;
        if (vm.Id == 0)
        {
            po = new PurchaseOrder
            {
                Number = await DocNumbers.NextAsync(Db.PurchaseOrders.Select(p => p.Number), "PO"),
                BuyerId = Me, PurchaseRequestId = vm.PurchaseRequestId, PackageId = vm.PackageId, CreatedAt = DateTime.Now,
                Method = method, ReferencePoId = method == ProcurementMethod.DirectPurchase ? vm.ReferencePoId : null
            };
            Db.PurchaseOrders.Add(po);
        }
        else
        {
            po = await Db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == vm.Id) ?? throw new InvalidOperationException();
            if (po.Status != PoStatus.Draft) return BadRequest();
            Db.PurchaseOrderLines.RemoveRange(po.Lines);
            po.Lines.Clear();
        }
        po.VendorId = vm.VendorId; po.OrderDate = vm.OrderDate; po.DeliveryDate = vm.DeliveryDate; po.DeliveryAddress = vm.DeliveryAddress; po.WarehouseId = vm.WarehouseId;
        po.PaymentTerms = vm.PaymentTerms ?? vendor?.PaymentTerms; po.VatPercent = vm.VatPercent; po.Notes = vm.Notes;
        po.PriceDeviationReason = priceDeviation ? vm.PriceDeviationReason!.Trim() : null;
        po.StandardPriceReason = string.IsNullOrWhiteSpace(vm.StandardPriceReason) ? null : vm.StandardPriceReason.Trim();
        po.OrderType = string.IsNullOrWhiteSpace(vm.OrderType) ? null : vm.OrderType.Trim();
        var s = 1;
        foreach (var l in vm.Lines)
            po.Lines.Add(new PurchaseOrderLine { ItemId = l.ItemId, Description = l.Description.Trim(), Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.Price, SortOrder = s++ });
        po.Recalculate();
        await Db.SaveChangesAsync();

        if (vm.Id == 0)
        {
            Log(DocType.PO, po.Id, po.Method == ProcurementMethod.DirectPurchase ? "Tạo đơn mua sắm trực tiếp" : "Tạo đơn mua hàng",
                po.ReferencePoId.HasValue ? "Căn cứ: " + await Db.PurchaseOrders.Where(p => p.Id == po.ReferencePoId).Select(p => p.Number).FirstAsync() : null);
            if (pkg != null)
            {
                foreach (var r in pkg.PurchaseRequests.Where(r => r.Status == PrStatus.Approved)) Log(DocType.PR, r.Id, $"Mua hàng lập {po.Number} (gói {pkg.Number})");
                Log(DocType.Package, pkg.Id, $"Lập đơn mua sắm trực tiếp {po.Number}");
                await Packages.StartAsync(Db, pkg.Id);
            }
            await Db.SaveChangesAsync();
        }
        if (submit) return await Submit(po.Id, null);
        TempData["Success"] = I18n.T("Đã lưu {0}.", po.Number);
        return RedirectToAction(nameof(Details), new { id = po.Id });
    }

    /// <summary>Trình duyệt: dưới ngưỡng → tự duyệt; vượt ngưỡng → chờ Giám đốc</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id, string? checkReason)
    {
        var po = await Db.PurchaseOrders.FindAsync(id);
        if (po == null) return NotFound();
        if (po.Status != PoStatus.Draft) return BadRequest();
        // giá cao hơn lần mua gần nhất: chỉ cảnh báo / bắt buộc lý do / chặn theo thiết lập (đơn theo hợp đồng giữ giá hợp đồng nên không xét)
        var checks = await Checks();
        if (checks.PoPricePolicy != CheckPolicy.Warn && po.ContractId == null)
        {
            await Db.Entry(po).Collection(p => p.Lines).LoadAsync();
            var warns = await PurchaseHints.PoPriceWarningsAsync(Db, po, checks);
            if (warns.Count > 0)
            {
                if (checks.PoPricePolicy == CheckPolicy.Block)
                {
                    TempData["Error"] = I18n.T("Không trình duyệt được – đơn giá cao hơn lần mua gần nhất: ") + string.Join(" ", warns);
                    return RedirectToAction(nameof(Details), new { id });
                }
                if (string.IsNullOrWhiteSpace(checkReason))
                {
                    TempData["Error"] = I18n.T("Đơn hàng có dòng cao giá hơn lần mua gần nhất – nhập lý do rồi trình lại.");
                    return RedirectToAction(nameof(Details), new { id });
                }
                Log(DocType.PO, id, "Trình duyệt dù đơn giá cao hơn lần mua gần nhất", VendorMailText.Cut(checkReason.Trim() + " | " + string.Join(" ", warns), 1000));
            }
        }
        var award = po.DirectAwardId.HasValue ? await Db.DirectAwards.FindAsync(po.DirectAwardId) : null;
        var poLimit = await Matrix.PoDirectorAsync(po.PurchaseRequestId == null ? null
            : await Db.PurchaseRequests.Where(p => p.Id == po.PurchaseRequestId).Select(p => p.Department).FirstOrDefaultAsync());
        var contract = po.ContractId.HasValue ? await Db.Contracts.FindAsync(po.ContractId) : null;
        var contractUsed = contract == null ? 0 : await Db.PurchaseOrders
            .Where(p => p.ContractId == contract.Id && p.Id != po.Id && p.Status != PoStatus.Cancelled).SumAsync(p => (decimal?)p.SubTotal) ?? 0;
        // Bảng giá tiêu chuẩn: dòng vượt giá trần → bắt buộc lý do + Giám đốc duyệt (kể cả dưới ngưỡng / theo hợp đồng / chỉ định)
        var over = await OverCeilingAsync(po);
        if (over.Count > 0 && string.IsNullOrWhiteSpace(po.StandardPriceReason))
        {
            var source = po.ContractId.HasValue ? "hợp đồng " + contract?.Number : po.DirectAwardId.HasValue ? "hồ sơ chỉ định " + award?.Number
                : po.RfqId.HasValue ? "chào giá cạnh tranh " + await Db.Rfqs.Where(r => r.Id == po.RfqId).Select(r => r.Number).FirstOrDefaultAsync() : null;
            if (source == null)
            {
                TempData["Error"] = I18n.T("Có dòng vượt giá trần bảng giá tiêu chuẩn – sửa đơn, nhập lý do vượt giá trần trước khi trình.");
                return RedirectToAction(nameof(Details), new { id });
            }
            po.StandardPriceReason = $"Đơn giá theo kết quả lựa chọn NCC ({source})";
        }
        // Đơn theo hợp đồng / tờ trình đã được Giám đốc duyệt và không vượt giá trần: không duyệt lại, kể cả khi có luồng cấu hình
        var preApproved = over.Count == 0 && ((contract is { Status: ContractStatus.Active } && contractUsed + po.SubTotal <= contract.Value)
                                              || (award is { Status: DirectAwardStatus.Approved } && po.Total <= award.NegotiatedGrandTotal));
        // Kết quả RFQ chia cho nhiều NCC: cộng dồn các đơn cùng RFQ khi xét luồng và ngưỡng, để việc chia không làm giảm cấp duyệt
        var siblings = await SplitSiblingsAsync(po);
        var amount = po.Total + siblings;
        if (!preApproved)
        {
            var items = await Db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == id).Select(l => l.ItemId).ToListAsync();
            var dept = po.PurchaseRequestId == null ? await Db.Users.Where(u => u.Id == po.BuyerId).Select(u => u.Department).FirstOrDefaultAsync()
                : await Db.PurchaseRequests.Where(p => p.Id == po.PurchaseRequestId).Select(p => p.Department).FirstOrDefaultAsync();
            // vượt giá trần hoặc vượt giá tham chiếu: luồng nào cũng phải có Giám đốc
            var directorReason = over.Count > 0 ? "vượt giá trần tiêu chuẩn" : po.PriceDeviationReason != null ? "đơn giá cao hơn PO tham chiếu" : null;
            if (await Flows.StartAsync(DocType.PO, id, po.CompanyId, po.BuyerId, dept, await Flows.CategoriesAsync(items), amount, directorReason) is { } flow)
            {
                po.Status = flow.Completed ? PoStatus.Approved : PoStatus.PendingApproval;
                Log(DocType.PO, id, $"Trình duyệt theo luồng {flow.FlowName}"[..Math.Min(100, $"Trình duyệt theo luồng {flow.FlowName}".Length)], directorReason == null ? null : $"Cần Giám đốc: {directorReason}. Lý do: {po.StandardPriceReason ?? po.PriceDeviationReason}");
                foreach (var (action, note) in flow.Logs) Log(DocType.PO, id, action, note);
                await Db.SaveChangesAsync();
                TempData["Success"] = I18n.T("Đã gửi {0} theo luồng \"{1}\" – {2}.", po.Number, flow.FlowName, po.Status.GetDisplayName());
                return RedirectToAction(nameof(Details), new { id });
            }
        }
        if (over.Count > 0 && !User.IsAdmin())
        {
            po.Status = PoStatus.PendingApproval;
            Log(DocType.PO, id, "Trình Giám đốc duyệt – vượt giá trần tiêu chuẩn",
                string.Join("; ", over.Select(o => $"{o.Description}: {o.Price.ToMoney()} > trần {o.Std.Ceiling.ToMoney()} ({o.Std.ListNumber})")) + ". Lý do: " + po.StandardPriceReason);
        }
        else if (contract is { Status: ContractStatus.Active } && contractUsed + po.SubTotal <= contract.Value)
        {
            // Kết quả đấu thầu và hợp đồng đã được Giám đốc phê duyệt → đặt hàng trong giá trị hợp đồng không duyệt lại
            po.Status = PoStatus.Approved;
            Log(DocType.PO, id, $"Duyệt theo hợp đồng {contract.Number} (đã thực hiện {(contractUsed + po.SubTotal).ToMoney()}/{contract.Value.ToMoney()} đ)");
        }
        else if (award is { Status: DirectAwardStatus.Approved } && po.Total <= award.NegotiatedGrandTotal)
        {
            // Giám đốc đã duyệt đúng NCC và giá trên tờ trình chỉ định → không duyệt lại
            po.Status = PoStatus.Approved;
            Log(DocType.PO, id, $"Duyệt theo tờ trình chỉ định {award.Number} đã được Giám đốc phê duyệt");
        }
        else if (amount > poLimit && !User.IsAdmin())
        {
            po.Status = PoStatus.PendingApproval;
            Log(DocType.PO, id, "Trình Giám đốc duyệt", siblings > 0
                ? $"Giá trị {po.Total.ToMoney()}, cộng các đơn cùng RFQ chia kết quả {amount.ToMoney()} vượt ngưỡng {poLimit.ToMoney()}"
                : $"Giá trị {po.Total.ToMoney()} vượt ngưỡng {poLimit.ToMoney()}");
        }
        else if (po.PriceDeviationReason != null && !User.IsAdmin())
        {
            po.Status = PoStatus.PendingApproval;
            Log(DocType.PO, id, "Trình Giám đốc duyệt", "Mua sắm trực tiếp có đơn giá cao hơn PO tham chiếu: " + po.PriceDeviationReason);
        }
        else
        {
            po.Status = PoStatus.Approved;
            Log(DocType.PO, id, "Duyệt (dưới ngưỡng phân cấp)");
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = $"{po.Number}: {po.Status.GetDisplayName()}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.PO)]
    public async Task<IActionResult> Decide(int id, bool approve, string? comment, string? returnUrl)
    {
        var po = await Db.PurchaseOrders.FindAsync(id);
        if (po == null) return NotFound();
        if (po.Status != PoStatus.PendingApproval) return BadRequest();
        if (!await Flows.CanDecideOrderAsync(po, User)) return Forbid();
        var decision = await HttpContext.RequestServices.GetRequiredService<ApprovalDecisions>().OrderAsync(po, User, approve, comment);
        if (!decision.Ok) { TempData["Error"] = decision.Error; return RedirectToAction(nameof(Details), new { id }); }
        Log(DocType.PO, id, decision.Action, decision.Comment);
        await Db.SaveChangesAsync();
        TempData["Success"] = approve ? (po.Status == PoStatus.PendingApproval ? I18n.T("Đã ghi nhận. {0} chuyển bước duyệt kế tiếp.", po.Number) : I18n.T("Đã duyệt {0}.", po.Number)) : I18n.T("Đã trả lại {0} để chỉnh sửa.", po.Number);
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Gửi đơn hàng cho NCC</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Issue(int id)
    {
        var po = await Db.PurchaseOrders.FindAsync(id);
        if (po == null) return NotFound();
        if (po.Status != PoStatus.Approved) return BadRequest();
        po.Status = PoStatus.Issued;
        po.IssuedAt = DateTime.Now;
        Log(DocType.PO, id, "Gửi NCC");
        await Db.SaveChangesAsync();
        await VendorMail.OrderIssuedAsync(po, Me);
        TempData["Success"] = I18n.T("Đã gửi {0} cho nhà cung cấp. Dùng nút In để xuất đơn đặt hàng.", po.Number);
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var po = await Db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);
        if (po == null) return NotFound();
        if (po.Status is PoStatus.Received or PoStatus.Cancelled || po.Lines.Any(l => l.ReceivedQuantity > 0))
        {
            TempData["Error"] = I18n.T("Không thể hủy PO đã nhận hàng.");
            return RedirectToAction(nameof(Details), new { id });
        }
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = I18n.T("Vui lòng nhập lý do hủy.");
            return RedirectToAction(nameof(Details), new { id });
        }
        po.Status = PoStatus.Cancelled;
        await Flows.CancelAsync(DocType.PO, id);
        foreach (var ch in await Db.PurchaseOrderChanges.Where(c => c.PurchaseOrderId == id && c.Status == PoChangeStatus.Pending).ToListAsync())
        { ch.Status = PoChangeStatus.Withdrawn; ch.DecidedById = Me; ch.DecidedAt = DateTime.Now; ch.DecisionNote = "Đơn hàng bị hủy"; }
        Log(DocType.PO, id, "Hủy đơn mua hàng", reason);
        var rfq = await RfqRemainders.OrderCancelledAsync(Db, po);
        if (rfq != null) Log(DocType.RFQ, rfq.Id, $"Hủy {po.Number} – phần hàng trở lại trạng thái chưa có NCC", reason);
        await Db.SaveChangesAsync();
        await VendorMail.OrderCancelledAsync(po, reason, Me);
        TempData["Success"] = I18n.T("Đã hủy {0}.", po.Number) + (rfq == null ? "" : " " + I18n.T("Phần hàng của đơn chưa có nhà cung cấp: mở {0} để chuyển cho nhà cung cấp khác.", rfq.Number));
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Đánh giá NCC sau khi nhận đủ hàng – cập nhật điểm trung bình của NCC</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Evaluate(int id, VendorEvaluation model)
    {
        var po = await Db.PurchaseOrders.FindAsync(id);
        if (po == null || po.VendorId == null) return NotFound();
        if (po.Status != PoStatus.Received) return BadRequest();
        if (await Db.VendorEvaluations.AnyAsync(e => e.PurchaseOrderId == id))
        {
            TempData["Error"] = I18n.T("Đơn hàng này đã được đánh giá.");
            return RedirectToAction(nameof(Details), new { id });
        }
        int Clamp(int v) => Math.Clamp(v, 1, 5);
        Db.VendorEvaluations.Add(new VendorEvaluation
        {
            VendorId = po.VendorId.Value, PurchaseOrderId = id, EvaluatorId = Me, Quality = Clamp(model.Quality), Delivery = Clamp(model.Delivery),
            Price = Clamp(model.Price), Service = Clamp(model.Service), Comment = model.Comment, CreatedAt = DateTime.Now
        });
        await Db.SaveChangesAsync();

        var evals = await Db.VendorEvaluations.Where(e => e.VendorId == po.VendorId).ToListAsync();
        var vendor = await Db.Vendors.FindAsync(po.VendorId);
        if (vendor != null) vendor.Rating = Math.Round(evals.Average(e => e.Average), 2);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã đánh giá nhà cung cấp. Điểm trung bình mới: {0:0.00}/5.", vendor?.Rating);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Các dòng của PO vượt giá trần bảng giá tiêu chuẩn đang hiệu lực tại ngày đặt hàng</summary>
    private async Task<List<(string Description, decimal Price, StandardPrice Std)>> OverCeilingAsync(PurchaseOrder po)
    {
        var lines = await Db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == po.Id).Select(l => new { l.ItemId, l.Description, l.UnitPrice }).ToListAsync();
        var ids = lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
        if (ids.Count == 0) return new();
        var std = await StandardPrices.CurrentAsync(Db, ids, po.OrderDate);
        return StandardPrices.Exceeding(lines.Select(l => (l.ItemId, l.Description, l.UnitPrice)), std);
    }

    /// <summary>
    /// Kiểm tra điều kiện mua sắm trực tiếp: PO tham chiếu còn hiệu lực, cùng NCC, chỉ gồm mặt hàng đã mua,
    /// khối lượng cộng dồn không vượt hạn mức, đơn giá không cao hơn (nếu cao hơn phải có lý do).
    /// </summary>
    /// <returns>true nếu có dòng vượt đơn giá tham chiếu (kèm lý do hợp lệ) → bắt buộc Giám đốc duyệt</returns>
    private async Task<bool> ValidateDirectPurchaseAsync(PoFormViewModel vm)
    {
        var refPo = vm.ReferencePoId.HasValue
            ? await Db.PurchaseOrders.Include(p => p.Lines).AsNoTracking().FirstOrDefaultAsync(p => p.Id == vm.ReferencePoId)
            : null;
        if (refPo == null) { ModelState.AddModelError(string.Empty, I18n.T("Mua sắm trực tiếp cần có PO tham chiếu.")); return false; }
        if (refPo.Status != PoStatus.Received)
            ModelState.AddModelError(string.Empty, I18n.T("PO tham chiếu {0} chưa nhận đủ hàng.", refPo.Number));
        if (vm.Id == 0 && refPo.OrderDate < ProcurementRules.ReferenceCutoff(Settings))
            ModelState.AddModelError(string.Empty, I18n.T("PO tham chiếu {0} đã quá {1} tháng.", refPo.Number, Settings.DirectPurchaseMonths));
        if (vm.VendorId != refPo.VendorId)
            ModelState.AddModelError(nameof(vm.VendorId), I18n.T("Mua sắm trực tiếp phải đặt cùng NCC với PO tham chiếu {0}.", refPo.Number));

        var c = await ProcurementRules.BuildCandidateAsync(Db, refPo, Settings, excludePoId: vm.Id == 0 ? null : vm.Id);
        var deviation = false;
        foreach (var g in vm.Lines.GroupBy(l => l.ItemId))
        {
            var name = g.First().Description;
            if (!g.Key.HasValue || !c.RemainingByItem.TryGetValue(g.Key.Value, out var remaining))
            {
                ModelState.AddModelError(string.Empty, I18n.T("\"{0}\" không có trong PO tham chiếu {1}, không được mua trực tiếp.", name, refPo.Number));
                continue;
            }
            var qty = g.Sum(l => l.Quantity);
            if (qty > remaining)
                ModelState.AddModelError(string.Empty, I18n.T("\"{0}\": đặt {1}, vượt khối lượng còn được mua trực tiếp ({2} = {3:0}% PO tham chiếu trừ phần đã mua).", name, qty.ToQty(), remaining.ToQty(), Settings.DirectPurchaseMaxQuantityPercent));
            if (g.Any(l => l.Price > c.PriceByItem[g.Key.Value])) deviation = true;
        }
        if (deviation && string.IsNullOrWhiteSpace(vm.PriceDeviationReason))
            ModelState.AddModelError(nameof(vm.PriceDeviationReason), I18n.T("Có dòng đơn giá cao hơn PO tham chiếu: nhập lý do (đơn sẽ phải trình Giám đốc duyệt)."));
        return deviation;
    }

    private async Task<PurchaseOrder?> LoadPoAsync(int id)
    {
        var po = await Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Buyer).Include(p => p.PurchaseRequest).Include(p => p.Rfq)
            .Include(p => p.ReferencePo).Include(p => p.DirectAward).Include(p => p.Contract).Include(p => p.Lines).AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (po != null) po.Lines = po.Lines.OrderBy(l => l.SortOrder).ToList();
        return po;
    }

    /// <summary>Đổi kho nhận khi đơn chưa nhận đủ (đơn sinh từ hồ sơ lựa chọn NCC, hoặc đổi kế hoạch nhập kho)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetWarehouse(int id, int? warehouseId)
    {
        var po = await Db.PurchaseOrders.FirstOrDefaultAsync(p => p.Id == id);
        if (po == null) return NotFound();
        if (po.Status is PoStatus.Received or PoStatus.Cancelled) { TempData["Error"] = I18n.T("Đơn đã nhận đủ hoặc đã đóng."); return RedirectToAction(nameof(Details), new { id }); }
        var w = warehouseId.HasValue ? await Db.Warehouses.FirstOrDefaultAsync(x => x.Id == warehouseId && x.IsActive) : null;
        if (warehouseId.HasValue && w == null) { TempData["Error"] = I18n.T("Chọn kho đang dùng."); return RedirectToAction(nameof(Details), new { id }); }
        po.WarehouseId = w?.Id;
        Log(DocType.PO, id, "Đổi kho nhận", w?.Name ?? "(chưa chỉ định)");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu kho nhận.");
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task LoadFormAsync(PoFormViewModel vm)
    {
        ViewBag.Warehouses = await Db.Warehouses.AsNoTracking().Where(w => w.IsActive || w.Id == vm.WarehouseId).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).ToListAsync();
        ViewBag.Vendors = new SelectList(await Db.Vendors.Where(v => v.Status == VendorStatus.Approved || v.Id == vm.VendorId).OrderBy(v => v.Name)
            .Select(v => new { v.Id, Name = v.Code + " - " + v.Name }).ToListAsync(), "Id", "Name", vm.VendorId);
        ViewBag.PurchaseRequest = vm.PurchaseRequestId.HasValue ? await Db.PurchaseRequests.FindAsync(vm.PurchaseRequestId) : null;
        if (vm.ReferencePoId.HasValue)
        {
            var refPo = await Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Lines).AsNoTracking().FirstAsync(p => p.Id == vm.ReferencePoId);
            ViewBag.Reference = await ProcurementRules.BuildCandidateAsync(Db, refPo, Settings, excludePoId: vm.Id == 0 ? null : vm.Id);
            ViewBag.MaxPercent = Settings.DirectPurchaseMaxQuantityPercent;
        }
        await LoadItemsJsonAsync();
    }
}
