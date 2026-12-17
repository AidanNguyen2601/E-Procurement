using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class TransferLineInput { public int ItemId { get; set; } public decimal Quantity { get; set; } }
public class TransferForm
{
    public int FromWarehouseId { get; set; }
    public int ToWarehouseId { get; set; }
    public DateTime Date { get; set; } = DateTime.Today;
    public string? Note { get; set; }
    public List<TransferLineInput> Lines { get; set; } = new();
}

/// <summary>Danh mục kho, tồn theo kho và chuyển hàng giữa các kho</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class WarehousesController : ProcControllerBase
{
    public WarehousesController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }
    private int Work => HttpContext.RequestServices.GetRequiredService<ICurrentEntity>().WorkId;

    public async Task<IActionResult> Index()
    {
        await WarehouseStock.EnsureDefaultAsync(Db, Work);
        var list = await Db.Warehouses.AsNoTracking().OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).ToListAsync();
        var stock = await WarehouseStock.LoadAsync(Db);
        ViewBag.Items = stock.Where(s => s.Value != 0).GroupBy(s => s.Key.Warehouse).ToDictionary(g => g.Key, g => g.Count());
        ViewData["Title"] = "Kho";
        return View(list);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public IActionResult Create() => View("Form", new Warehouse());

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Warehouse m)
    {
        await WarehouseStock.EnsureDefaultAsync(Db, Work);
        await ValidateAsync(m, 0);
        if (!ModelState.IsValid) return View("Form", m);
        Db.Warehouses.Add(new Warehouse { Code = m.Code.Trim().ToUpperInvariant(), Name = m.Name.Trim(), Address = string.IsNullOrWhiteSpace(m.Address) ? null : m.Address.Trim() });
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã thêm kho {0}.", m.Name.Trim());
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id) => await Db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id) is { } w ? View("Form", w) : NotFound();

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, Warehouse m)
    {
        var w = await Db.Warehouses.FirstOrDefaultAsync(x => x.Id == id);
        if (w == null) return NotFound();
        m.Id = id; m.IsDefault = w.IsDefault; m.IsActive = w.IsActive;
        await ValidateAsync(m, id);
        if (!ModelState.IsValid) return View("Form", m);
        w.Code = m.Code.Trim().ToUpperInvariant(); w.Name = m.Name.Trim(); w.Address = string.IsNullOrWhiteSpace(m.Address) ? null : m.Address.Trim();
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu kho {0}.", w.Name);
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateAsync(Warehouse m, int id)
    {
        var code = (m.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length > 0 && await Db.Warehouses.AnyAsync(x => x.Code == code && x.Id != id)) ModelState.AddModelError(nameof(m.Code), I18n.T("Mã kho đã có."));
        if (code.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '_'))) ModelState.AddModelError(nameof(m.Code), I18n.T("Mã kho chỉ gồm chữ, số, dấu - và _."));
    }

    /// <summary>Đổi kho mặc định (nhận hàng và xuất kho không chọn kho sẽ vào kho này; tồn đầu kỳ chuyển theo)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDefault(int id)
    {
        var w = await Db.Warehouses.FirstOrDefaultAsync(x => x.Id == id);
        if (w == null) return NotFound();
        if (!w.IsActive) { TempData["Error"] = I18n.T("Kho đang ngừng dùng không đặt làm mặc định được."); return RedirectToAction(nameof(Index)); }
        if (!w.IsDefault)
        {
            // Dòng chưa ghi kho đang thuộc kho mặc định cũ: ghi cố định vào kho cũ trước khi đổi, để số tồn các kho không bị xê dịch
            var old = await Db.Warehouses.FirstAsync(x => x.IsDefault);
            foreach (var m in await Db.StockMovements.Where(m => m.WarehouseId == null).ToListAsync()) m.WarehouseId = old.Id;
            foreach (var g in await Db.GoodsReceipts.Where(g => g.WarehouseId == null).ToListAsync()) g.WarehouseId = old.Id;
            foreach (var p in await Db.ItemStockPolicies.Where(p => p.OpeningWarehouseId == null).ToListAsync()) p.OpeningWarehouseId = old.Id;
            old.IsDefault = false; await Db.SaveChangesAsync();
            w.IsDefault = true; await Db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var w = await Db.Warehouses.FirstOrDefaultAsync(x => x.Id == id);
        if (w == null) return NotFound();
        if (w.IsDefault) TempData["Error"] = I18n.T("Kho mặc định không ngừng dùng được. Đặt kho khác làm mặc định trước.");
        else if (w.IsActive && (await WarehouseStock.LoadAsync(Db)).Any(s => s.Key.Warehouse == w.Id && s.Value != 0)) TempData["Error"] = I18n.T("Kho còn hàng. Chuyển hết hàng sang kho khác rồi mới ngừng dùng.");
        else if (w.IsActive && await Db.Stocktakes.AnyAsync(s => s.WarehouseId == w.Id && (s.Status == StocktakeStatus.Counting || s.Status == StocktakeStatus.PendingApproval))) TempData["Error"] = I18n.T("Kho đang có đợt kiểm kê chưa xong.");
        else { w.IsActive = !w.IsActive; await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Tồn từng mặt hàng đang theo dõi trong một kho</summary>
    public async Task<IActionResult> Stock(int id, string? keyword)
    {
        var w = await Db.Warehouses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (w == null) return NotFound();
        var stock = await WarehouseStock.LoadAsync(Db);
        var ids = stock.Where(s => s.Key.Warehouse == id && s.Value != 0).Select(s => s.Key.Item).ToList();
        var q = Db.Items.AsNoTracking().Where(i => ids.Contains(i.Id));
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(i => i.Name.Contains(keyword) || i.Code.Contains(keyword));
        ViewBag.Warehouse = w; ViewBag.Keyword = keyword;
        ViewBag.Qty = stock.Where(s => s.Key.Warehouse == id).ToDictionary(s => s.Key.Item, s => s.Value);
        return View(await q.OrderBy(i => i.Code).ToListAsync());
    }

    // ------------------------------------------------------------------ chuyển kho
    public async Task<IActionResult> Transfers()
    {
        ViewData["Title"] = "Chuyển kho";
        return View(await Db.StockTransfers.AsNoTracking().Include(t => t.FromWarehouse).Include(t => t.ToWarehouse).Include(t => t.CreatedBy).Include(t => t.Lines)
            .OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).Take(200).ToListAsync());
    }

    public async Task<IActionResult> TransferDetails(int id)
    {
        var t = await Db.StockTransfers.AsNoTracking().Include(x => x.FromWarehouse).Include(x => x.ToWarehouse).Include(x => x.CreatedBy).Include(x => x.Lines).ThenInclude(l => l.Item).FirstOrDefaultAsync(x => x.Id == id);
        return t == null ? NotFound() : View(t);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> CreateTransfer(int? from, int? to = null, int? itemId = null, decimal? qty = null)
    {
        await LoadTransferChoicesAsync();
        return View(new TransferForm { FromWarehouseId = from ?? 0, ToWarehouseId = to ?? 0, Lines = { new TransferLineInput { ItemId = itemId ?? 0, Quantity = qty ?? 0 } } });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateTransfer(TransferForm f)
    {
        f.Lines = (f.Lines ?? new()).Where(l => l.ItemId > 0 || l.Quantity != 0).GroupBy(l => l.ItemId).Select(g => new TransferLineInput { ItemId = g.Key, Quantity = g.Sum(x => x.Quantity) }).ToList();
        var whs = await Db.Warehouses.Where(w => w.Id == f.FromWarehouseId || w.Id == f.ToWarehouseId).ToListAsync();
        var from = whs.FirstOrDefault(w => w.Id == f.FromWarehouseId); var to = whs.FirstOrDefault(w => w.Id == f.ToWarehouseId);
        if (from is not { IsActive: true } || to is not { IsActive: true }) ModelState.AddModelError(string.Empty, I18n.T("Chọn kho đi và kho đến đang dùng."));
        else if (from.Id == to.Id) ModelState.AddModelError(string.Empty, I18n.T("Kho đi và kho đến phải khác nhau."));
        if (f.Date.Date > DateTime.Today) ModelState.AddModelError(nameof(f.Date), I18n.T("Ngày không được ở tương lai."));
        if (f.Lines.Count == 0) ModelState.AddModelError(string.Empty, I18n.T("Chọn ít nhất một mặt hàng."));
        if (f.Lines.Any(l => l.Quantity <= 0 || Math.Round(l.Quantity, 2) != l.Quantity)) ModelState.AddModelError(string.Empty, I18n.T("Số lượng phải lớn hơn 0, tối đa hai chữ số thập phân."));
        var policies = await Db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive && f.Lines.Select(l => l.ItemId).Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId);
        foreach (var l in f.Lines.Where(l => !policies.ContainsKey(l.ItemId))) ModelState.AddModelError(string.Empty, I18n.T("Mặt hàng chưa được theo dõi tồn kho."));
        if (ModelState.IsValid)
        {
            var stock = await WarehouseStock.LoadAsync(Db, f.Lines.Select(l => l.ItemId).ToList());
            var names = await Db.Items.AsNoTracking().Where(i => f.Lines.Select(l => l.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Name);
            foreach (var l in f.Lines)
            {
                if (f.Date.Date < policies[l.ItemId].TrackFrom.Date) ModelState.AddModelError(string.Empty, I18n.T("\"{0}\": ngày không được trước ngày bắt đầu theo dõi.", names[l.ItemId]));
                var have = stock.GetValueOrDefault((l.ItemId, from!.Id));
                if (l.Quantity > have) ModelState.AddModelError(string.Empty, I18n.T("\"{0}\": chuyển {1} vượt tồn của kho {2} ({3}).", names[l.ItemId], l.Quantity.ToQty(), from.Name, have.ToQty()));
            }
        }
        if (!ModelState.IsValid) { await LoadTransferChoicesAsync(); if (f.Lines.Count == 0) f.Lines.Add(new TransferLineInput()); return View(f); }

        var t = new StockTransfer { Number = await DocNumbers.NextAsync(Db.StockTransfers.Select(x => x.Number), "CK"), FromWarehouseId = from!.Id, ToWarehouseId = to!.Id, Date = f.Date.Date,
            Note = string.IsNullOrWhiteSpace(f.Note) ? null : f.Note.Trim(), CreatedById = Me };
        foreach (var l in f.Lines) t.Lines.Add(new StockTransferLine { ItemId = l.ItemId, Quantity = l.Quantity });
        Db.StockTransfers.Add(t);
        await Db.SaveChangesAsync();
        var note = $"Chuyển kho {t.Number}: {from.Name} → {to.Name}";
        // hàng có lô thì chuyển kèm lô (hết hạn trước đi trước), để kho đến biết đúng số lô và hạn dùng
        var lots = await LotStock.LoadAsync(Db, f.Lines.Select(l => l.ItemId).ToList());
        foreach (var l in f.Lines)
        foreach (var pick in LotStock.Allocate(l.Quantity, LotStock.Auto, lots.Where(x => x.ItemId == l.ItemId && x.WarehouseId == from.Id), l.Quantity, t.Date, skipExpired: false).Picks)
        {
            Db.StockMovements.Add(new StockMovement { ItemId = l.ItemId, Type = StockMovementType.TransferOut, Quantity = pick.Qty, LotNo = pick.LotNo, LotExpiry = pick.Expiry, WarehouseId = from.Id, TransferId = t.Id, Date = t.Date, Note = note, UserId = Me });
            Db.StockMovements.Add(new StockMovement { ItemId = l.ItemId, Type = StockMovementType.TransferIn, Quantity = pick.Qty, LotNo = pick.LotNo, LotExpiry = pick.Expiry, WarehouseId = to.Id, TransferId = t.Id, Date = t.Date, Note = note, UserId = Me });
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lập {0}: chuyển {1} mặt hàng từ {2} sang {3}.", t.Number, f.Lines.Count, from.Name, to.Name);
        return RedirectToAction(nameof(TransferDetails), new { id = t.Id });
    }

    private async Task LoadTransferChoicesAsync()
    {
        await WarehouseStock.EnsureDefaultAsync(Db, Work);
        ViewBag.Warehouses = await Db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).ToListAsync();
        ViewBag.Items = await Db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive).Select(p => new { p.Item!.Id, p.Item.Code, p.Item.Name, p.Item.Unit }).OrderBy(i => i.Code).ToListAsync();
        ViewBag.Stock = (await WarehouseStock.LoadAsync(Db)).Where(s => s.Value != 0).ToDictionary(s => $"{s.Key.Item}:{s.Key.Warehouse}", s => s.Value);
    }
}
