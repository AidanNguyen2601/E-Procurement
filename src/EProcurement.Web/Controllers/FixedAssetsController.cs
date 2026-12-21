using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public class FixedAssetForm
{
    public int? GoodsReceiptLineId { get; set; }
    public string Name { get; set; } = "";
    public AssetKind Kind { get; set; } = AssetKind.FixedAsset;
    public int? ItemId { get; set; }
    public decimal Cost { get; set; }
    public DateTime AcquiredDate { get; set; } = DateTime.Today;
    public DateTime DepreciationStart { get; set; } = DateTime.Today;
    public int UsefulLifeMonths { get; set; } = 36;
    public string? Department { get; set; }
    public string? Location { get; set; }
    public string? Note { get; set; }
    /// <summary>Số tài sản tạo cùng lúc (ghi tăng từ phiếu nhận: mỗi đơn vị một tài sản)</summary>
    public int Count { get; set; } = 1;
    /// <summary>Số serial, mỗi dòng một số, gán lần lượt cho từng tài sản</summary>
    public string? Serials { get; set; }
}

/// <summary>Sổ tài sản cố định / công cụ dụng cụ: ghi tăng từ phiếu nhận hàng, bàn giao – thu hồi – báo hỏng – thanh lý, khấu hao đường thẳng</summary>
[Authorize(Roles = AppRoles.Finance + "," + AppRoles.Purchasing + "," + AppRoles.Director)]
public class FixedAssetsController : ProcControllerBase
{
    public const string Editors = AppRoles.Finance + "," + AppRoles.Purchasing;
    public const int MaxBatch = 100;
    public FixedAssetsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public async Task<IActionResult> Index(AssetStatus? status, AssetKind? kind, string? department, string? keyword)
    {
        var q = Db.FixedAssets.AsNoTracking().Include(a => a.Holder).AsQueryable();
        if (status.HasValue) q = q.Where(a => a.Status == status); else q = q.Where(a => a.Status != AssetStatus.Disposed);
        if (kind.HasValue) q = q.Where(a => a.Kind == kind);
        if (!string.IsNullOrWhiteSpace(department)) q = q.Where(a => a.Department == department);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(a => a.Code.Contains(keyword) || a.Name.Contains(keyword) || (a.SerialNo != null && a.SerialNo.Contains(keyword)));
        ViewBag.Status = status; ViewBag.Kind = kind; ViewBag.Department = department; ViewBag.Keyword = keyword;
        ViewBag.Departments = await DepartmentsAsync();
        ViewBag.Counts = await Db.FixedAssets.GroupBy(a => a.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        ViewData["Title"] = "Tài sản & công cụ dụng cụ";
        return View(await q.OrderBy(a => a.Code).PageAsync(this));
    }

    private async Task<List<string>> DepartmentsAsync() =>
        (await Db.OrgUnits.AsNoTracking().Where(o => o.IsActive).Select(o => o.Name).ToListAsync()).Concat(await Db.FixedAssets.Where(a => a.Department != null).Select(a => a.Department!).Distinct().ToListAsync())
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();

    private async Task LoadFormAsync()
    {
        ViewBag.Departments = await DepartmentsAsync();
        ViewBag.Users = await Db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.FullName).Select(u => new KeyValuePair<int, string>(u.Id, u.FullName)).ToListAsync();
    }

