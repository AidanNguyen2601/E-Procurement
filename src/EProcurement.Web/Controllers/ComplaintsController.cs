using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class ComplaintForm
{
    public int VendorId { get; set; }
    public int? PurchaseOrderId { get; set; }
    public int? GoodsReceiptId { get; set; }
    public int? GoodsReceiptLineId { get; set; }
    public int? QualityInspectionId { get; set; }
    public ComplaintType Type { get; set; } = ComplaintType.Quality;
    public ComplaintSeverity Severity { get; set; } = ComplaintSeverity.Minor;
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string? DesiredResolution { get; set; }
}

/// <summary>Khiếu nại NCC và theo dõi bảo hành</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class ComplaintsController : ProcControllerBase
{
    public ComplaintsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(ComplaintStatus? status)
    {
        var q = Db.VendorComplaints.AsNoTracking().Include(c => c.Vendor).Include(c => c.PurchaseOrder).AsQueryable();
        if (status.HasValue) q = q.Where(c => c.Status == status);
        ViewBag.Status = status;
        ViewBag.Counts = await Db.VendorComplaints.GroupBy(c => c.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        ViewData["Title"] = "Khiếu nại nhà cung cấp";
        return View(await q.OrderByDescending(c => c.Id).Take(300).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var c = await Db.VendorComplaints.AsNoTracking().Include(x => x.Vendor).Include(x => x.PurchaseOrder).Include(x => x.GoodsReceipt).Include(x => x.QualityInspection)
            .Include(x => x.GoodsReceiptLine).ThenInclude(l => l!.PurchaseOrderLine).Include(x => x.CreatedBy).Include(x => x.ClosedBy).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        ViewBag.History = await HistoryAsync(DocType.Complaint, id);
        ViewData["Title"] = "Khiếu nại " + c.Number;
        return View(c);
    }

    /// <summary>Tồn tại bảo hành: mọi dòng nhận hàng có số tháng bảo hành</summary>
    public async Task<IActionResult> Warranty(string? state, int? vendorId)
    {
        var lines = await Db.GoodsReceiptLines.AsNoTracking().Include(l => l.GoodsReceipt).ThenInclude(g => g!.PurchaseOrder).ThenInclude(p => p!.Vendor).Include(l => l.PurchaseOrderLine)
            .Where(l => l.WarrantyMonths > 0 && l.QuantityAccepted > 0).OrderByDescending(l => l.GoodsReceipt!.ReceiptDate).Take(1000).ToListAsync();
        var today = DateTime.Today;
        var rows = lines.Select(l => { var end = ComplaintRules.WarrantyEnd(l.GoodsReceipt!.ReceiptDate, l.WarrantyMonths)!.Value; return (Line: l, End: end, State: ComplaintRules.WarrantyState(end, today)); })
            .Where(r => (string.IsNullOrEmpty(state) || r.State == state) && (!vendorId.HasValue || r.Line.GoodsReceipt!.PurchaseOrder!.VendorId == vendorId)).OrderBy(r => r.End).ToList();
        ViewBag.State = state; ViewBag.Rows = rows;
        ViewData["Title"] = "Theo dõi bảo hành";
        return View();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int? poId, int? grnId, int? lineId, int? inspectionId)
    {
        var f = new ComplaintForm();
        if (lineId.HasValue)
        {
            var gl = await Db.GoodsReceiptLines.Include(l => l.GoodsReceipt).ThenInclude(g => g!.PurchaseOrder).Include(l => l.PurchaseOrderLine).FirstOrDefaultAsync(l => l.Id == lineId);
            if (gl == null) return NotFound();
            grnId = gl.GoodsReceiptId; poId = gl.GoodsReceipt!.PurchaseOrderId; f.GoodsReceiptLineId = gl.Id;
            f.Type = ComplaintType.Warranty; f.Title = "Yêu cầu bảo hành: " + gl.PurchaseOrderLine?.Description;
        }
        if (inspectionId.HasValue)
        {
            var qi = await Db.QualityInspections.FindAsync(inspectionId); if (qi == null) return NotFound();
            grnId = qi.GoodsReceiptId; poId = qi.PurchaseOrderId; f.QualityInspectionId = qi.Id; f.Title = "Hàng không đạt chất lượng – " + qi.Number;
        }
        if (grnId.HasValue && !poId.HasValue) poId = (await Db.GoodsReceipts.FindAsync(grnId))?.PurchaseOrderId;
        if (!poId.HasValue) return NotFound();
        var po = await Db.PurchaseOrders.Include(p => p.Vendor).FirstOrDefaultAsync(p => p.Id == poId);
        if (po?.VendorId == null) return NotFound();
        f.PurchaseOrderId = po.Id; f.GoodsReceiptId = grnId; f.VendorId = po.VendorId.Value;
        ViewBag.Po = po;
        return View(f);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ComplaintForm f)
    {
        var po = await Db.PurchaseOrders.Include(p => p.Vendor).FirstOrDefaultAsync(p => p.Id == f.PurchaseOrderId);
        if (po?.VendorId == null) return NotFound();
        DateTime? wEnd = null;
        if (f.GoodsReceiptLineId.HasValue)
        {
            var gl = await Db.GoodsReceiptLines.Include(l => l.GoodsReceipt).FirstOrDefaultAsync(l => l.Id == f.GoodsReceiptLineId && l.GoodsReceipt!.PurchaseOrderId == po.Id);
            if (gl == null) return BadRequest();
            wEnd = ComplaintRules.WarrantyEnd(gl.GoodsReceipt!.ReceiptDate, gl.WarrantyMonths);
            f.GoodsReceiptId = gl.GoodsReceiptId;
        }
        if (ComplaintRules.ValidateNew(f.Title, f.Description, f.Type, wEnd, DateTime.Today) is string err) ModelState.AddModelError(string.Empty, I18n.T(err));
        if (!ModelState.IsValid) { ViewBag.Po = po; return View(f); }
        var c = new VendorComplaint
        {
            Number = await DocNumbers.NextAsync(Db.VendorComplaints.Select(x => x.Number), "KN"), VendorId = po.VendorId.Value, PurchaseOrderId = po.Id,
            GoodsReceiptId = f.GoodsReceiptId, GoodsReceiptLineId = f.GoodsReceiptLineId, QualityInspectionId = f.QualityInspectionId,
            Type = f.Type, Severity = f.Severity, Title = f.Title.Trim(), Description = f.Description.Trim(), DesiredResolution = f.DesiredResolution, CreatedById = Me
        };
        Db.VendorComplaints.Add(c);
        await Db.SaveChangesAsync();
        Log(DocType.Complaint, c.Id, "Lập khiếu nại " + c.Number);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lập khiếu nại {0}. Gửi cho NCC để bắt đầu tính hạn phản hồi.", c.Number);
        return RedirectToAction(nameof(Details), new { id = c.Id });
    }

    private async Task<VendorComplaint?> LoadAsync(int id) => await Db.VendorComplaints.FirstOrDefaultAsync(c => c.Id == id);

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(int id)
    {
        var c = await LoadAsync(id); if (c == null) return NotFound();
        if (c.Status != ComplaintStatus.Open) { TempData["Error"] = I18n.T("Khiếu nại không ở trạng thái mới lập."); return RedirectToAction(nameof(Details), new { id }); }
        c.Status = ComplaintStatus.Sent; c.SentAt = DateTime.Now; c.ResponseDueDate = ComplaintRules.DueDate(c.Severity, DateTime.Today);
        Log(DocType.Complaint, id, "Gửi NCC", I18n.T("Hạn phản hồi {0:dd/MM/yyyy}", c.ResponseDueDate));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã gửi NCC. Hạn phản hồi: {0:dd/MM/yyyy}.", c.ResponseDueDate);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Chưa đạt: yêu cầu NCC bổ sung (vòng phản hồi mới, tính lại hạn)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestMore(int id, string? request)
    {
        var c = await LoadAsync(id); if (c == null) return NotFound();
        if (c.Status != ComplaintStatus.Responded) return BadRequest();
        if (string.IsNullOrWhiteSpace(request)) { TempData["Error"] = I18n.T("Nhập nội dung cần NCC bổ sung."); return RedirectToAction(nameof(Details), new { id }); }
        c.Status = ComplaintStatus.Sent; c.MoreInfoRequest = request.Trim(); c.ResponseDueDate = ComplaintRules.DueDate(c.Severity, DateTime.Today);
        Log(DocType.Complaint, id, "Yêu cầu NCC bổ sung phản hồi", c.MoreInfoRequest);
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(int id, string? resolution)
    {
        var c = await LoadAsync(id); if (c == null) return NotFound();
        if (c.Status is not (ComplaintStatus.Responded or ComplaintStatus.Sent)) return BadRequest();
        if (string.IsNullOrWhiteSpace(resolution)) { TempData["Error"] = I18n.T("Nhập kết luận xử lý."); return RedirectToAction(nameof(Details), new { id }); }
        c.Status = ComplaintStatus.Closed; c.Resolution = resolution.Trim(); c.ClosedAt = DateTime.Now; c.ClosedById = Me;
        Log(DocType.Complaint, id, "Đóng khiếu nại", c.Resolution);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã đóng khiếu nại.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var c = await LoadAsync(id); if (c == null) return NotFound();
        if (c.Status is ComplaintStatus.Closed or ComplaintStatus.Cancelled) return BadRequest();
        c.Status = ComplaintStatus.Cancelled;
        Log(DocType.Complaint, id, "Hủy khiếu nại");
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }
}
