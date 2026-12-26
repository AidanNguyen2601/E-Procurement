using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public record ForecastRow(Item Item, decimal[] Series, ForecastResult Result, string Source, ItemStockPolicy? Policy, decimal SuggestedReorderPoint, decimal SuggestedSafety);

/// <summary>Tồn kho theo điểm đặt hàng lại và dự báo nhu cầu: cảnh báo hàng sắp hết, lập đề nghị mua bổ sung, dự báo theo tháng</summary>
public class WarehouseLevelInput { public int WarehouseId { get; set; } public decimal? ReorderPoint { get; set; } public decimal? TargetQty { get; set; } }

[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class InventoryController : ProcControllerBase
{
    public InventoryController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(StockState? state, bool xlsx = false)
    {
        var all = await Stock.LoadAsync(Db, DateTime.Today);
        var rows = state.HasValue ? all.Where(r => r.State == state).ToList() : all;
        var val = await StockValuation.LoadAsync(Db);
        ItemValue? V(StockRow r) => val.Items.TryGetValue((r.Policy.CompanyId, r.Item.Id), out var v) ? v : null;
        if (xlsx)
        {
            var t = new ReportTable
            {
                Title = "Tồn kho", Columns = { new("Mã"), new("Hàng hóa"), new("ĐVT"), new("Tồn", ColumnKind.Number), new("Đơn giá BQ", ColumnKind.Money), new("Giá trị tồn", ColumnKind.Money), new("Đang về", ColumnKind.Number), new("Điểm đặt lại", ColumnKind.Number), new("Tồn an toàn", ColumnKind.Number), new("Trạng thái"), new("Đề xuất đặt", ColumnKind.Number) },
                Rows = rows.Select(r => new object?[] { r.Item.Code, r.Item.Name, r.Item.Unit, r.OnHand, V(r)?.AvgCost, V(r)?.Value, r.OnOrder, r.Policy.ReorderPoint, r.Policy.SafetyStock, r.State.GetDisplayName(), r.Suggested }).ToList()
            };
            return File(XlsxWriter.Write("Tồn kho " + DateTime.Today.ToString("yyyyMMdd"), null, new[] { t }), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"ton-kho-{DateTime.Today:yyyyMMdd}.xlsx");
        }
        ViewBag.Values = val.Items.GroupBy(k => k.Key.Item).ToDictionary(g => g.Key, g => { var q = g.Sum(x => x.Value.Qty); var v = g.Sum(x => x.Value.Value); return new ItemValue(q, v, q > 0 ? Math.Round(v / q, 2) : 0); });   // xem mọi pháp nhân: cộng các pháp nhân
        ViewBag.TotalValue = val.TotalValue;
        ViewBag.Counts = all.GroupBy(r => r.State).ToDictionary(g => g.Key, g => g.Count()); ViewBag.State = state;
        var tracked = all.Select(r => r.Item.Id).ToList();
        ViewBag.Untracked = await Db.Items.AsNoTracking().Where(i => !tracked.Contains(i.Id)).OrderBy(i => i.Name).Take(500).ToListAsync();
        ViewData["Title"] = "Tồn kho & đặt hàng lại";
        return View(rows);
    }

    public async Task<IActionResult> Item(int id)
    {
        var item = await Db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id); if (item == null) return NotFound();
        var row = (await Stock.LoadAsync(Db, DateTime.Today, id)).FirstOrDefault();
        var p = row?.Policy ?? await Db.ItemStockPolicies.AsNoTracking().FirstOrDefaultAsync(x => x.ItemId == id) ?? new ItemStockPolicy { ItemId = id, TrackFrom = DateTime.Today };
        ViewBag.Item = item; ViewBag.Row = row; ViewBag.Policy = p;
        var val = await StockValuation.LoadAsync(Db);
        ViewBag.Value = val.Items.Where(k => k.Key.Item == id).Select(k => k.Value).ToList() is { Count: > 0 } vs ? new ItemValue(vs.Sum(v => v.Qty), vs.Sum(v => v.Value), vs.Sum(v => v.Qty) > 0 ? Math.Round(vs.Sum(v => v.Value) / vs.Sum(v => v.Qty), 2) : 0) : null;
        ViewBag.MoveCost = val.MovementCost;
        await WarehouseStock.EnsureDefaultAsync(Db, Work);
        ViewBag.Warehouses = await Db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).ToListAsync();
        ViewBag.WhQty = (await WarehouseStock.LoadAsync(Db, new[] { id })).Where(s => s.Key.Item == id).ToDictionary(s => s.Key.Warehouse, s => s.Value);
        ViewBag.Lots = await LotStock.LoadAsync(Db, new[] { id });
        ViewBag.Levels = await Db.WarehouseStockLevels.AsNoTracking().Where(l => l.ItemId == id).ToDictionaryAsync(l => l.WarehouseId);
        ViewBag.Moves = await Db.StockMovements.AsNoTracking().Include(m => m.User).Where(m => m.ItemId == id).OrderByDescending(m => m.Date).ThenByDescending(m => m.Id).Take(100).ToListAsync();
        ViewBag.Receipts = await Db.GoodsReceiptLines.AsNoTracking().Where(l => l.PurchaseOrderLine!.ItemId == id && l.GoodsReceipt!.ReceiptDate >= p.TrackFrom)
            .Select(l => new { l.GoodsReceipt!.Number, l.GoodsReceipt.ReceiptDate, l.QuantityAccepted, Po = l.PurchaseOrderLine!.PurchaseOrder!.Number }).OrderByDescending(x => x.ReceiptDate).Take(50).ToListAsync();
        var returns = await Db.VendorReturnLines.AsNoTracking().Where(l => l.PurchaseOrderLine!.ItemId == id && l.VendorReturn!.Status == ReturnStatus.Confirmed && (l.VendorReturn.ConfirmedAt ?? l.VendorReturn.ReturnDate) >= p.TrackFrom)
            .Select(l => new { l.VendorReturn!.Number, ReceiptDate = l.VendorReturn.ConfirmedAt ?? l.VendorReturn.ReturnDate, QuantityAccepted = -l.Quantity, Po = l.PurchaseOrderLine!.PurchaseOrder!.Number }).ToListAsync();
        ViewBag.Receipts = ((IEnumerable<dynamic>)ViewBag.Receipts).Concat(returns.Select(r => (dynamic)r)).OrderByDescending(x => (DateTime)x.ReceiptDate).ToList();
        ViewData["Title"] = item.Name; return View();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePolicy(int itemId, DateTime? trackFrom, decimal opening, decimal? openingUnitCost, decimal reorderPoint, decimal safetyStock, decimal reorderQty, int leadTimeDays, bool isActive = true, string? note = null)
    {
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Item), new { id = itemId }); }
        if (!await Db.Items.AnyAsync(i => i.Id == itemId)) return NotFound();
        if (opening < 0 || reorderPoint < 0 || safetyStock < 0 || reorderQty < 0) return Back(I18n.T("Các số lượng không được âm."));
        if (openingUnitCost < 0) return Back(I18n.T("Đơn giá không được âm."));
        if (leadTimeDays < 0 || leadTimeDays > 365) return Back(I18n.T("Thời gian giao hàng từ 0 đến 365 ngày."));
        if (reorderPoint > 0 && safetyStock > reorderPoint) return Back(I18n.T("Tồn an toàn không được lớn hơn điểm đặt hàng lại."));
        var p = await Db.ItemStockPolicies.FirstOrDefaultAsync(x => x.ItemId == itemId);
        var isNew = p == null; if (p == null) { p = new ItemStockPolicy { ItemId = itemId }; Db.ItemStockPolicies.Add(p); }
        p.TrackFrom = (trackFrom ?? DateTime.Today).Date; p.Opening = opening; p.OpeningUnitCost = openingUnitCost; p.ReorderPoint = reorderPoint; p.SafetyStock = safetyStock; p.ReorderQty = reorderQty; p.LeadTimeDays = leadTimeDays;
        p.IsActive = isActive; p.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(); p.UpdatedAt = DateTime.Now;
        await Db.SaveChangesAsync();
        TempData["Success"] = isNew ? I18n.T("Đã bắt đầu theo dõi tồn kho mặt hàng này.") : I18n.T("Đã lưu chính sách tồn kho.");
        return Back();
    }

    private int Work => HttpContext.RequestServices.GetRequiredService<ICurrentEntity>().WorkId;

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int itemId, StockMovementType type, decimal quantity, DateTime? date, string? department, string? note, int? warehouseId = null, string? lot = null)
    {
        IActionResult Back(string? err = null, string? ok = null) { if (err != null) TempData["Error"] = err; if (ok != null) TempData["Success"] = ok; return RedirectToAction(nameof(Item), new { id = itemId }); }
        var row = (await Stock.LoadAsync(Db, DateTime.Today, itemId)).FirstOrDefault(); if (row == null) return Back(I18n.T("Mặt hàng chưa được theo dõi tồn kho."));
        var d = (date ?? DateTime.Today).Date;
        if (d > DateTime.Today) return Back(I18n.T("Ngày không được ở tương lai."));
        if (d < row.Policy.TrackFrom.Date) return Back(I18n.T("Ngày không được trước ngày bắt đầu theo dõi."));
        if (quantity == 0) return Back(I18n.T("Nhập số lượng khác 0."));
        if (type is not (StockMovementType.Issue or StockMovementType.Adjust)) return BadRequest();   // chuyển kho có phiếu riêng
        var wh = warehouseId.HasValue ? await Db.Warehouses.FirstOrDefaultAsync(w => w.Id == warehouseId && w.IsActive) : await WarehouseStock.EnsureDefaultAsync(Db, Work);
        if (wh == null) return Back(I18n.T("Chọn kho đang dùng."));
        var have = await WarehouseStock.OnHandAsync(Db, itemId, wh.Id);
        var picks = new List<LotPick> { new(null, null, quantity) };
        if (type == StockMovementType.Issue)
        {
            if (quantity < 0) return Back(I18n.T("Số lượng xuất phải lớn hơn 0."));
            if (quantity > have) return Back(I18n.T("Số lượng xuất ({0}) vượt tồn hiện có của kho {1} ({2}).", quantity.ToQty(), wh.Name, have.ToQty()));
            var lots = (await LotStock.LoadAsync(Db, new[] { itemId })).Where(l => l.WarehouseId == wh.Id);
            (picks, var lotError) = LotStock.Allocate(quantity, lot, lots, have, d, skipExpired: true);
            if (lotError != null) return Back(lotError);
        }
        else if (have + quantity < 0) return Back(I18n.T("Điều chỉnh làm tồn âm."));
        else if (string.IsNullOrWhiteSpace(note)) return Back(I18n.T("Nêu lý do điều chỉnh (kiểm kê, hư hỏng…)."));
        foreach (var pick in picks) Db.StockMovements.Add(new StockMovement { ItemId = itemId, Type = type, Quantity = pick.Qty, LotNo = pick.LotNo, LotExpiry = pick.Expiry, Date = d, WarehouseId = wh.Id, Department = string.IsNullOrWhiteSpace(department) ? null : department.Trim(), Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), UserId = Me });
        await Db.SaveChangesAsync();
        return Back(ok: type == StockMovementType.Issue ? I18n.T("Đã ghi nhận xuất kho.") : I18n.T("Đã ghi nhận điều chỉnh kiểm kê."));
    }

    /// <summary>Lập đề nghị mua nháp cho các mặt hàng cần đặt (số lượng đề xuất, giá tham khảo)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateRequest(List<int>? ids)
    {
        if (ids == null || ids.Count == 0) { TempData["Error"] = I18n.T("Chọn ít nhất một mặt hàng."); return RedirectToAction(nameof(Index)); }
        var rows = (await Stock.LoadAsync(Db, DateTime.Today)).Where(r => ids.Contains(r.Item.Id) && r.Suggested > 0).ToList();
        if (rows.Count == 0) { TempData["Error"] = I18n.T("Các mặt hàng đã chọn không cần đặt thêm."); return RedirectToAction(nameof(Index)); }
        var pr = new PurchaseRequest
        {
            Number = await DocNumbers.NextAsync(Db.PurchaseRequests.Select(p => p.Number), "PR"), Title = $"Bổ sung tồn kho {DateTime.Today:dd/MM/yyyy} ({rows.Count} mặt hàng)", RequesterId = Me, Department = User.GetDepartment(),
            Status = PrStatus.Draft, RequestDate = DateTime.Today, NeededDate = DateTime.Today.AddDays(Math.Max(7, rows.Max(r => r.Policy.LeadTimeDays))), CreatedAt = DateTime.Now,
            Purpose = "Đặt bổ sung theo điểm đặt hàng lại: " + TrimTo(string.Join("; ", rows.Select(r => $"{r.Item.Name} (tồn {r.OnHand.ToQty()}, đang về {r.OnOrder.ToQty()}, điểm đặt {r.Policy.ReorderPoint.ToQty()})")), 1000)
        };
        var s = 1;
        foreach (var r in rows) pr.Lines.Add(new PurchaseRequestLine { ItemId = r.Item.Id, Description = r.Item.Name, Unit = r.Item.Unit, Quantity = r.Suggested, EstimatedPrice = r.Item.ReferencePrice, SortOrder = s++ });
        pr.Recalculate(); Db.PurchaseRequests.Add(pr); await Db.SaveChangesAsync();
        Log(DocType.PR, pr.Id, "Lập đề nghị bổ sung tồn kho", $"{rows.Count} mặt hàng dưới điểm đặt hàng lại"); await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã tạo {0} (nháp). Kiểm tra và gửi duyệt.", pr.Number);
        return RedirectToAction("Details", "PurchaseRequests", new { id = pr.Id });
    }

    /// <summary>Lưu điểm đặt hàng lại riêng từng kho của một mặt hàng; điểm = 0 là bỏ mức riêng</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveLevels(int itemId, List<WarehouseLevelInput>? levels)
    {
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Item), new { id = itemId }); }
        if (!await Db.ItemStockPolicies.AnyAsync(p => p.ItemId == itemId && p.IsActive)) return Back(I18n.T("Mặt hàng chưa được theo dõi tồn kho."));
        var input = (levels ?? new()).GroupBy(l => l.WarehouseId).Select(g => g.First()).ToList();
        if (input.Any(l => l.ReorderPoint < 0 || l.TargetQty < 0)) return Back(I18n.T("Các số lượng không được âm."));
        if (input.Any(l => l.ReorderPoint > 0 && l.TargetQty > 0 && l.TargetQty <= l.ReorderPoint)) return Back(I18n.T("Mức bù tới phải lớn hơn điểm đặt hàng lại của kho."));
        var ids = input.Select(l => l.WarehouseId).ToList();
        if (await Db.Warehouses.CountAsync(w => ids.Contains(w.Id)) != ids.Count) return NotFound();
        var existing = await Db.WarehouseStockLevels.Where(l => l.ItemId == itemId && ids.Contains(l.WarehouseId)).ToListAsync();
        var companies = await Db.Warehouses.Where(w => ids.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.CompanyId);
        foreach (var l in input)
        {
            var row = existing.FirstOrDefault(x => x.WarehouseId == l.WarehouseId);
            if (l.ReorderPoint is null or 0) { if (row != null) Db.WarehouseStockLevels.Remove(row); continue; }
            if (row == null) { row = new WarehouseStockLevel { ItemId = itemId, WarehouseId = l.WarehouseId, CompanyId = companies[l.WarehouseId] }; Db.WarehouseStockLevels.Add(row); }
            row.ReorderPoint = l.ReorderPoint.Value; row.TargetQty = l.TargetQty > 0 ? l.TargetQty : null;
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu điểm đặt hàng lại theo kho.");
        return Back();
    }

    /// <summary>Các kho đang thiếu hàng theo mức riêng: gợi ý chuyển từ kho dư, phần còn lại đề xuất mua</summary>
    public async Task<IActionResult> Shortages()
    {
        var rows = await WarehouseReorders.LoadAsync(Db);
        var ids = rows.Select(r => r.ItemId).Distinct().ToList();
        ViewBag.Items = await Db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        ViewBag.Warehouses = await Db.Warehouses.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Name);
        ViewData["Title"] = "Kho thiếu hàng";
        return View(rows);
    }

    /// <summary>Lập đề nghị mua nháp cho phần thiếu không chuyển được từ kho khác</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateShortageRequest(List<int>? ids)
    {
        IActionResult Back(string err) { TempData["Error"] = err; return RedirectToAction(nameof(Shortages)); }
        if (ids == null || ids.Count == 0) return Back(I18n.T("Chọn ít nhất một mặt hàng."));
        var rows = (await WarehouseReorders.LoadAsync(Db)).Where(r => ids.Contains(r.ItemId) && r.Buy > 0).GroupBy(r => r.ItemId).ToList();
        if (rows.Count == 0) return Back(I18n.T("Các mặt hàng đã chọn không cần đặt thêm."));
        var want = rows.Select(g => g.Key).ToList();
        var items = await Db.Items.AsNoTracking().Where(i => want.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var whs = await Db.Warehouses.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Name);
        var lead = await Db.ItemStockPolicies.Where(p => want.Contains(p.ItemId)).MaxAsync(p => (int?)p.LeadTimeDays) ?? 7;
        var pr = new PurchaseRequest
        {
            Number = await DocNumbers.NextAsync(Db.PurchaseRequests.Select(p => p.Number), "PR"), Title = $"Bổ sung tồn kho theo kho {DateTime.Today:dd/MM/yyyy} ({rows.Count} mặt hàng)", RequesterId = Me, Department = User.GetDepartment(),
            Status = PrStatus.Draft, RequestDate = DateTime.Today, NeededDate = DateTime.Today.AddDays(Math.Max(7, lead)), CreatedAt = DateTime.Now,
            Purpose = "Bổ sung theo điểm đặt hàng lại của từng kho: " + TrimTo(string.Join("; ", rows.SelectMany(g => g.Select(r => $"{items[r.ItemId].Name} – {whs.GetValueOrDefault(r.WarehouseId)} (tồn {r.OnHand.ToQty()}, điểm đặt {r.Point.ToQty()})"))), 1000)
        };
        var s = 1;
        foreach (var g in rows) { var i = items[g.Key]; pr.Lines.Add(new PurchaseRequestLine { ItemId = i.Id, Description = i.Name, Unit = i.Unit, Quantity = g.Sum(r => r.Buy), EstimatedPrice = i.ReferencePrice, SortOrder = s++ }); }
        pr.Recalculate(); Db.PurchaseRequests.Add(pr); await Db.SaveChangesAsync();
        Log(DocType.PR, pr.Id, "Lập đề nghị bổ sung tồn kho", $"{rows.Count} mặt hàng thiếu theo từng kho"); await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã tạo {0} (nháp). Kiểm tra và gửi duyệt.", pr.Number);
        return RedirectToAction("Details", "PurchaseRequests", new { id = pr.Id });
    }

    // ------------------------------------------------------------------ khóa sổ kho
    public async Task<IActionResult> Periods()
    {
        var list = await Db.InventoryCloses.AsNoTracking().Include(c => c.ClosedBy).Include(c => c.ReopenedBy).OrderByDescending(c => c.PeriodEnd).ThenByDescending(c => c.Id).Take(60).ToListAsync();
        ViewBag.Locked = InventoryLock.Active(list).GetValueOrDefault(Work) is var d && d != default ? d : (DateTime?)null;
        ViewBag.Suggest = InventoryLock.MonthEnd(DateTime.Today.AddMonths(-1));
        ViewData["Title"] = "Khóa sổ kho";
        return View(list.Where(c => c.CompanyId == Work).ToList());
    }

    public async Task<IActionResult> Period(int id)
    {
        var c = await Db.InventoryCloses.AsNoTracking().Include(x => x.ClosedBy).Include(x => x.ReopenedBy).Include(x => x.Lines).ThenInclude(l => l.Item).AsSplitQuery().Where(x => x.Id == id).OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (c == null) return NotFound();
        ViewData["Title"] = I18n.T("Khóa sổ kho đến {0}", c.PeriodEnd.ToString("dd/MM/yyyy"));
        return View(c);
    }

    /// <summary>Khóa sổ đến hết tháng: chốt số lượng, đơn giá bình quân, giá trị từng mặt hàng tại ngày cuối tháng</summary>
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director + "," + AppRoles.Accountant)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ClosePeriod(DateTime periodEnd, string? note)
    {
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Periods)); }
        var locked = InventoryLock.Active(await Db.InventoryCloses.AsNoTracking().Where(c => c.CompanyId == Work && c.ReopenedAt == null).ToListAsync()).GetValueOrDefault(Work);
        if (InventoryLock.CloseProblem(periodEnd, DateTime.Today, locked == default ? null : locked) is string problem) return Back(problem);
        var val = await StockValuation.LoadAsync(Db, periodEnd);
        var close = new InventoryClose { CompanyId = Work, PeriodEnd = periodEnd.Date, ClosedById = Me, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(300, note.Trim().Length)] };
        foreach (var (key, v) in val.Items.Where(k => k.Key.Company == Work && (k.Value.Qty != 0 || k.Value.Value != 0)))
            close.Lines.Add(new InventoryCloseLine { ItemId = key.Item, Qty = v.Qty, AvgCost = v.AvgCost, Value = v.Value });
        close.TotalValue = close.Lines.Sum(l => l.Value);
        Db.InventoryCloses.Add(close);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã khóa sổ kho đến hết ngày {0}. Giá trị tồn: {1} đ.", close.PeriodEnd.ToString("dd/MM/yyyy"), close.TotalValue.ToMoney());
        return RedirectToAction(nameof(Period), new { id = close.Id });
    }

    /// <summary>Mở lại kỳ khóa gần nhất (để sửa chứng từ); số liệu đã chốt vẫn lưu để đối chiếu</summary>
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReopenPeriod(int id, string? reason)
    {
        var c = await Db.InventoryCloses.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Periods)); }
        if (c.ReopenedAt != null) return Back(I18n.T("Kỳ này đã được mở lại."));
        if (await Db.InventoryCloses.AnyAsync(x => x.CompanyId == c.CompanyId && x.ReopenedAt == null && x.PeriodEnd > c.PeriodEnd)) return Back(I18n.T("Mở lại kỳ gần nhất trước."));
        if (string.IsNullOrWhiteSpace(reason)) return Back(I18n.T("Nhập lý do mở lại."));
        c.ReopenedAt = DateTime.Now; c.ReopenedById = Me; c.ReopenReason = reason.Trim()[..Math.Min(300, reason.Trim().Length)];
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã mở lại kỳ đến {0}.", c.PeriodEnd.ToString("dd/MM/yyyy"));
        return Back();
    }

    private static string TrimTo(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    // ------------------------------------------------------------------ dự báo nhu cầu
    /// <summary>Lô còn trong kho có hạn dùng (ước tính hết hạn trước xuất trước), lọc theo số ngày tới hạn</summary>
    public async Task<IActionResult> Expiry(int days = 60)
    {
        days = Math.Clamp(days, 0, 3650);
        var lots = (await LotStock.LoadAsync(Db)).Where(l => l.Expiry <= DateTime.Today.AddDays(days)).ToList();
        var ids = lots.Select(l => l.ItemId).Distinct().ToList();
        ViewBag.Items = await Db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        ViewBag.Warehouses = await Db.Warehouses.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Name);
        ViewBag.Days = days; ViewData["Title"] = "Hàng sắp hết hạn dùng";
        return View(lots);
    }

    public async Task<IActionResult> Forecast(int? itemId)
    {
        var today = DateTime.Today; var since = new DateTime(today.Year, today.Month, 1).AddMonths(-12);
        var policies = await Db.ItemStockPolicies.AsNoTracking().ToDictionaryAsync(p => p.ItemId);
        var issues = (await Db.StockMovements.AsNoTracking().Where(m => m.Type == StockMovementType.Issue && m.Date >= since).Select(m => new { m.ItemId, m.Date, m.Quantity }).ToListAsync()).GroupBy(m => m.ItemId).ToDictionary(g => g.Key, g => g.Select(m => (m.Date, m.Quantity)).ToList());
        var po = (await Db.PurchaseOrderLines.AsNoTracking().Where(l => l.ItemId != null && l.PurchaseOrder!.OrderDate >= since && l.PurchaseOrder.Status >= PoStatus.Approved && l.PurchaseOrder.Status != PoStatus.Cancelled && (itemId == null || l.ItemId == itemId))
                .Select(l => new { Item = l.ItemId!.Value, l.PurchaseOrder!.OrderDate, l.Quantity }).ToListAsync()).GroupBy(l => l.Item).ToDictionary(g => g.Key, g => g.Select(l => (l.OrderDate, l.Quantity)).ToList());
        var ids = po.Keys.Union(issues.Keys).ToList();
        var items = await Db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var rows = new List<ForecastRow>(); var skipped = 0;
        foreach (var id in ids)
        {
            if (!items.TryGetValue(id, out var item)) continue;
            // nguồn ưu tiên: xuất kho thực tế (nếu đủ dữ liệu), nếu không dùng số lượng đã đặt hàng theo tháng
            var src = "Xuất kho"; var series = issues.TryGetValue(id, out var iss) ? DemandForecast.MonthlySeries(iss, today) : Array.Empty<decimal>();
            if (series.Count(v => v > 0) < DemandForecast.MinPoints) { src = "Đơn mua hàng"; series = po.TryGetValue(id, out var pl) ? DemandForecast.MonthlySeries(pl, today) : Array.Empty<decimal>(); }
            // bỏ các tháng đầu chưa có dữ liệu để không kéo dự báo xuống
            var first = Array.FindIndex(series, v => v > 0); if (first < 0) { skipped++; continue; }
            var trimmed = series.Skip(first).ToArray();
            var res = DemandForecast.Run(trimmed); if (res == null) { skipped++; continue; }
            policies.TryGetValue(id, out var pol);
            var (rop, safe) = DemandForecast.SuggestPolicy(res, pol?.LeadTimeDays ?? 14);
            rows.Add(new ForecastRow(item, trimmed, res, src, pol, rop, safe));
        }
        ViewBag.Skipped = skipped; ViewBag.Month0 = new DateTime(today.Year, today.Month, 1);
        ViewData["Title"] = "Dự báo nhu cầu";
        return View(rows.OrderByDescending(r => r.Result.Forecast.Sum()).Take(150).ToList());
    }

    /// <summary>Áp dụng điểm đặt hàng lại và tồn an toàn đề xuất từ dự báo vào chính sách (chỉ với mặt hàng đã theo dõi tồn kho)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplySuggestion(int itemId, decimal reorderPoint, decimal safetyStock)
    {
        var p = await Db.ItemStockPolicies.FirstOrDefaultAsync(x => x.ItemId == itemId);
        if (p == null) { TempData["Error"] = I18n.T("Mặt hàng chưa được theo dõi tồn kho – thiết lập chính sách trước."); return RedirectToAction(nameof(Forecast)); }
        if (reorderPoint < 0 || safetyStock < 0 || safetyStock > reorderPoint) { TempData["Error"] = I18n.T("Giá trị đề xuất không hợp lệ."); return RedirectToAction(nameof(Forecast)); }
        p.ReorderPoint = reorderPoint; p.SafetyStock = safetyStock; p.UpdatedAt = DateTime.Now; await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã cập nhật điểm đặt hàng lại và tồn an toàn."); return RedirectToAction(nameof(Forecast));
    }
}