    /// <summary>Dòng phiếu nhận: còn bao nhiêu đơn vị chưa ghi tăng và nguyên giá một đơn vị (đơn giá nhập + chi phí mua hàng phân bổ)</summary>
    private async Task<(GoodsReceiptLine Line, int Left, decimal UnitCost)?> ReceiptLineAsync(int lineId)
    {
        var l = await Db.GoodsReceiptLines.AsNoTracking().Include(x => x.GoodsReceipt).Include(x => x.PurchaseOrderLine).ThenInclude(p => p!.PurchaseOrder).ThenInclude(o => o!.PurchaseRequest)
            .FirstOrDefaultAsync(x => x.Id == lineId);
        if (l == null) return null;
        var used = await Db.FixedAssets.CountAsync(a => a.GoodsReceiptLineId == lineId);
        var extra = await Db.LandedCostLines.Where(c => c.GoodsReceiptLineId == lineId && c.LandedCost!.CancelledAt == null).SumAsync(c => (decimal?)c.Amount) ?? 0;
        var unit = (l.UnitCost ?? l.PurchaseOrderLine?.UnitPrice ?? 0) + (l.QuantityAccepted > 0 ? extra / l.QuantityAccepted : 0);
        return (l, (int)Math.Floor(l.QuantityAccepted) - used, Math.Round(unit, 0));
    }

    [Authorize(Roles = Editors)]
    public async Task<IActionResult> Create(int? lineId)
    {
        var f = new FixedAssetForm();
        if (lineId.HasValue)
        {
            if (await ReceiptLineAsync(lineId.Value) is not { } r) return NotFound();
            if (r.Left <= 0) { TempData["Error"] = I18n.T("Dòng hàng này đã ghi tăng đủ tài sản."); return RedirectToAction("Details", "GoodsReceipts", new { id = r.Line.GoodsReceiptId }); }
            f = new FixedAssetForm
            {
                GoodsReceiptLineId = lineId, Name = r.Line.PurchaseOrderLine?.Description ?? "", ItemId = r.Line.PurchaseOrderLine?.ItemId, Cost = r.UnitCost,
                AcquiredDate = r.Line.GoodsReceipt!.ReceiptDate, DepreciationStart = r.Line.GoodsReceipt.ReceiptDate, Count = r.Left,
                Kind = r.UnitCost >= 30_000_000 ? AssetKind.FixedAsset : AssetKind.Tool, UsefulLifeMonths = r.UnitCost >= 30_000_000 ? 36 : 12,
                Department = r.Line.PurchaseOrderLine?.PurchaseOrder?.PurchaseRequest?.Department, Serials = r.Line.SerialNumbers
            };
            ViewBag.Left = r.Left; ViewBag.Receipt = r.Line.GoodsReceipt;
        }
        await LoadFormAsync();
        ViewData["Title"] = lineId.HasValue ? "Ghi tăng tài sản từ phiếu nhận" : "Ghi tăng tài sản";
        return View(f);
    }

