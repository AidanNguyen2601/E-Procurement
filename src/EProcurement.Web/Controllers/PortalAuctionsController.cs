using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Cổng NCC – phòng đấu giá ngược: NCC chỉ thấy hạng và giá của mình (và giá tốt nhất nếu phiên cho phép), không thấy tên đối thủ</summary>
public class PortalAuctionsController : PortalControllerBase
{
    public PortalAuctionsController(EProcDbContext db) : base(db) { }

    private async Task<Auction?> LoadMineAsync(int id)
    {
        var a = await Db.Auctions.Include(x => x.Invitees).Include(x => x.Bids).Include(x => x.Buyer)
            .FirstOrDefaultAsync(x => x.Id == id && x.Status != AuctionStatus.Draft && x.Invitees.Any(i => i.VendorId == MyVendor.Id));
        if (a != null && Auctions.Normalize(a, DateTime.Now)) await Db.SaveChangesAsync();
        return a;
    }

    public async Task<IActionResult> Index()
    {
        var v = MyVendor.Id; var now = DateTime.Now;
        var open = await Db.Auctions.Where(a => a.Status == AuctionStatus.Open && a.EndAt <= now && a.Invitees.Any(i => i.VendorId == v)).ToListAsync();
        foreach (var a in open) Auctions.Normalize(a, now);
        if (open.Count > 0) await Db.SaveChangesAsync();
        var list = await Db.Auctions.AsNoTracking().Include(a => a.Bids).Where(a => a.Status != AuctionStatus.Draft && a.Invitees.Any(i => i.VendorId == v))
            .OrderByDescending(a => a.StartAt).Take(100).ToListAsync();
        ViewData["Title"] = "Đấu giá ngược"; ViewBag.Vendor = v;
        return View(list);
    }

    public async Task<IActionResult> Room(int id)
    {
        var a = await LoadMineAsync(id); if (a == null) return NotFound();
        var i = a.Invitees.First(x => x.VendorId == MyVendor.Id);
        if (i.FirstSeenAt == null) { i.FirstSeenAt = DateTime.Now; await Db.SaveChangesAsync(); }
        ViewData["Title"] = "Phòng đấu giá " + a.Number; ViewBag.Vendor = MyVendor.Id;
        return View(a);
    }

    private object StateOf(Auction a)
    {
        var rank = Auctions.Ranking(a.Bids); var mine = rank.FirstOrDefault(r => r.VendorId == MyVendor.Id);
        return new
        {
            status = a.Status.ToString(), statusText = a.Status.GetDisplayName(), endAt = a.EndAt.ToString("o"), serverNow = DateTime.Now.ToString("o"), extensions = a.ExtensionsUsed, maxExtensions = a.MaxExtensions,
            live = Auctions.IsLive(a, DateTime.Now), myBest = mine?.Amount, myRank = mine?.Rank, vendors = rank.Count,
            best = a.ShowBestPrice ? rank.FirstOrDefault()?.Amount : null, nextMax = mine != null ? mine.Amount - a.MinDecrement : a.StartPrice,
            winner = a.Status == AuctionStatus.Awarded ? a.AwardedVendorId == MyVendor.Id : (bool?)null
        };
    }

    public async Task<IActionResult> State(int id)
    {
        var a = await LoadMineAsync(id); return a == null ? NotFound() : Json(StateOf(a));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Bid(int id, decimal amount)
    {
        var a = await LoadMineAsync(id); if (a == null) return NotFound();
        if (!CanQuote) return Json(new { ok = false, error = I18n.T("Tài khoản hoặc nhà cung cấp chưa đủ điều kiện tham gia.") });
        var now = DateTime.Now;
        var mine = a.Bids.Where(b => b.VendorId == MyVendor.Id).Select(b => (decimal?)b.Amount).Min();
        var err = Auctions.CheckBid(a, now, true, mine, amount);
        if (err != null) return Json(new { ok = false, error = err, state = StateOf(a) });
        a.Bids.Add(new AuctionBid { VendorId = MyVendor.Id, Amount = amount, PlacedAt = now });
        var extended = Auctions.ExtendIfNeeded(a, now);
        if (extended) Db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.Auction, DocumentId = a.Id, UserId = a.BuyerId, Action = "Phiên tự gia hạn", Comment = $"Có giá chào sát giờ đóng → kết thúc lúc {a.EndAt:HH:mm:ss} (lần {a.ExtensionsUsed}/{a.MaxExtensions})" });
        await Db.SaveChangesAsync();
        return Json(new { ok = true, extended, state = StateOf(a) });
    }
}
