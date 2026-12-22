using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Tải việc của một người mua</summary>
public record BuyerLoad(AppUser Buyer, int Requests, decimal RequestValue, int OverdueRequests, int Rfqs, int RfqsPastDeadline, int Orders, decimal OrderValue, int LateOrders)
{
    public int Overdue => OverdueRequests + RfqsPastDeadline + LateOrders;
}

/// <summary>Phân công đề nghị đã duyệt cho người mua, tải việc của từng người, chuyển giao việc</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director)]
public class BuyerDeskController : ProcControllerBase
{
    public BuyerDeskController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    public static readonly RfqStatus[] OpenRfq = { RfqStatus.Draft, RfqStatus.Open, RfqStatus.Opened, RfqStatus.PendingApproval };
    public static readonly PoStatus[] OpenPo = { PoStatus.Draft, PoStatus.PendingApproval, PoStatus.Approved, PoStatus.Issued, PoStatus.PartiallyReceived };

    private Task<List<AppUser>> BuyersAsync() => Db.Users.AsNoTracking().Where(u => u.IsActive && (u.Role == AppRoles.Buyer || u.Role == AppRoles.Admin)).OrderBy(u => u.FullName).ToListAsync();

    public async Task<IActionResult> Index()
    {
        var today = DateTime.Today;
        var buyers = await BuyersAsync();
        var prs = await BuyerAssignment.OpenRequests(Db).AsNoTracking().Select(p => new { p.Id, p.AssignedBuyerId, p.EstimatedTotal, p.NeededDate }).ToListAsync();
        var rfqs = await Db.Rfqs.AsNoTracking().Where(r => OpenRfq.Contains(r.Status)).Select(r => new { r.BuyerId, r.Status, r.Deadline }).ToListAsync();
        var pos = await Db.PurchaseOrders.AsNoTracking().Where(p => OpenPo.Contains(p.Status)).Select(p => new { p.BuyerId, p.Total, p.DeliveryDate, p.Status }).ToListAsync();
        ViewBag.Loads = buyers.Select(b => new BuyerLoad(b,
            prs.Count(p => p.AssignedBuyerId == b.Id), prs.Where(p => p.AssignedBuyerId == b.Id).Sum(p => p.EstimatedTotal), prs.Count(p => p.AssignedBuyerId == b.Id && p.NeededDate < today),
            rfqs.Count(r => r.BuyerId == b.Id), rfqs.Count(r => r.BuyerId == b.Id && r.Status == RfqStatus.Open && r.Deadline < today),
            pos.Count(p => p.BuyerId == b.Id), pos.Where(p => p.BuyerId == b.Id).Sum(p => p.Total), pos.Count(p => p.BuyerId == b.Id && p.Status >= PoStatus.Issued && p.DeliveryDate < today))).ToList();
        ViewBag.Unassigned = await BuyerAssignment.OpenRequests(Db).AsNoTracking().Include(p => p.Requester).Where(p => p.AssignedBuyerId == null)
            .OrderBy(p => p.NeededDate).Take(200).ToListAsync();
        ViewBag.Buyers = buyers;
        ViewBag.Categories = await Db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Code).ToListAsync();
        ViewData["Title"] = "Phân công & tải việc mua hàng";
        return View();
    }

    private async Task<bool> IsBuyerAsync(int id) => await Db.Users.AnyAsync(u => u.Id == id && u.IsActive && (u.Role == AppRoles.Buyer || u.Role == AppRoles.Admin));

    private void Notify(int userId, PurchaseRequest pr) => Db.Notifications.Add(new Notification { UserId = userId, Kind = NotificationKind.Action, Title = $"Được giao xử lý đề nghị {pr.Number}",
        Message = pr.Title, Url = $"/PurchaseRequests/Details/{pr.Id}", DocumentType = DocType.PR, DocumentId = pr.Id });

    /// <summary>Giao / đổi người mua phụ trách một đề nghị</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(int prId, int buyerId, string? returnUrl, bool moveDocuments = true)
    {
        var pr = await Db.PurchaseRequests.FirstOrDefaultAsync(p => p.Id == prId);
        if (pr == null) return NotFound();
        IActionResult Back() => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
        if (pr.Status is not (PrStatus.Approved or PrStatus.Processing)) { TempData["Error"] = I18n.T("Chỉ phân công đề nghị đã duyệt / đang mua."); return Back(); }
        if (!await IsBuyerAsync(buyerId)) return BadRequest();
        if (pr.AssignedBuyerId == buyerId) return Back();
        var old = pr.AssignedBuyerId == null ? null : await Db.Users.Where(u => u.Id == pr.AssignedBuyerId).Select(u => u.FullName).FirstOrDefaultAsync();
        var name = await Db.Users.Where(u => u.Id == buyerId).Select(u => u.FullName).FirstAsync();
        var oldId = pr.AssignedBuyerId;
        pr.AssignedBuyerId = buyerId; pr.AssignedAt = DateTime.Now;
        Log(DocType.PR, pr.Id, old == null ? "Phân công người mua" : "Đổi người mua phụ trách", old == null ? name : $"{old} → {name}");
        // RFQ / đơn hàng đang mở lập từ đề nghị này đi theo người phụ trách mới
        if (moveDocuments && oldId != null)
        {
            foreach (var r in await Db.Rfqs.Where(r => r.PurchaseRequestId == prId && r.BuyerId == oldId && OpenRfq.Contains(r.Status)).ToListAsync()) { r.BuyerId = buyerId; Log(DocType.RFQ, r.Id, "Chuyển người mua phụ trách", $"{old} → {name} (theo {pr.Number})"); }
            foreach (var p in await Db.PurchaseOrders.Where(p => p.PurchaseRequestId == prId && p.BuyerId == oldId && OpenPo.Contains(p.Status)).ToListAsync()) { p.BuyerId = buyerId; Log(DocType.PO, p.Id, "Chuyển người mua phụ trách", $"{old} → {name} (theo {pr.Number})"); }
        }
        if (buyerId != Me) Notify(buyerId, pr);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã giao {0} cho {1}.", pr.Number, name);
        return Back();
    }

    /// <summary>Tự phân công các đề nghị chưa có người phụ trách theo người mua của nhóm hàng</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AutoAssign()
    {
        var cats = (await Db.Categories.AsNoTracking().Select(c => new { c.Id, c.ParentId, c.DefaultBuyerId }).ToListAsync()).ToDictionary(c => c.Id, c => (c.ParentId, c.DefaultBuyerId));
        var list = await BuyerAssignment.OpenRequests(Db).Include(p => p.Lines).ThenInclude(l => l.Item).Where(p => p.AssignedBuyerId == null && p.ContractId == null).ToListAsync();
        var done = 0;
        foreach (var pr in list)
            if (BuyerAssignment.Pick(pr.Lines.Select(l => (l.Item?.CategoryId, l.Amount)), cats) is int b && await IsBuyerAsync(b))
            {
                pr.AssignedBuyerId = b; pr.AssignedAt = DateTime.Now; done++;
                Log(DocType.PR, pr.Id, "Phân công người mua theo nhóm hàng");
                Notify(b, pr);
            }
        await Db.SaveChangesAsync();
        TempData[done > 0 ? "Success" : "Error"] = done > 0 ? I18n.T("Đã phân công {0} đề nghị theo nhóm hàng.", done) : I18n.T("Không phân công được đề nghị nào – khai báo người mua phụ trách cho nhóm hàng.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Khai báo người mua phụ trách từng nhóm hàng</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CategoryBuyers(List<int> categoryIds, List<int?> buyerIds)
    {
        if (categoryIds.Count != buyerIds.Count) return BadRequest();
        var valid = (await BuyersAsync()).Select(b => b.Id).ToHashSet();
        var cats = await Db.Categories.Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
        var changed = 0;
        for (var i = 0; i < categoryIds.Count; i++)
        {
            if (!cats.TryGetValue(categoryIds[i], out var c)) continue;
            var b = buyerIds[i] is int x && valid.Contains(x) ? x : (int?)null;
            if (c.DefaultBuyerId != b) { c.DefaultBuyerId = b; changed++; }
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu người mua phụ trách ({0} nhóm thay đổi).", changed);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Chuyển việc đang mở của một người mua sang người khác (nghỉ phép, điều chuyển)</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Transfer(int fromId, int toId, bool includeDocuments = false, string? reason = null)
    {
        if (fromId == toId || !await IsBuyerAsync(toId)) { TempData["Error"] = I18n.T("Chọn hai người mua khác nhau."); return RedirectToAction(nameof(Index)); }
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do chuyển việc."); return RedirectToAction(nameof(Index)); }
        var names = await Db.Users.Where(u => u.Id == fromId || u.Id == toId).ToDictionaryAsync(u => u.Id, u => u.FullName);
        var note = $"{names.GetValueOrDefault(fromId)} → {names.GetValueOrDefault(toId)}: {reason.Trim()}";
        var prs = await BuyerAssignment.OpenRequests(Db).Where(p => p.AssignedBuyerId == fromId).ToListAsync();
        foreach (var pr in prs) { pr.AssignedBuyerId = toId; pr.AssignedAt = DateTime.Now; Log(DocType.PR, pr.Id, "Chuyển người mua phụ trách", note); Notify(toId, pr); }
        int rfqN = 0, poN = 0;
        if (includeDocuments)
        {
            foreach (var r in await Db.Rfqs.Where(r => r.BuyerId == fromId && OpenRfq.Contains(r.Status)).ToListAsync()) { r.BuyerId = toId; rfqN++; Log(DocType.RFQ, r.Id, "Chuyển người mua phụ trách", note); }
            foreach (var p in await Db.PurchaseOrders.Where(p => p.BuyerId == fromId && OpenPo.Contains(p.Status)).ToListAsync()) { p.BuyerId = toId; poN++; Log(DocType.PO, p.Id, "Chuyển người mua phụ trách", note); }
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã chuyển {0} đề nghị, {1} RFQ, {2} đơn hàng sang {3}.", prs.Count, rfqN, poN, names.GetValueOrDefault(toId));
        return RedirectToAction(nameof(Index));
    }
}
