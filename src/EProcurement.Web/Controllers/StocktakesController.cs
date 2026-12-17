using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class CountInput { public int LineId { get; set; } public decimal? Counted { get; set; } public string? Note { get; set; } }

/// <summary>
/// Kiểm kê kho: chụp tồn hệ thống → đếm (nhập tay hoặc quét mã vạch) → chênh lệch được Giám đốc duyệt → ghi thành điều chỉnh kiểm kê của kho.
/// Khi đếm không hiện số tồn hệ thống (kiểm mù) để số đếm không bị ảnh hưởng.
/// </summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class StocktakesController : ProcControllerBase
{
    public StocktakesController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }
    private int Work => HttpContext.RequestServices.GetRequiredService<ICurrentEntity>().WorkId;
    private static bool Open(Stocktake s) => s.Status is StocktakeStatus.Counting or StocktakeStatus.PendingApproval;

    public async Task<IActionResult> Index(StocktakeStatus? status)
    {
        var q = Db.Stocktakes.AsNoTracking().Include(s => s.Warehouse).Include(s => s.CreatedBy).Include(s => s.Lines).AsQueryable();
        if (status.HasValue) q = q.Where(s => s.Status == status);
        ViewBag.Status = status; ViewData["Title"] = "Kiểm kê kho";
        return View(await q.OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id).PageAsync(this));
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int? warehouseId)
    {
        await WarehouseStock.EnsureDefaultAsync(Db, Work);
        ViewBag.Warehouses = await Db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).ToListAsync();
        ViewBag.WarehouseId = warehouseId;
        return View();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int warehouseId, DateTime? date, string? note, bool includeZero = false)
    {
        IActionResult Fail(string m) { TempData["Error"] = m; return RedirectToAction(nameof(Create), new { warehouseId }); }
        var w = await Db.Warehouses.FirstOrDefaultAsync(x => x.Id == warehouseId && x.IsActive);
        if (w == null) return Fail(I18n.T("Chọn kho đang dùng."));
        var d = (date ?? DateTime.Today).Date;
        if (d > DateTime.Today) return Fail(I18n.T("Ngày không được ở tương lai."));
        if (await Db.Stocktakes.AnyAsync(s => s.WarehouseId == warehouseId && (s.Status == StocktakeStatus.Counting || s.Status == StocktakeStatus.PendingApproval)))
            return Fail(I18n.T("Kho này đang có đợt kiểm kê chưa xong."));
        var stock = await WarehouseStock.LoadAsync(Db);
        var pols = await Db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive).Select(p => p.ItemId).ToListAsync();
        var ids = includeZero ? pols : pols.Where(i => stock.GetValueOrDefault((i, warehouseId)) != 0).ToList();
        if (ids.Count == 0) return Fail(I18n.T("Kho chưa có mặt hàng nào để kiểm kê. Tích \"Gồm cả hàng tồn bằng 0\" nếu muốn nhập hàng mới tìm thấy."));
        var s2 = new Stocktake { Number = await DocNumbers.NextAsync(Db.Stocktakes.Select(x => x.Number), "KK"), WarehouseId = warehouseId, Date = d, Note = Clip(note, 300), CreatedById = Me };
        var lots = (await LotStock.LoadAsync(Db, ids)).Where(l => l.WarehouseId == warehouseId).ToList();
        foreach (var id in ids) foreach (var line in LotLines(id, stock.GetValueOrDefault((id, warehouseId)), lots)) s2.Lines.Add(line);
        Db.Stocktakes.Add(s2);
        await Db.SaveChangesAsync();
        Log(DocType.Stocktake, s2.Id, "Mở đợt kiểm kê", $"{w.Name}: {ids.Count} mặt hàng");
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Count), new { id = s2.Id });
    }

    /// <summary>Dòng đếm của một mặt hàng: mỗi lô còn trong kho một dòng; phần không ghi lô (hoặc cả mặt hàng nếu không có lô) một dòng</summary>
    public static List<StocktakeLine> LotLines(int itemId, decimal onHand, IEnumerable<LotLeft> lots)
    {
        var mine = lots.Where(l => l.ItemId == itemId).GroupBy(l => l.Key).Select(g => new StocktakeLine { ItemId = itemId, LotNo = g.First().LotNo, LotExpiry = g.First().Expiry, SystemQty = g.Sum(l => l.Qty) }).ToList();
        var rest = onHand - mine.Sum(l => l.SystemQty);
        if (mine.Count == 0 || rest != 0) mine.Add(new StocktakeLine { ItemId = itemId, SystemQty = rest });
        return mine.OrderBy(l => l.LotNo == null && l.LotExpiry == null).ThenBy(l => l.LotExpiry ?? DateTime.MaxValue).ToList();
    }

    private static string? Clip(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? s.Trim()[..max] : s.Trim();

    private Task<Stocktake?> LoadAsync(int id, bool track = false)
    {
        var q = Db.Stocktakes.Include(s => s.Warehouse).Include(s => s.CreatedBy).Include(s => s.DecidedBy).Include(s => s.Lines).ThenInclude(l => l.Item).AsSplitQuery();
        return track ? q.FirstOrDefaultAsync(s => s.Id == id) : q.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
    }

    public async Task<IActionResult> Details(int id)
    {
        var s = await LoadAsync(id);
        if (s == null) return NotFound();
        ViewBag.History = await HistoryAsync(DocType.Stocktake, id);
        ViewData["RowVersion"] = Concurrency.Token(s);
        return View(s);
    }

    /// <summary>Màn hình đếm: ô nhập số đếm từng dòng và ô quét mã vạch (máy quét gõ mã + Enter, mỗi lần quét cộng 1)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Count(int id)
    {
        var s = await LoadAsync(id);
        if (s == null) return NotFound();
        if (s.Status != StocktakeStatus.Counting) { TempData["Error"] = I18n.T("Đợt kiểm kê không còn ở bước đếm."); return RedirectToAction(nameof(Details), new { id }); }
        var inList = s.Lines.Select(l => l.ItemId).ToList();
        ViewBag.Addable = await Db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive && !inList.Contains(p.ItemId)).Select(p => new { p.Item!.Id, p.Item.Code, p.Item.Name }).OrderBy(i => i.Code).ToListAsync();
        ViewData["RowVersion"] = Concurrency.Token(s);
        return View(s);
    }

    /// <summary>Lưu số đã đếm; <paramref name="submit"/> = lưu rồi gửi duyệt</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Count(int id, List<CountInput> counts, bool submit = false)
    {
        var s = await LoadAsync(id, track: true);
        if (s == null) return NotFound();
        if (s.Status != StocktakeStatus.Counting) { TempData["Error"] = I18n.T("Đợt kiểm kê không còn ở bước đếm."); return RedirectToAction(nameof(Details), new { id }); }
        foreach (var c in counts ?? new())
        {
            var l = s.Lines.FirstOrDefault(x => x.Id == c.LineId);
            if (l == null) continue;
            if (c.Counted is < 0 || (c.Counted.HasValue && Math.Round(c.Counted.Value, 2) != c.Counted.Value)) { TempData["Error"] = I18n.T("\"{0}\": số đếm phải từ 0, tối đa hai chữ số thập phân.", l.Item?.Name); return RedirectToAction(nameof(Count), new { id }); }
            l.CountedQty = c.Counted; l.Note = Clip(c.Note, 300);
        }
        if (!submit) { await Db.SaveChangesAsync(); TempData["Success"] = I18n.T("Đã lưu số đếm."); return RedirectToAction(nameof(Count), new { id }); }

        var counted = s.Lines.Count(l => l.CountedQty.HasValue);
        if (counted == 0) { TempData["Error"] = I18n.T("Chưa đếm mặt hàng nào."); return RedirectToAction(nameof(Count), new { id }); }
        var diffs = WarehouseStock.Variances(s.Lines);
        s.SubmittedAt = DateTime.Now;
        if (diffs.Count == 0)
        {
            s.Status = StocktakeStatus.Approved; s.DecidedAt = DateTime.Now; s.DecidedById = Me; s.DecisionNote = "Không có chênh lệch";
            Log(DocType.Stocktake, id, "Hoàn tất kiểm kê – không chênh lệch", $"{counted}/{s.Lines.Count} mặt hàng đã đếm");
            TempData["Success"] = I18n.T("Đã hoàn tất {0}: số đếm khớp tồn hệ thống, không cần điều chỉnh.", s.Number);
        }
        else
        {
            s.Status = StocktakeStatus.PendingApproval;
            Log(DocType.Stocktake, id, "Trình Giám đốc duyệt chênh lệch kiểm kê", $"{diffs.Count} mặt hàng lệch / {counted} đã đếm");
            TempData["Success"] = I18n.T("Đã gửi {0} cho Giám đốc duyệt: {1} mặt hàng chênh lệch.", s.Number, diffs.Count);
        }
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Thêm mặt hàng đang theo dõi nhưng chưa có trong danh sách (tìm thấy hàng ngoài sổ)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddLine(int id, int itemId, string? lotNo = null, DateTime? lotExpiry = null)
    {
        var s = await LoadAsync(id, track: true);
        if (s == null) return NotFound();
        if (s.Status != StocktakeStatus.Counting) return BadRequest();
        lotNo = string.IsNullOrWhiteSpace(lotNo) ? null : lotNo.Trim()[..Math.Min(50, lotNo.Trim().Length)]; lotExpiry = lotExpiry?.Date;
        if (lotNo != null || lotExpiry != null)
        {
            // lô quét được (mã GS1) chưa có dòng: thêm dòng của lô đó, tồn hệ thống theo sổ lô của kho
            var key = LotStock.KeyOf(lotNo, lotExpiry);
            if (s.Lines.Any(l => l.ItemId == itemId && LotStock.KeyOf(l.LotNo, l.LotExpiry) == key)) return RedirectToAction(nameof(Count), new { id });
            if (!await Db.ItemStockPolicies.AnyAsync(p => p.ItemId == itemId && p.IsActive)) { TempData["Error"] = I18n.T("Mặt hàng chưa được theo dõi tồn kho."); return RedirectToAction(nameof(Count), new { id }); }
            var have = (await LotStock.LoadAsync(Db, new[] { itemId })).Where(l => l.WarehouseId == s.WarehouseId && l.Key == key).Sum(l => l.Qty);
            s.Lines.Add(new StocktakeLine { ItemId = itemId, LotNo = lotNo, LotExpiry = lotExpiry, SystemQty = have });
            await Db.SaveChangesAsync();
            return RedirectToAction(nameof(Count), new { id });
        }
        if (s.Lines.Any(l => l.ItemId == itemId && l.LotNo == null && l.LotExpiry == null)) return RedirectToAction(nameof(Count), new { id });
        if (!await Db.ItemStockPolicies.AnyAsync(p => p.ItemId == itemId && p.IsActive)) { TempData["Error"] = I18n.T("Mặt hàng chưa được theo dõi tồn kho."); return RedirectToAction(nameof(Count), new { id }); }
        // hàng tìm thấy ngoài sổ: dòng không ghi lô, tồn hệ thống = phần không thuộc lô nào đang đếm
        var counted = s.Lines.Where(l => l.ItemId == itemId).Sum(l => l.SystemQty);
        s.Lines.Add(new StocktakeLine { ItemId = itemId, SystemQty = await WarehouseStock.OnHandAsync(Db, itemId, s.WarehouseId) - counted });
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Count), new { id });
    }

    /// <summary>Giám đốc duyệt: ghi điều chỉnh kiểm kê theo chênh lệch (số đếm − tồn lúc chụp) vào kho; hoặc trả lại để đếm lại</summary>
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.Stocktake)]
    public async Task<IActionResult> Decide(int id, bool approve, string? comment)
    {
        var s = await LoadAsync(id, track: true);
        if (s == null) return NotFound();
        if (s.Status != StocktakeStatus.PendingApproval) return BadRequest();
        IActionResult Back() => RedirectToAction(nameof(Details), new { id });
        if (!approve)
        {
            if (string.IsNullOrWhiteSpace(comment)) { TempData["Error"] = I18n.T("Nhập lý do trả lại."); return Back(); }
            s.Status = StocktakeStatus.Counting; s.SubmittedAt = null;
            Log(DocType.Stocktake, id, "Giám đốc trả lại để đếm lại", comment.Trim());
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã trả {0} về bước đếm.", s.Number);
            return Back();
        }
        // điều chỉnh không được làm tồn kho âm (có thể đã xuất hàng sau khi chụp số liệu)
        var stock = await WarehouseStock.LoadAsync(Db, s.Lines.Select(l => l.ItemId).ToList());
        var bad = WarehouseStock.WouldGoNegative(s.Lines, item => stock.GetValueOrDefault((item, s.WarehouseId)));
        if (bad.Count > 0) { TempData["Error"] = I18n.T("Điều chỉnh làm tồn âm: {0}. Trả lại để đếm lại.", string.Join(", ", bad.Select(l => l.Item?.Name))); return Back(); }
        foreach (var (line, diff) in WarehouseStock.Variances(s.Lines))
            Db.StockMovements.Add(new StockMovement { ItemId = line.ItemId, Type = StockMovementType.Adjust, Quantity = diff, LotNo = line.LotNo, LotExpiry = line.LotExpiry, WarehouseId = s.WarehouseId, StocktakeId = s.Id, Date = DateTime.Today,
                Note = $"Kiểm kê {s.Number}" + (string.IsNullOrEmpty(line.Note) ? "" : ": " + line.Note), UserId = Me });
        s.Status = StocktakeStatus.Approved; s.DecidedById = Me; s.DecidedAt = DateTime.Now; s.DecisionNote = Clip(comment, 500);
        Log(DocType.Stocktake, id, "Giám đốc duyệt kiểm kê", $"{WarehouseStock.Variances(s.Lines).Count} điều chỉnh đã ghi vào kho {s.Warehouse?.Name}" + (string.IsNullOrWhiteSpace(comment) ? "" : ". " + comment.Trim()));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã duyệt {0} và ghi các điều chỉnh vào kho.", s.Number);
        return Back();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var s = await LoadAsync(id, track: true);
        if (s == null) return NotFound();
        if (!Open(s)) return BadRequest();
        s.Status = StocktakeStatus.Cancelled; s.DecisionNote = Clip(reason, 500);
        Log(DocType.Stocktake, id, "Hủy đợt kiểm kê", reason);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã hủy {0}.", s.Number);
        return RedirectToAction(nameof(Details), new { id });
    }
}