    [Authorize(Roles = Editors)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(FixedAssetForm f)
    {
        IActionResult Back(string err, params object?[] args) { TempData["Error"] = I18n.T(err, args); return RedirectToAction(nameof(Create), new { lineId = f.GoodsReceiptLineId }); }
        if (string.IsNullOrWhiteSpace(f.Name)) return Back("Nhập tên tài sản.");
        if (f.Cost <= 0) return Back("Nguyên giá phải lớn hơn 0.");
        if (f.UsefulLifeMonths is < 1 or > 600) return Back("Thời gian sử dụng từ 1 đến 600 tháng.");
        if (f.AcquiredDate.Date > DateTime.Today) return Back("Ngày ghi tăng không được ở tương lai.");
        if (f.DepreciationStart.Date < f.AcquiredDate.Date) return Back("Ngày bắt đầu khấu hao không được trước ngày ghi tăng.");
        if (f.Count is < 1 or > MaxBatch) return Back("Số tài sản tạo mỗi lần từ 1 đến {0}.", MaxBatch);
        if (f.GoodsReceiptLineId is int lid)
        {
            if (await ReceiptLineAsync(lid) is not { } r) return NotFound();
            if (f.Count > r.Left) return Back("Dòng hàng chỉ còn {0} đơn vị chưa ghi tăng.", r.Left);
            f.ItemId = r.Line.PurchaseOrderLine?.ItemId;
        }
        else f.ItemId = null;
        var serials = (f.Serials ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var codes = await DocNumbers.NextManyAsync(Db.FixedAssets.Select(a => a.Code), "TS", f.Count);
        var made = new List<FixedAsset>();
        for (var i = 0; i < f.Count; i++)
        {
            var a = new FixedAsset
            {
                Code = codes[i], Name = f.Name.Trim(), Kind = f.Kind, ItemId = f.ItemId, GoodsReceiptLineId = f.GoodsReceiptLineId, SerialNo = i < serials.Count ? Cut(serials[i], 100) : null,
                Cost = Math.Round(f.Cost, 0), AcquiredDate = f.AcquiredDate.Date, DepreciationStart = f.DepreciationStart.Date, UsefulLifeMonths = f.UsefulLifeMonths,
                Department = Blank(f.Department), Location = Blank(f.Location), Note = Blank(f.Note), Status = AssetStatus.InStorage, CreatedById = Me
            };
            a.Events.Add(new FixedAssetEvent { Date = a.AcquiredDate, Kind = AssetEventKind.Acquire, Department = a.Department, Location = a.Location, UserId = Me, Note = f.GoodsReceiptLineId.HasValue ? I18n.T("Ghi tăng từ phiếu nhận hàng") : null });
            made.Add(a); Db.FixedAssets.Add(a);
        }
        await Db.SaveChangesAsync();
        foreach (var a in made) Log(DocType.FixedAsset, a.Id, $"Ghi tăng {a.Kind.GetDisplayName()} {a.Code} – nguyên giá {a.Cost.ToMoney()} đ");
        await Db.SaveChangesAsync();
        TempData["Success"] = made.Count == 1 ? I18n.T("Đã ghi tăng {0}.", made[0].Code) : I18n.T("Đã ghi tăng {0} tài sản ({1} → {2}).", made.Count, made[0].Code, made[^1].Code);
        return made.Count == 1 ? RedirectToAction(nameof(Details), new { id = made[0].Id }) : RedirectToAction(nameof(Index), new { keyword = f.Name.Trim() });
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string Cut(string s, int n) => s.Length > n ? s[..n] : s;

    public async Task<IActionResult> Details(int id)
    {
        var a = await Db.FixedAssets.AsNoTracking().Include(x => x.Holder).Include(x => x.CreatedBy).Include(x => x.Item)
            .Include(x => x.GoodsReceiptLine).ThenInclude(l => l!.GoodsReceipt).FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();
        a.Events = await Db.FixedAssetEvents.AsNoTracking().Include(e => e.Holder).Include(e => e.User).Where(e => e.FixedAssetId == id).OrderBy(e => e.Date).ThenBy(e => e.Id).ToListAsync();
        await LoadFormAsync();
        ViewData["Title"] = I18n.T("Tài sản {0}", a.Code);
        return View(a);
    }

    [Authorize(Roles = Editors)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, string name, int usefulLifeMonths, DateTime depreciationStart, string? note)
    {
        var a = await Db.FixedAssets.FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();
        if (a.Status == AssetStatus.Disposed) return Fail(id, "Tài sản đã thanh lý – không sửa được.");
        if (string.IsNullOrWhiteSpace(name) || usefulLifeMonths is < 1 or > 600) return Fail(id, "Nhập tên và thời gian sử dụng từ 1 đến 600 tháng.");
        if (depreciationStart.Date < a.AcquiredDate.Date) return Fail(id, "Ngày bắt đầu khấu hao không được trước ngày ghi tăng.");
        var changes = new List<string>();
        if (a.UsefulLifeMonths != usefulLifeMonths) changes.Add($"thời gian sử dụng {a.UsefulLifeMonths} → {usefulLifeMonths} tháng");
        if (a.DepreciationStart.Date != depreciationStart.Date) changes.Add($"bắt đầu khấu hao {a.DepreciationStart:dd/MM/yyyy} → {depreciationStart:dd/MM/yyyy}");
        a.Name = name.Trim(); a.UsefulLifeMonths = usefulLifeMonths; a.DepreciationStart = depreciationStart.Date; a.Note = Blank(note);
        await Db.SaveChangesAsync();
        Log(DocType.FixedAsset, a.Id, "Sửa thông tin tài sản", changes.Count == 0 ? null : string.Join("; ", changes));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu.");
        return RedirectToAction(nameof(Details), new { id });
    }

    private IActionResult Fail(int id, string err) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Details), new { id }); }

