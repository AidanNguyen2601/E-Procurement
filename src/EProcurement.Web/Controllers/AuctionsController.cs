using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>Đấu giá ngược trực tuyến: các NCC được mời liên tục hạ giá trong khung giờ; phiên tự gia hạn khi có giá chào sát giờ đóng</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class AuctionsController : ProcControllerBase
{
    public AuctionsController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private async Task<Auction?> LoadAsync(int id, bool track = true)
    {
        var q = Db.Auctions.Include(a => a.Invitees).ThenInclude(i => i.Vendor).Include(a => a.Bids).Include(a => a.AwardedVendor).Include(a => a.Package).Include(a => a.Buyer).AsQueryable();
        var a = await (track ? q : q.AsNoTracking()).FirstOrDefaultAsync(x => x.Id == id);
        if (a != null && track && Auctions.Normalize(a, DateTime.Now)) { Log(DocType.Auction, a.Id, "Phiên đấu giá đã kết thúc (hết giờ)"); await Db.SaveChangesAsync(); }
        return a;
    }

    public async Task<IActionResult> Index(AuctionStatus? status, int? year = null, DateTime? from = null, DateTime? to = null, string? keyword = null)
    {
        var range = DateFilter.Resolve(year, from, to); ViewBag.Range = range; ViewBag.Keyword = keyword;
        var now = DateTime.Now;
        var open = await Db.Auctions.Where(a => a.Status == AuctionStatus.Open && a.EndAt <= now).ToListAsync();
        foreach (var a in open) { Auctions.Normalize(a, now); Log(DocType.Auction, a.Id, "Phiên đấu giá đã kết thúc (hết giờ)"); }
        if (open.Count > 0) await Db.SaveChangesAsync();
        var q = Db.Auctions.AsNoTracking().Include(a => a.Invitees).Include(a => a.Bids).Include(a => a.AwardedVendor).Between(a => a.StartAt, range);
        if (!string.IsNullOrWhiteSpace(keyword)) q = q.Where(a => a.Number.Contains(keyword) || a.Title.Contains(keyword));
        if (status.HasValue) q = q.Where(a => a.Status == status);
        ViewBag.Status = status; ViewData["Title"] = "Đấu giá ngược";
        return View(await q.OrderByDescending(a => a.Id).Take(200).ToListAsync());
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public IActionResult Create(int? packageId)
    {
        ViewData["Title"] = "Lập phiên đấu giá ngược";
        return View("Form", new Auction { PackageId = packageId });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var a = await LoadAsync(id, false); if (a == null) return NotFound();
        if (a.Status != AuctionStatus.Draft) { TempData["Error"] = I18n.T("Chỉ sửa được phiên còn là nháp."); return RedirectToAction(nameof(Details), new { id }); }
        ViewData["RowVersion"] = Concurrency.Token(a); ViewData["Title"] = "Sửa phiên đấu giá";
        return View("Form", a);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Auction model, string? packageNumber)
    {
        ModelState.Remove(nameof(Auction.Number));
        if (model.EndAt <= model.StartAt) ModelState.AddModelError(nameof(model.EndAt), I18n.T("Giờ kết thúc phải sau giờ bắt đầu."));
        if (model.StartPrice <= 0) ModelState.AddModelError(nameof(model.StartPrice), I18n.T("Nhập giá khởi điểm."));
        if (model.MinDecrement <= 0 || (model.StartPrice > 0 && model.MinDecrement >= model.StartPrice)) ModelState.AddModelError(nameof(model.MinDecrement), I18n.T("Bước giá phải > 0 và nhỏ hơn giá khởi điểm."));
        if (!ModelState.IsValid) { ViewData["Title"] = "Lập phiên đấu giá ngược"; return View("Form", model); }
        Auction a;
        if (model.Id == 0)
        {
            a = model; a.Number = await DocNumbers.NextAsync(Db.Auctions.Select(x => x.Number), "DG"); a.BuyerId = Me; a.Status = AuctionStatus.Draft;
            Db.Auctions.Add(a); await Db.SaveChangesAsync();
            Log(DocType.Auction, a.Id, "Lập phiên đấu giá ngược", $"Giá khởi điểm {a.StartPrice.ToMoney()} đ"); await Db.SaveChangesAsync();
        }
        else
        {
            a = await Db.Auctions.FirstOrDefaultAsync(x => x.Id == model.Id) ?? throw new InvalidOperationException();
            if (a.Status != AuctionStatus.Draft) { TempData["Error"] = I18n.T("Chỉ sửa được phiên còn là nháp."); return RedirectToAction(nameof(Details), new { id = a.Id }); }
            a.Title = model.Title; a.Description = model.Description; a.StartAt = model.StartAt; a.EndAt = model.EndAt; a.StartPrice = model.StartPrice; a.MinDecrement = model.MinDecrement;
            a.ExtendMinutes = model.ExtendMinutes; a.ExtendWindowMinutes = model.ExtendWindowMinutes; a.MaxExtensions = model.MaxExtensions; a.ShowBestPrice = model.ShowBestPrice; a.PackageId = model.PackageId;
            Log(DocType.Auction, a.Id, "Sửa phiên đấu giá"); await Db.SaveChangesAsync();
        }
        TempData["Success"] = I18n.T("Đã lưu phiên đấu giá {0}.", a.Number);
        return RedirectToAction(nameof(Details), new { id = a.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var a = await LoadAsync(id); if (a == null) return NotFound();
        ViewBag.Rank = Auctions.Ranking(a.Bids); ViewBag.Vendors = await Db.Vendors.AsNoTracking().Where(v => v.Status == VendorStatus.Approved).OrderBy(v => v.Name).ToListAsync();
        ViewBag.History = await Db.ApprovalHistories.AsNoTracking().Include(h => h.User).Where(h => h.DocumentType == DocType.Auction && h.DocumentId == id).OrderByDescending(h => h.Id).Take(50).ToListAsync();
        ViewData["Title"] = "Phiên đấu giá " + a.Number;
        return View(a);
    }

    /// <summary>Dữ liệu cho trang theo dõi trực tiếp (JSON, làm mới mỗi vài giây)</summary>
    public async Task<IActionResult> State(int id)
    {
        var a = await LoadAsync(id); if (a == null) return NotFound();
        var names = a.Invitees.ToDictionary(i => i.VendorId, i => i.Vendor?.Name ?? "");
        return Json(new
        {
            status = a.Status.ToString(), statusText = a.Status.GetDisplayName(), endAt = a.EndAt.ToString("o"), serverNow = DateTime.Now.ToString("o"), extensions = a.ExtensionsUsed, bids = a.Bids.Count,
            ranking = Auctions.Ranking(a.Bids).Select(r => new { r.Rank, vendor = names.GetValueOrDefault(r.VendorId), r.VendorId, amount = r.Amount, at = r.At.ToString("HH:mm:ss") })
        });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite(int id, List<int>? vendorIds)
    {
        var a = await LoadAsync(id); if (a == null) return NotFound();
        if (a.Status != AuctionStatus.Draft) { TempData["Error"] = I18n.T("Chỉ mời NCC khi phiên còn là nháp."); return RedirectToAction(nameof(Details), new { id }); }
        var add = (vendorIds ?? new()).Distinct().Where(v => a.Invitees.All(i => i.VendorId != v)).ToList();
        var ok = await Db.Vendors.Where(v => add.Contains(v.Id) && v.Status == VendorStatus.Approved).Select(v => v.Id).ToListAsync();
        foreach (var v in ok) Db.AuctionInvitees.Add(new AuctionInvitee { AuctionId = id, VendorId = v });
        if (ok.Count > 0) Log(DocType.Auction, id, $"Mời {ok.Count} nhà cung cấp");
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Uninvite(int id, int vendorId)
    {
        var a = await LoadAsync(id); if (a == null) return NotFound();
        if (a.Status != AuctionStatus.Draft) { TempData["Error"] = I18n.T("Chỉ bỏ mời khi phiên còn là nháp."); return RedirectToAction(nameof(Details), new { id }); }
        var i = a.Invitees.FirstOrDefault(x => x.VendorId == vendorId);
        if (i != null) { Db.AuctionInvitees.Remove(i); await Db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(int id)
    {
        var a = await LoadAsync(id); if (a == null) return NotFound();
        var err = Auctions.CheckOpen(a, a.Invitees.Count, DateTime.Now);
        if (err != null) { TempData["Error"] = err; return RedirectToAction(nameof(Details), new { id }); }
        a.Status = AuctionStatus.Open;
        Log(DocType.Auction, id, "Mở phiên đấu giá", $"{a.StartAt:dd/MM/yyyy HH:mm} → {a.EndAt:HH:mm}; {a.Invitees.Count} NCC được mời");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã mở phiên. Các NCC được mời thấy phiên trong cổng nhà cung cấp.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(int id)
    {
        var a = await LoadAsync(id); if (a == null) return NotFound();
        if (a.Status != AuctionStatus.Open) return RedirectToAction(nameof(Details), new { id });
        a.Status = AuctionStatus.Closed; a.EndAt = DateTime.Now < a.EndAt ? DateTime.Now : a.EndAt;
        Log(DocType.Auction, id, "Đóng phiên sớm"); await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var a = await LoadAsync(id); if (a == null) return NotFound();
        if (a.Status is AuctionStatus.Awarded or AuctionStatus.Cancelled) return RedirectToAction(nameof(Details), new { id });
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do hủy."); return RedirectToAction(nameof(Details), new { id }); }
        a.Status = AuctionStatus.Cancelled; Log(DocType.Auction, id, "Hủy phiên đấu giá", reason.Trim()); await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Chọn NCC trúng (mặc định hạng 1); ghi nhận tiết kiệm = giá khởi điểm − giá trúng</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Award(int id, int? vendorId, string? note)
    {
        var a = await LoadAsync(id); if (a == null) return NotFound();
        if (a.Status != AuctionStatus.Closed) { TempData["Error"] = I18n.T("Chỉ chọn NCC khi phiên đã kết thúc."); return RedirectToAction(nameof(Details), new { id }); }
        var rank = Auctions.Ranking(a.Bids);
        if (rank.Count == 0) { TempData["Error"] = I18n.T("Phiên không có giá chào nào."); return RedirectToAction(nameof(Details), new { id }); }
        var pick = vendorId.HasValue ? rank.FirstOrDefault(r => r.VendorId == vendorId) : rank[0];
        if (pick == null) { TempData["Error"] = I18n.T("NCC không có giá chào trong phiên."); return RedirectToAction(nameof(Details), new { id }); }
        if (await ConflictBlockAsync(pick.VendorId) is string cb) { TempData["Error"] = cb; return RedirectToAction(nameof(Details), new { id }); }
        if (pick.Rank != 1 && string.IsNullOrWhiteSpace(note)) { TempData["Error"] = I18n.T("Chọn NCC không phải hạng 1 phải nêu lý do."); return RedirectToAction(nameof(Details), new { id }); }
        a.AwardedVendorId = pick.VendorId; a.AwardedAmount = pick.Amount; a.AwardNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim(); a.Status = AuctionStatus.Awarded;
        var v = a.Invitees.First(i => i.VendorId == pick.VendorId).Vendor;
        Db.SavingsEntries.Add(new SavingsEntry
        {
            PackageId = a.PackageId, Title = $"{a.Number} – {a.Title}", Type = SavingsType.Competition, Method = null, BaselineBasis = I18n.T("Giá khởi điểm phiên đấu giá ngược"),
            Baseline = a.StartPrice, NewAmount = pick.Amount, Status = SavingsStatus.Identified, IsAuto = false, CreatedById = Me, RecognizedAt = DateTime.Today
        });
        Log(DocType.Auction, id, $"Chọn {v?.Name} trúng đấu giá", $"{pick.Amount.ToMoney()} đ (giảm {(a.StartPrice - pick.Amount).ToMoney()} đ so với giá khởi điểm)" + (a.AwardNote != null ? " – " + a.AwardNote : ""));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã chọn {0}. Khoản tiết kiệm được ghi nhận vào Theo dõi tiết kiệm.", v?.Name ?? "");
        return RedirectToAction(nameof(Details), new { id });
    }
}
