using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Phiếu nhận hàng (GRN): ghi nhận số lượng đạt / không đạt theo từng dòng PO</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class GoodsReceiptsController : ProcControllerBase
{
    public GoodsReceiptsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(int? year = null, DateTime? from = null, DateTime? to = null, int? vendorId = null, string? keyword = null)
    {
        var range = DateFilter.Resolve(year, from, to);
        var q = Db.GoodsReceipts.Include(g => g.PurchaseOrder).ThenInclude(p => p!.Vendor).Include(g => g.ReceivedBy).Include(g => g.Lines).Between(g => g.ReceiptDate, range);
        if (vendorId.HasValue) q = q.Where(g => g.PurchaseOrder!.VendorId == vendorId);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(g => g.Number.Contains(keyword) || g.PurchaseOrder!.Number.Contains(keyword) || (g.DeliveryNoteNo != null && g.DeliveryNoteNo.Contains(keyword)));
        ViewBag.Range = range; ViewBag.VendorId = vendorId; ViewBag.Keyword = keyword;
        ViewBag.Cancelled = await IncludingCancelled().Where(g => g.CancelledAt != null).Include(g => g.PurchaseOrder).Include(g => g.CancelledBy).AsNoTracking()
            .OrderByDescending(g => g.CancelledAt).Take(20).ToListAsync();
        ViewBag.Vendors = await Db.Vendors.AsNoTracking().OrderBy(v => v.Name).Select(v => new KeyValuePair<int, string>(v.Id, v.Name)).ToListAsync();
        return View(await q.OrderByDescending(g => g.ReceiptDate).ThenByDescending(g => g.Id).PageAsync(this));
    }

    /// <summary>Mọi phiếu nhận của pháp nhân đang làm việc, gồm cả phiếu đã hủy</summary>
    private IQueryable<GoodsReceipt> IncludingCancelled()
    {
        var entity = HttpContext.RequestServices.GetRequiredService<ICurrentEntity>();
        var (all, id) = (entity.All, entity.Id);
        return Db.GoodsReceipts.IgnoreQueryFilters().Where(x => all || x.CompanyId == id);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var g = await Db.GoodsReceipts.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
        if (g == null) return NotFound();
        IActionResult Back() => RedirectToAction(nameof(Details), new { id });
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do hủy."); return Back(); }
        var po = await Db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == g.PurchaseOrderId);
        if (po == null) return NotFound();
        var problems = await ReceiptCancellation.ProblemsAsync(Db, g, po);
        if (problems.Count > 0) { TempData["Error"] = I18n.T("Không hủy được {0}: {1}", g.Number, string.Join(" ", problems)); return Back(); }
        reason = reason.Trim(); if (reason.Length > 500) reason = reason[..500];
        await ReceiptCancellation.ApplyAsync(Db, g, po, Me, reason, (t, i, a, c) => Log(t, i, a, c));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã hủy {0}. Đơn hàng: {1}.", g.Number, po.Status.GetDisplayName());
        return Back();
    }

    public async Task<IActionResult> Details(int id)
    {
        var g = await IncludingCancelled().Include(x => x.Warehouse).Include(x => x.PurchaseOrder).ThenInclude(p => p!.Vendor).Include(x => x.ReceivedBy).Include(x => x.CancelledBy)
            .AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (g == null) return NotFound();
        g.Lines = await Db.GoodsReceiptLines.IgnoreQueryFilters().Where(l => l.GoodsReceiptId == id).Include(l => l.PurchaseOrderLine).AsNoTracking().OrderBy(l => l.Id).ToListAsync();
        ViewBag.Inspection = await Db.QualityInspections.AsNoTracking().FirstOrDefaultAsync(q => q.GoodsReceiptId == id);
        ViewBag.LandedCosts = await Db.LandedCosts.AsNoTracking().Where(c => c.GoodsReceiptId == id && c.CancelledAt == null).OrderBy(c => c.Date).ToListAsync();
        var lineIds = g.Lines.Select(l => l.Id).ToList();
        ViewBag.AssetCounts = await Db.FixedAssets.Where(a => a.GoodsReceiptLineId != null && lineIds.Contains(a.GoodsReceiptLineId.Value))
            .GroupBy(a => a.GoodsReceiptLineId!.Value).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var note = ReceiptPhotos.NoteFor(g.Number);
        ViewBag.Photos = await Db.Attachments.AsNoTracking().Where(a => a.DocumentType == DocType.PO && a.DocumentId == g.PurchaseOrderId && a.Note == note && a.ContentType.StartsWith("image/"))
            .OrderBy(a => a.Id).Select(a => new PhotoRef(a.Id, a.FileName)).ToListAsync();
        return View(g);
    }

    private int Work => HttpContext.RequestServices.GetRequiredService<ICurrentEntity>().WorkId;

    private async Task LoadWarehousesAsync()
    {
        await WarehouseStock.EnsureDefaultAsync(Db, Work);
        ViewBag.Warehouses = await Db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).ToListAsync();
    }

    /// <summary>Kho nhập: kho được chọn (phải đang dùng) hoặc kho mặc định khi không chọn</summary>
    private async Task<Warehouse?> ResolveWarehouseAsync(int? id) =>
        id.HasValue ? await Db.Warehouses.FirstOrDefaultAsync(w => w.Id == id && w.IsActive) : await WarehouseStock.EnsureDefaultAsync(Db, Work);

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int poId)
    {
        var po = await Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == poId);
        if (po == null) return NotFound();
        if (po.Status is not (PoStatus.Issued or PoStatus.PartiallyReceived))
        {
            TempData["Error"] = I18n.T("Chỉ nhận hàng cho PO đã gửi NCC.");
            return RedirectToAction("Details", "PurchaseOrders", new { id = poId });
        }
        await LoadWarehousesAsync();
        return View(new ReceiptFormViewModel
        {
            PurchaseOrderId = poId, PurchaseOrder = po,
            WarehouseId = po.WarehouseId,
            Lines = po.Lines.OrderBy(l => l.SortOrder).Select(l => new ReceiptLineInput
            {
                PurchaseOrderLineId = l.Id, Description = l.Description, Unit = l.Unit, Ordered = l.Quantity, Received = l.ReceivedQuantity,
                QuantityAccepted = l.RemainingQuantity
            }).ToList()
        });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ReceiptFormViewModel vm)
    {
        var po = await Db.PurchaseOrders.Include(p => p.Vendor).Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == vm.PurchaseOrderId);
        if (po == null) return NotFound();
        if (po.Status is not (PoStatus.Issued or PoStatus.PartiallyReceived)) return BadRequest();
        if (await SodGuardAsync(Sod.PoReceive, new int?[] { await Sod.PoCreatorAsync(Db, po.Id) }, I18n.T("người lập PO không được nhận hàng cho chính PO đó")) is string sod) { TempData["Error"] = sod; return RedirectToAction("Details", "PurchaseOrders", new { id = po.Id }); }

        foreach (var l in vm.Lines)
        {
            var pl = po.Lines.FirstOrDefault(x => x.Id == l.PurchaseOrderLineId);
            if (pl == null) continue;
            if (l.QuantityAccepted > pl.RemainingQuantity)
                ModelState.AddModelError(string.Empty, I18n.T("\"{0}\": số nhận đạt ({1}) vượt số còn lại ({2}).", pl.Description, l.QuantityAccepted.ToQty(), pl.RemainingQuantity.ToQty()));
            if (QualityRules.SerialError(l.SerialNumbers, l.QuantityAccepted) is string se) ModelState.AddModelError(string.Empty, "\"" + pl.Description + "\": " + I18n.T(se));
            if (QualityRules.ExpiryError(l.ExpiryDate, vm.ReceiptDate) is string ee) ModelState.AddModelError(string.Empty, "\"" + pl.Description + "\": " + I18n.T(ee));
            l.Description = pl.Description; l.Unit = pl.Unit; l.Ordered = pl.Quantity; l.Received = pl.ReceivedQuantity;
        }
        if (vm.Lines.All(l => l.QuantityAccepted <= 0 && l.QuantityRejected <= 0))
            ModelState.AddModelError(string.Empty, I18n.T("Nhập số lượng nhận cho ít nhất một dòng."));
        if (vm.ReceiptDate > DateTime.Today) ModelState.AddModelError(nameof(vm.ReceiptDate), I18n.T("Ngày nhận không được ở tương lai"));
        var warehouse = await ResolveWarehouseAsync(vm.WarehouseId ?? po.WarehouseId);   // không chọn: kho nhận của đơn, rồi kho mặc định
        if (warehouse == null) ModelState.AddModelError(nameof(vm.WarehouseId), I18n.T("Chọn kho đang dùng."));
        if (!ModelState.IsValid)
        {
            vm.PurchaseOrder = po;
            await LoadWarehousesAsync();
            return View(vm);
        }

        var g = new GoodsReceipt
        {
            WarehouseId = warehouse!.Id,
            Number = await DocNumbers.NextAsync(Db.GoodsReceipts.IgnoreQueryFilters().Select(x => x.Number), "GRN"), PurchaseOrderId = po.Id,
            ReceiptDate = vm.ReceiptDate, DeliveryNoteNo = vm.DeliveryNoteNo, Note = vm.Note, ReceivedById = Me, CreatedAt = DateTime.Now
        };
        foreach (var l in vm.Lines.Where(l => l.QuantityAccepted > 0 || l.QuantityRejected > 0))
        {
            g.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = l.PurchaseOrderLineId, UnitCost = po.Lines.First(x => x.Id == l.PurchaseOrderLineId).UnitPrice, QuantityAccepted = l.QuantityAccepted, QuantityRejected = l.QuantityRejected, Note = l.Note,
                LotNo = string.IsNullOrWhiteSpace(l.LotNo) ? null : l.LotNo.Trim(), ExpiryDate = l.ExpiryDate?.Date, SerialNumbers = string.IsNullOrWhiteSpace(l.SerialNumbers) ? null : string.Join("\n", QualityRules.ParseSerials(l.SerialNumbers)), WarrantyMonths = l.WarrantyMonths > 0 ? l.WarrantyMonths : null });
            po.Lines.First(x => x.Id == l.PurchaseOrderLineId).ReceivedQuantity += l.QuantityAccepted;
        }
        Db.GoodsReceipts.Add(g);

        po.Status = po.Lines.All(l => l.ReceivedQuantity >= l.Quantity) ? PoStatus.Received : PoStatus.PartiallyReceived;
        await Db.SaveChangesAsync();
        Log(DocType.PO, po.Id, $"Nhận hàng {g.Number}" + (po.Status == PoStatus.Received ? " – đã nhận đủ" : " – nhận một phần"),
            vm.Lines.Any(l => l.QuantityRejected > 0) ? "Có hàng không đạt, trả lại NCC." : null);

        // Kiểm tra chất lượng đầu vào: tự lập phiếu khi lô có mặt hàng bắt buộc kiểm tra (hoặc cấu hình kiểm tra mọi lô)
        var itemIds = po.Lines.Where(l => l.ItemId.HasValue && g.Lines.Any(x => x.PurchaseOrderLineId == l.Id && x.QuantityAccepted > 0)).Select(l => l.ItemId!.Value).Distinct().ToList();
        var needInspect = g.Lines.Any(x => x.QuantityAccepted > 0) && (Settings.InspectAllReceipts || await Db.Items.AnyAsync(i => itemIds.Contains(i.Id) && i.InspectOnReceipt));
        if (needInspect)
        {
            var qi = new QualityInspection { Number = await DocNumbers.NextAsync(Db.QualityInspections.Select(x => x.Number), "KT"), GoodsReceiptId = g.Id, PurchaseOrderId = po.Id, VendorId = po.VendorId!.Value };
            foreach (var gl in g.Lines.Where(x => x.QuantityAccepted > 0)) qi.Lines.Add(new QualityInspectionLine { GoodsReceiptLineId = gl.Id, QuantityInspected = gl.QuantityAccepted });
            Db.QualityInspections.Add(qi);
            await Db.SaveChangesAsync();
            Log(DocType.Inspection, qi.Id, $"Lập phiếu kiểm tra chất lượng cho {g.Number}");
            TempData["Info"] = I18n.T("Lô hàng cần kiểm tra chất lượng đầu vào: {0}.", qi.Number);
        }

        await PoLifecycle.CompleteUpstreamAsync(Db, po, "Nhận đủ hàng", (t, i, a) => Log(t, i, a));
        await Db.SaveChangesAsync();

        TempData["Success"] = I18n.T("Đã lập {0}. Đơn hàng: {1}.", g.Number, po.Status.GetDisplayName()) + (po.Status == PoStatus.Received ? I18n.T(" Hãy đánh giá nhà cung cấp.") : "");
        return RedirectToAction("Details", "PurchaseOrders", new { id = po.Id });
    }
}