    /// <summary>Bàn giao / thu hồi / báo hỏng / sửa xong / thanh lý</summary>
    [Authorize(Roles = Editors)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int id, AssetEventKind kind, DateTime? date, int? holderId, string? department, string? location, decimal? disposalValue, string? note)
    {
        var a = await Db.FixedAssets.FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();
        var d = (date ?? DateTime.Today).Date;
        if (d > DateTime.Today) return Fail(id, "Ngày không được ở tương lai.");
        if (d < a.AcquiredDate.Date) return Fail(id, "Ngày không được trước ngày ghi tăng.");
        var err = AssetMoves.Check(a.Status, kind, holderId, department);
        if (err != null) return Fail(id, err);
        if (holderId.HasValue && !await Db.Users.AnyAsync(u => u.Id == holderId && u.IsActive)) return BadRequest();
        var ev = new FixedAssetEvent { FixedAssetId = a.Id, Date = d, Kind = kind, Note = Blank(note), UserId = Me };
        switch (kind)
        {
            case AssetEventKind.Handover:
                a.Status = AssetStatus.InUse; a.HolderId = holderId; a.Department = Blank(department) ?? a.Department; a.Location = Blank(location) ?? a.Location;
                ev.HolderId = a.HolderId; ev.Department = a.Department; ev.Location = a.Location; break;
            case AssetEventKind.Return:
                a.Status = AssetStatus.InStorage; a.HolderId = null; a.Location = Blank(location) ?? a.Location; ev.Location = a.Location; break;
            case AssetEventKind.Broken: a.Status = AssetStatus.Broken; break;
            case AssetEventKind.Repaired: a.Status = a.HolderId.HasValue ? AssetStatus.InUse : AssetStatus.InStorage; break;
            case AssetEventKind.Dispose:
                if (disposalValue is < 0) return Fail(id, "Giá trị thu hồi không được âm.");
                a.Status = AssetStatus.Disposed; a.DisposedDate = d; a.DisposalValue = disposalValue; a.HolderId = null; break;
            default: return BadRequest();
        }
        Db.FixedAssetEvents.Add(ev);
        await Db.SaveChangesAsync();
        Log(DocType.FixedAsset, a.Id, kind.GetDisplayName() + " " + a.Code, ev.Note);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận: {0}.", I18n.T(kind.GetDisplayName()));
        return RedirectToAction(nameof(Details), new { id });
    }
}

/// <summary>Thao tác hợp lệ theo tình trạng tài sản (thuần để kiểm thử)</summary>
public static class AssetMoves
{
    public static string? Check(AssetStatus status, AssetEventKind kind, int? holderId, string? department)
    {
        if (status == AssetStatus.Disposed) return "Tài sản đã thanh lý.";
        return kind switch
        {
            AssetEventKind.Handover when status == AssetStatus.Broken => "Tài sản đang hỏng – ghi nhận sửa xong trước khi bàn giao.",
            AssetEventKind.Handover when holderId == null && string.IsNullOrWhiteSpace(department) => "Chọn người nhận hoặc phòng ban nhận.",
            AssetEventKind.Return when status == AssetStatus.InStorage => "Tài sản đang ở kho.",
            AssetEventKind.Broken when status == AssetStatus.Broken => "Tài sản đã được báo hỏng.",
            AssetEventKind.Repaired when status != AssetStatus.Broken => "Tài sản không ở tình trạng hỏng.",
            AssetEventKind.Acquire => "Thao tác không hợp lệ.",
            _ => null
        };
    }
}
