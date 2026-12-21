using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Chào giá cuối (BAFO) sau khi mở báo giá và đề nghị NCC gia hạn hiệu lực báo giá</summary>
public partial class RfqsController
{
    /// <summary>Mời các NCC có báo giá hợp lệ chào giá cuối, có hạn nộp; giữ lại giá lần đầu để so</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> StartBafo(int id, List<int>? rfqVendorIds, DateTime deadline, string? note)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        var ids = rfqVendorIds ?? new();
        if (Bafo.StartProblem(r, ids, deadline, DateTime.Now) is string err) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Compare), new { id }); }
        foreach (var rv in r.Vendors.Where(v => ids.Contains(v.Id))) Bafo.Snapshot(rv);
        r.BafoDeadline = deadline; r.BafoNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Log(DocType.RFQ, id, "Mời chào giá cuối", VendorMailText.Cut(I18n.T("Hạn {0}: {1}", deadline.ToString("dd/MM/yyyy HH:mm"), string.Join(", ", r.Vendors.Where(v => v.BafoInvited).Select(v => v.Vendor?.Name)))
            + (r.BafoNote == null ? "" : ". " + r.BafoNote), 1000));
        await Db.SaveChangesAsync();
        await VendorMail.BafoInvitedAsync(r, Me);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã mời {0} nhà cung cấp chào giá cuối, hạn {1}.", ids.Count, deadline.ToString("dd/MM/yyyy HH:mm"));
        return RedirectToAction(nameof(Compare), new { id });
    }

    /// <summary>Mở giá chào cuối: sau hạn hoặc khi mọi NCC được mời đã chào lại; ghi nhận phần giảm vào Theo dõi tiết kiệm</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> OpenBafo(int id)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        if (!Bafo.CanOpen(r, DateTime.Now))
        {
            TempData["Error"] = I18n.T("Chưa mở được: hạn chào giá cuối là {0} và vẫn còn NCC chưa chào lại.", r.BafoDeadline?.ToString("dd/MM/yyyy HH:mm"));
            return RedirectToAction(nameof(Compare), new { id });
        }
        var (before0, _) = Bafo.BestTotals(r);
        var notes = await HttpContext.RequestServices.GetRequiredService<SealingService>().UnsealFinalOffersAsync(r);
        r.BafoOpenedAt = DateTime.Now;
        var (before, after) = Bafo.BestTotals(r);
        var summary = string.Join("; ", r.Vendors.Where(v => v.BafoInvited).Select(v => $"{v.Vendor?.Name}: {Math.Round((v.OriginalTotalAmount ?? v.TotalAmount) * (1 + v.VatPercent / 100m), 0).ToMoney()} → {v.GrandTotal.ToMoney()} đ"
            + (v.BafoResponded ? "" : " (không chào lại)")));
        Log(DocType.RFQ, id, "Mở giá chào cuối", VendorMailText.Cut(summary + (notes.Count > 0 ? " | " + string.Join("; ", notes) : ""), 1000));
        if (after < before)
        {
            var dept = r.PurchaseRequestId == null ? null : await Db.PurchaseRequests.Where(p => p.Id == r.PurchaseRequestId).Select(p => p.Department).FirstOrDefaultAsync();
            Db.SavingsEntries.Add(new SavingsEntry
            {
                PackageId = r.PackageId, Title = VendorMailText.Cut(I18n.T("Chào giá cuối {0}: {1}", r.Number, r.Title), 250), Type = SavingsType.Negotiation, Method = ProcurementMethod.CompetitiveQuotation,
                Department = dept, BaselineBasis = I18n.T("Giá chào lần đầu thấp nhất (gồm VAT)"), Baseline = before, NewAmount = after, CreatedById = Me, RecognizedAt = DateTime.Today,
                Note = I18n.T("Tự ghi nhận khi mở giá chào cuối")
            });
        }
        await Db.SaveChangesAsync();
        TempData["Success"] = after < before
            ? I18n.T("Đã mở giá chào cuối: giá tốt nhất giảm từ {0} đ xuống {1} đ (đã ghi vào Theo dõi tiết kiệm).", before.ToMoney(), after.ToMoney())
            : I18n.T("Đã mở giá chào cuối – giá tốt nhất không đổi.");
        return RedirectToAction(nameof(Compare), new { id });
    }

    /// <summary>Ghi nhận giá chào cuối NCC gửi ngoài cổng (email / văn bản) – sau khi đã mở, cho NCC được mời chưa chào lại</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> FinalOffer(int rfqVendorId)
    {
        var rv = await Db.RfqVendors.Include(x => x.Vendor).Include(x => x.QuoteLines).Include(x => x.Rfq).ThenInclude(r => r!.Lines).FirstOrDefaultAsync(x => x.Id == rfqVendorId);
        if (rv == null) return NotFound();
        if (FinalOfferBlocked(rv) is string err) { TempData["Error"] = err; return RedirectToAction(nameof(Compare), new { id = rv.RfqId }); }
        ViewData["Title"] = I18n.T("Giá chào cuối – {0}", rv.Vendor?.Name);
        return View(rv);
    }

    private static string? FinalOfferBlocked(RfqVendor rv) =>
        rv.Rfq!.Status != RfqStatus.Opened || !Bafo.Done(rv.Rfq) ? I18n.T("Chỉ ghi nhận sau khi đã mở giá chào cuối và chưa chọn kết quả.")
        : !rv.BafoInvited ? I18n.T("Nhà cung cấp này không được mời chào giá cuối.")
        : rv.BafoResponded ? I18n.T("Nhà cung cấp đã có giá chào cuối.") : null;

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> FinalOffer(int rfqVendorId, List<int> lineIds, List<decimal> prices, string? note)
    {
        var rv = await Db.RfqVendors.Include(x => x.Vendor).Include(x => x.QuoteLines).Include(x => x.Rfq).ThenInclude(r => r!.Lines).FirstOrDefaultAsync(x => x.Id == rfqVendorId);
        if (rv == null) return NotFound();
        if (FinalOfferBlocked(rv) is string err) { TempData["Error"] = err; return RedirectToAction(nameof(Compare), new { id = rv.RfqId }); }
        if (lineIds.Count != prices.Count) return BadRequest();
        var map = lineIds.Zip(prices).ToDictionary(x => x.First, x => x.Second);
        if (Bafo.PriceProblem(rv, map) is string pe) { TempData["Error"] = pe; return RedirectToAction(nameof(FinalOffer), new { rfqVendorId }); }
        if (string.IsNullOrWhiteSpace(note)) { TempData["Error"] = I18n.T("Ghi căn cứ (email / văn bản chào giá cuối của NCC)."); return RedirectToAction(nameof(FinalOffer), new { rfqVendorId }); }
        var before = rv.GrandTotal;
        Bafo.Apply(rv, map, rv.Rfq!.Lines.ToDictionary(l => l.Id, l => l.Quantity), DateTime.Now);
        Log(DocType.RFQ, rv.RfqId, "Ghi nhận giá chào cuối", VendorMailText.Cut($"{rv.Vendor?.Name}: {before.ToMoney()} → {rv.GrandTotal.ToMoney()} đ. {note.Trim()}", 1000));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã ghi nhận giá chào cuối của {0}.", rv.Vendor?.Name);
        return RedirectToAction(nameof(Compare), new { id = rv.RfqId });
    }

    /// <summary>Đề nghị NCC gia hạn hiệu lực báo giá: gửi email, NCC trả lời trên cổng</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestExtension(int rfqVendorId, DateTime until, string? note)
    {
        var rv = await Db.RfqVendors.Include(x => x.Vendor).Include(x => x.Rfq).FirstOrDefaultAsync(x => x.Id == rfqVendorId);
        if (rv == null) return NotFound();
        IActionResult Back(string? err = null) { if (err != null) TempData["Error"] = err; return RedirectToAction(nameof(Compare), new { id = rv.RfqId }); }
        if (rv.Rfq!.Status is not (RfqStatus.Opened or RfqStatus.PendingApproval)) return Back(I18n.T("Chỉ đề nghị gia hạn khi RFQ đã mở và chưa có kết quả."));
        if (until.Date <= DateTime.Today || (rv.ValidUntil is DateTime v && until.Date <= v.Date)) return Back(I18n.T("Ngày đề nghị gia hạn phải sau hôm nay và sau ngày hiệu lực hiện tại."));
        rv.ExtensionRequestedAt = DateTime.Now; rv.ExtensionRequestedUntil = until.Date; rv.ExtensionNote = string.IsNullOrWhiteSpace(note) ? null : VendorMailText.Cut(note.Trim(), 300);
        Log(DocType.RFQ, rv.RfqId, "Đề nghị NCC gia hạn báo giá", VendorMailText.Cut($"{rv.Vendor?.Name}: {rv.ValidUntil?.ToString("dd/MM/yyyy") ?? "—"} → {until:dd/MM/yyyy}. {rv.ExtensionNote}", 1000));
        await Db.SaveChangesAsync();
        await VendorMail.QuoteExtensionRequestedAsync(rv.Rfq, rv, Me);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã gửi đề nghị gia hạn cho {0}.", rv.Vendor?.Name);
        return Back();
    }
}
