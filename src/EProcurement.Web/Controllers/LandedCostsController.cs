using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class LandedCostForm
{
    public int GoodsReceiptId { get; set; }
    public LandedCostKind Kind { get; set; } = LandedCostKind.Freight;
    public AllocationMethod Method { get; set; } = AllocationMethod.ByValue;
    public DateTime Date { get; set; } = DateTime.Today;
    public int? VendorId { get; set; }
    public string? ProviderName { get; set; }
    public string? InvoiceRef { get; set; }
    public decimal Amount { get; set; }
    public decimal VatAmount { get; set; }
    public string? Note { get; set; }
}

/// <summary>Chi phí mua hàng (vận chuyển, bảo hiểm, thuế nhập khẩu…) phân bổ vào giá vốn hàng của phiếu nhận</summary>
[Authorize(Roles = AppRoles.Finance + "," + AppRoles.Purchasing + "," + AppRoles.Director)]
public class LandedCostsController : ProcControllerBase
{
    public LandedCostsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(bool cancelled = false)
    {
        ViewBag.Cancelled = cancelled;
        ViewData["Title"] = "Chi phí mua hàng";
        var q = Db.LandedCosts.AsNoTracking().Include(x => x.Vendor).Include(x => x.GoodsReceipt).ThenInclude(g => g!.PurchaseOrder)
            .Where(x => cancelled ? x.CancelledAt != null : x.CancelledAt == null);
        return View(await q.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).PageAsync(this));
    }

    /// <summary>Dòng phiếu nhận còn hiệu lực kèm giá trị hàng (số đạt × đơn giá nhập)</summary>
    private Task<List<GoodsReceiptLine>> LinesAsync(int grId) =>
        Db.GoodsReceiptLines.AsNoTracking().Include(l => l.PurchaseOrderLine).Where(l => l.GoodsReceiptId == grId && l.QuantityAccepted > 0).OrderBy(l => l.Id).ToListAsync();

    private static decimal UnitCost(GoodsReceiptLine l) => l.UnitCost ?? l.PurchaseOrderLine?.UnitPrice ?? 0;

    [Authorize(Roles = AppRoles.Finance + "," + AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int grId)
    {
        var g = await Db.GoodsReceipts.AsNoTracking().Include(x => x.PurchaseOrder).ThenInclude(p => p!.Vendor).FirstOrDefaultAsync(x => x.Id == grId);
        if (g == null) return NotFound();
        ViewBag.Receipt = g; ViewBag.Lines = await LinesAsync(grId);
        ViewBag.Vendors = await Db.Vendors.AsNoTracking().OrderBy(v => v.Name).Select(v => new KeyValuePair<int, string>(v.Id, v.Name)).ToListAsync();
        ViewData["Title"] = I18n.T("Chi phí mua hàng – {0}", g.Number);
        return View(new LandedCostForm { GoodsReceiptId = grId });
    }

    [Authorize(Roles = AppRoles.Finance + "," + AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LandedCostForm f)
    {
        var g = await Db.GoodsReceipts.Include(x => x.PurchaseOrder).FirstOrDefaultAsync(x => x.Id == f.GoodsReceiptId);
        if (g == null) return NotFound();
        IActionResult Back(string err) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Create), new { grId = g.Id }); }
        f.Amount = Math.Round(f.Amount, 0); f.VatAmount = Math.Round(f.VatAmount, 0);
        if (LandedCostRules.Validate(f.Amount, f.VatAmount, f.Date, g.ReceiptDate) is string err) return Back(err);
        if (f.VendorId.HasValue && !await Db.Vendors.AnyAsync(v => v.Id == f.VendorId)) return BadRequest();
        if (f.VendorId == null && string.IsNullOrWhiteSpace(f.ProviderName)) return Back("Chọn nhà cung cấp dịch vụ hoặc ghi tên đơn vị cung cấp.");
        var lines = await LinesAsync(g.Id);
        var alloc = LandedCostRules.Allocate(f.Amount, lines.Select(l => new LandedCostRules.Basis(l.Id, l.QuantityAccepted, Math.Round(l.QuantityAccepted * UnitCost(l), 0))).ToList(), f.Method);
        if (alloc.Count == 0) return Back("Phiếu nhận không có dòng hàng đạt để phân bổ.");
        var c = new LandedCost
        {
            Number = await DocNumbers.NextAsync(Db.LandedCosts.Select(x => x.Number), "CPM"), GoodsReceiptId = g.Id, Kind = f.Kind, Method = f.Method, Date = f.Date.Date,
            VendorId = f.VendorId, ProviderName = f.VendorId.HasValue ? null : f.ProviderName!.Trim(), InvoiceRef = string.IsNullOrWhiteSpace(f.InvoiceRef) ? null : f.InvoiceRef.Trim(),
            Amount = f.Amount, VatAmount = f.VatAmount, Note = string.IsNullOrWhiteSpace(f.Note) ? null : f.Note.Trim(), CreatedById = Me
        };
        foreach (var (line, amount) in alloc) c.Lines.Add(new LandedCostLine { GoodsReceiptLineId = line, Amount = amount });
        Db.LandedCosts.Add(c);
        await Db.SaveChangesAsync();
        Log(DocType.LandedCost, c.Id, $"Ghi nhận chi phí mua hàng {c.Kind.GetDisplayName()} {c.Amount.ToMoney()} đ cho phiếu nhận {g.Number}", c.Method.GetDisplayName());
        Log(DocType.PO, g.PurchaseOrderId, $"Chi phí mua hàng {c.Number} – {c.Amount.ToMoney()} đ (phiếu nhận {g.Number})");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận {0} và phân bổ vào {1} dòng hàng.", c.Number, c.Lines.Count);
        return RedirectToAction(nameof(Details), new { id = c.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var c = await Db.LandedCosts.AsNoTracking().Include(x => x.Vendor).Include(x => x.CreatedBy).Include(x => x.CancelledBy)
            .Include(x => x.GoodsReceipt).ThenInclude(g => g!.PurchaseOrder).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        c.Lines = await Db.LandedCostLines.IgnoreQueryFilters().AsNoTracking().Include(l => l.GoodsReceiptLine).ThenInclude(g => g!.PurchaseOrderLine)
            .Where(l => l.LandedCostId == id).OrderBy(l => l.GoodsReceiptLineId).ToListAsync();
        ViewBag.History = await HistoryAsync(DocType.LandedCost, id);
        ViewData["Title"] = I18n.T("Chi phí mua hàng {0}", c.Number);
        return View(c);
    }

    [Authorize(Roles = AppRoles.Finance + "," + AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var c = await Db.LandedCosts.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (c.CancelledAt != null) return RedirectToAction(nameof(Details), new { id });
        if (c.AccountingBatchId != null) { TempData["Error"] = I18n.T("Chứng từ đã xuất bút toán kế toán – không hủy được; lập bút toán điều chỉnh ở phần mềm kế toán."); return RedirectToAction(nameof(Details), new { id }); }
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do hủy."); return RedirectToAction(nameof(Details), new { id }); }
        c.CancelledAt = DateTime.Now; c.CancelledById = Me; c.CancelReason = reason.Trim().Length > 500 ? reason.Trim()[..500] : reason.Trim();
        await Db.SaveChangesAsync();
        Log(DocType.LandedCost, c.Id, "Hủy chi phí mua hàng", c.CancelReason);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã hủy {0}.", c.Number);
        return RedirectToAction(nameof(Details), new { id });
    }
}
