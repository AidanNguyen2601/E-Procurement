using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record GrniLine(PurchaseOrder Po, PurchaseOrderLine Line, GrniRow Row);

/// <summary>Báo cáo dự phòng chi phí hàng đã nhận chưa có hóa đơn (GRNI / accrual) tại ngày chốt kỳ</summary>
[Authorize(Roles = AppRoles.Finance + "," + AppRoles.Director)]
public class GrniController : Controller
{
    private readonly EProcDbContext _db;
    public GrniController(EProcDbContext db) => _db = db;

    public async Task<IActionResult> Index(DateTime? asOf, int? vendorId)
    {
        var date = (asOf ?? DateTime.Today).Date;
        var q = _db.GoodsReceiptLines.AsNoTracking().Where(l => l.QuantityAccepted > 0 && l.GoodsReceipt!.ReceiptDate <= date && l.GoodsReceipt.PurchaseOrder!.Status != PoStatus.Cancelled);
        if (vendorId.HasValue) q = q.Where(l => l.GoodsReceipt!.PurchaseOrder!.VendorId == vendorId);
        var receipts = (await q.Select(l => new { l.PurchaseOrderLineId, l.GoodsReceipt!.ReceiptDate, l.QuantityAccepted }).ToListAsync())
            .GroupBy(x => x.PurchaseOrderLineId).ToDictionary(g => g.Key, g => g.Select(x => (x.ReceiptDate, x.QuantityAccepted)).ToList());
        var ids = receipts.Keys.ToList();
        var returned = (await _db.VendorReturnLines.AsNoTracking().Where(l => ids.Contains(l.PurchaseOrderLineId) && l.VendorReturn!.Status == ReturnStatus.Confirmed && l.VendorReturn.ReturnDate <= date)
            .Select(l => new { l.PurchaseOrderLineId, l.Quantity }).ToListAsync()).GroupBy(x => x.PurchaseOrderLineId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var invoiced = (await _db.InvoiceLines.AsNoTracking().Where(l => ids.Contains(l.PurchaseOrderLineId) && l.Invoice!.Status != InvoiceStatus.Rejected && l.Invoice.InvoiceDate <= date)
            .Select(l => new { l.PurchaseOrderLineId, l.Quantity }).ToListAsync()).GroupBy(x => x.PurchaseOrderLineId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var lines = await _db.PurchaseOrderLines.AsNoTracking().Include(l => l.PurchaseOrder).ThenInclude(p => p!.Vendor).Where(l => ids.Contains(l.Id)).ToListAsync();
        var rows = lines.Select(l => new GrniLine(l.PurchaseOrder!, l, GrniRules.Compute(new GrniInput(l.Id, l.UnitPrice, l.PurchaseOrder!.VatPercent, receipts[l.Id], returned.GetValueOrDefault(l.Id), invoiced.GetValueOrDefault(l.Id)), date)))
            .Where(r => r.Row.UncoveredQty > 0).OrderByDescending(r => r.Row.AgeDays).ThenBy(r => r.Po.Number).ToList();
        ViewBag.AsOf = date; ViewBag.VendorId = vendorId;
        ViewBag.Vendors = await _db.Vendors.AsNoTracking().OrderBy(v => v.Name).Select(v => new KeyValuePair<int, string>(v.Id, v.Name)).ToListAsync();
        ViewData["Title"] = "Hàng đã nhận chưa có hóa đơn (GRNI)";
        return View(rows);
    }
}
