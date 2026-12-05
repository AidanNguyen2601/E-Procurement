using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class InspectionLineInput { public int Id { get; set; } public decimal Inspected { get; set; } public decimal Defect { get; set; } public string? Reason { get; set; } }

public class InspectionForm
{
    public string? Note { get; set; }
    public List<InspectionLineInput> Lines { get; set; } = new();
    public List<string?> Captions { get; set; } = new();
}

/// <summary>
/// Kiểm tra chất lượng đầu vào (IQC): phiếu tự lập khi nhận hàng có mặt hàng bắt buộc kiểm tra. Người kiểm tra ghi số lượng lỗi,
/// lý do và ảnh chứng cứ; kết quả Đạt / Đạt có điều kiện / Không đạt cộng vào điểm rủi ro NCC. Lô lỗi có thể lập ngay phiếu trả hàng.
/// </summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class QualityInspectionsController : ProcControllerBase
{
    public QualityInspectionsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private static readonly string[] ImageExt = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };
    private const int MaxPhotos = 8;

    public async Task<IActionResult> Index(InspectionStatus? status)
    {
        var q = Db.QualityInspections.AsNoTracking().Include(x => x.Vendor).Include(x => x.GoodsReceipt).Include(x => x.PurchaseOrder).Include(x => x.Inspector).AsQueryable();
        if (status.HasValue) q = q.Where(x => x.Status == status);
        ViewBag.Status = status;
        ViewBag.Counts = await Db.QualityInspections.GroupBy(x => x.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        ViewData["Title"] = "Kiểm tra chất lượng đầu vào";
        return View(await q.OrderBy(x => x.Status == InspectionStatus.Pending ? 0 : 1).ThenByDescending(x => x.Id).Take(300).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var x = await Db.QualityInspections.AsNoTracking().Include(q => q.Vendor).Include(q => q.GoodsReceipt).Include(q => q.PurchaseOrder).Include(q => q.Inspector)
            .FirstOrDefaultAsync(q => q.Id == id);
        return await DetailsViewAsync(x);
    }

    private async Task<IActionResult> DetailsViewAsync(QualityInspection? x)
    {
        if (x == null) return NotFound();
        x.Lines = await Db.QualityInspectionLines.AsNoTracking().Include(l => l.GoodsReceiptLine).ThenInclude(l => l!.PurchaseOrderLine).Where(l => l.QualityInspectionId == x.Id).OrderBy(l => l.Id).ToListAsync();
        ViewBag.Photos = await Db.QualityInspectionPhotos.AsNoTracking().Where(p => p.QualityInspectionId == x.Id).Select(p => new { p.Id, p.FileName, p.Caption, p.Size }).ToListAsync();
        ViewBag.CanPerform = x.Status == InspectionStatus.Pending && User.IsPurchasing();
        ViewBag.History = await HistoryAsync(DocType.Inspection, x.Id);
        ViewData["Title"] = "Kiểm tra chất lượng " + x.Number;
        return View("Details", x);
    }

    public async Task<IActionResult> Photo(int id)
    {
        var p = await Db.QualityInspectionPhotos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return p == null ? NotFound() : File(p.Data, p.ContentType, p.FileName);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(60 * 1024 * 1024)]
    public async Task<IActionResult> Perform(int id, InspectionForm f, List<IFormFile>? photos)
    {
        var q = await Db.QualityInspections.Include(x => x.Lines).ThenInclude(l => l.GoodsReceiptLine).ThenInclude(l => l!.PurchaseOrderLine).Include(x => x.GoodsReceipt).FirstOrDefaultAsync(x => x.Id == id);
        if (q == null) return NotFound();
        if (q.Status != InspectionStatus.Pending) return BadRequest();
        if (await ConflictBlockAsync(q.VendorId) is string cb) { TempData["Error"] = cb; return RedirectToAction(nameof(Details), new { id }); }
        if (await SodGuardAsync(Sod.ReceiveInspect, new int?[] { q.GoodsReceipt!.ReceivedById }, I18n.T("người nhận hàng không được tự kiểm tra chất lượng lô đó")) is string sod) { TempData["Error"] = sod; return RedirectToAction(nameof(Details), new { id }); }

        var input = f.Lines.ToDictionary(l => l.Id);
        var errors = QualityRules.Validate(q.Lines.Select(l =>
        {
            input.TryGetValue(l.Id, out var i);
            return (l.GoodsReceiptLine!.PurchaseOrderLine!.Description, l.GoodsReceiptLine.QuantityAccepted, i?.Inspected ?? 0, i?.Defect ?? 0, i?.Reason);
        }));
        var files = (photos ?? new()).Where(p => p.Length > 0).ToList();
        if (files.Count > MaxPhotos) errors.Add(I18n.T("Tối đa {0} ảnh chứng cứ.", MaxPhotos));
        foreach (var p in files)
        {
            if (!ImageExt.Contains(Path.GetExtension(p.FileName).ToLowerInvariant())) errors.Add(I18n.T("Ảnh \"{0}\": chỉ nhận jpg, png, webp, gif.", p.FileName));
            else if (p.Length > 8 * 1024 * 1024) errors.Add(I18n.T("Ảnh \"{0}\" quá 8 MB.", p.FileName));
        }
        var hasDefect = f.Lines.Any(l => l.Defect > 0);
        if (hasDefect && files.Count == 0) errors.Add(I18n.T("Lô có lỗi: đính kèm ít nhất một ảnh chứng cứ."));
        if (errors.Count > 0) { TempData["Error"] = string.Join(" ", errors); return RedirectToAction(nameof(Details), new { id }); }

        foreach (var l in q.Lines)
        {
            var i = input[l.Id];
            l.QuantityInspected = i.Inspected; l.QuantityDefect = i.Defect; l.DefectReason = i.Defect > 0 ? i.Reason?.Trim() : null;
        }
        q.Status = QualityRules.Evaluate(q.Lines.Select(l => (l.QuantityInspected, l.QuantityDefect)));
        q.Note = string.IsNullOrWhiteSpace(f.Note) ? null : f.Note.Trim(); q.InspectorId = Me; q.InspectedAt = DateTime.Now;
        for (var n = 0; n < files.Count; n++)
        {
            using var ms = new MemoryStream(); await files[n].CopyToAsync(ms);
            q.Photos.Add(new QualityInspectionPhoto { FileName = Path.GetFileName(files[n].FileName), ContentType = files[n].ContentType is { Length: > 0 and <= 100 } ct ? ct : "image/jpeg", Size = ms.Length, Data = ms.ToArray(), Caption = n < f.Captions.Count ? f.Captions[n] : null });
        }
        var inspected = q.Lines.Sum(l => l.QuantityInspected); var defect = q.Lines.Sum(l => l.QuantityDefect);
        Log(DocType.Inspection, id, "Kết quả kiểm tra: " + q.Status.GetDisplayName(), $"Kiểm {inspected:0.##}, lỗi {defect:0.##} ({QualityRules.DefectRate(inspected, defect):P1})");
        if (q.Status != InspectionStatus.Passed)
        {
            var buyer = await Db.PurchaseOrders.Where(p => p.Id == q.PurchaseOrderId).Select(p => p.BuyerId).FirstOrDefaultAsync();
            var to = (await Db.Users.Where(u => u.IsActive && u.Role == AppRoles.Director).Select(u => u.Id).ToListAsync()).Append(buyer).Distinct();
            foreach (var uid in to)
                Db.Notifications.Add(new Notification { UserId = uid, Kind = NotificationKind.Warning, Title = $"Lô hàng {q.GoodsReceipt!.Number} {q.Status.GetDisplayName().ToLower()} kiểm tra chất lượng", Message = $"Lỗi {defect:0.##}/{inspected:0.##} – xử lý trả hàng hoặc khiếu nại NCC.", Url = $"/QualityInspections/Details/{id}", CreatedAt = DateTime.Now });
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi kết quả kiểm tra: {0}.", q.Status.GetDisplayName());
        return RedirectToAction(nameof(Details), new { id });
    }
}
