using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Cổng NCC – RFI / RFP: trả lời bộ câu hỏi và (với RFP) nêu giá đề xuất sơ bộ</summary>
public class PortalSourcingController : PortalControllerBase
{
    public PortalSourcingController(EProcDbContext db) : base(db) { }

    private Task<SourcingEvent?> LoadAsync(int id) => Db.SourcingEvents.Include(e => e.Questions).Include(e => e.Buyer)
        .Include(e => e.Invitees.Where(i => i.VendorId == MyVendor.Id)).ThenInclude(i => i.Answers)
        .FirstOrDefaultAsync(e => e.Id == id && e.Status != SourcingStatus.Draft && e.Invitees.Any(i => i.VendorId == MyVendor.Id));

    public async Task<IActionResult> Index()
    {
        var v = MyVendor.Id;
        var list = await Db.SourcingEvents.AsNoTracking().Include(e => e.Invitees.Where(i => i.VendorId == v))
            .Where(e => e.Status != SourcingStatus.Draft && e.Invitees.Any(i => i.VendorId == v)).OrderByDescending(e => e.IssuedAt).Take(100).ToListAsync();
        ViewData["Title"] = "RFI / RFP"; return View(list);
    }

    public async Task<IActionResult> Details(int id)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        ViewData["Title"] = e.Number; return View(e);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Respond(int id, Dictionary<int, string?>? answers, decimal? proposedPrice)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        var me = e.Invitees.First();
        if (!CanQuote) { TempData["Error"] = I18n.T("Tài khoản hoặc nhà cung cấp chưa đủ điều kiện tham gia."); return RedirectToAction(nameof(Details), new { id }); }
        var err = SourcingScoring.CheckResponse(e, answers ?? new Dictionary<int, string?>(), DateTime.Now);
        if (err == null && e.Kind == SourcingKind.Rfp && (proposedPrice ?? 0) <= 0) err = I18n.T("RFP cần nêu giá đề xuất sơ bộ.");
        if (err != null) { TempData["Error"] = err; return RedirectToAction(nameof(Details), new { id }); }
        foreach (var q in e.Questions)
        {
            var text = (answers!.GetValueOrDefault(q.Id) ?? "").Trim(); if (text.Length > 4000) text = text[..4000];
            var a = me.Answers.FirstOrDefault(x => x.QuestionId == q.Id);
            if (a == null) { a = new SourcingAnswer { InviteeId = me.Id, QuestionId = q.Id }; Db.SourcingAnswers.Add(a); }
            else if (a.Text != text) a.Score = null;     // nội dung đổi → phải chấm lại
            a.Text = text;
        }
        me.Responded = true; me.Declined = false; me.RespondedAt = DateTime.Now; me.ProposedPrice = e.Kind == SourcingKind.Rfp ? Math.Round(proposedPrice!.Value, 0) : null; me.TotalScore = null;
        Db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.Sourcing, DocumentId = e.Id, UserId = e.BuyerId, Action = "NCC phản hồi", Comment = MyVendor.Name });
        await NotifyBuyersAsync(new[] { e.BuyerId }, $"{e.Number}: {MyVendor.Name} đã phản hồi", e.Title, $"/Sourcing/Details/{e.Id}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã gửi phản hồi. Quý công ty có thể sửa lại cho đến hạn.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Decline(int id)
    {
        var e = await LoadAsync(id); if (e == null) return NotFound();
        if (e.Status != SourcingStatus.Open) return RedirectToAction(nameof(Details), new { id });
        var me = e.Invitees.First(); me.Declined = true; me.Responded = false;
        Db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.Sourcing, DocumentId = e.Id, UserId = e.BuyerId, Action = "NCC từ chối tham gia", Comment = MyVendor.Name });
        await Db.SaveChangesAsync(); return RedirectToAction(nameof(Index));
    }
}
