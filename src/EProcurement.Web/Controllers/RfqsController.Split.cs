using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EProcurement.Web.Controllers;

/// <summary>Chia kết quả chào giá cho nhiều nhà cung cấp</summary>
public partial class RfqsController
{
    /// <summary>So sánh các phương án chia và chỉnh tay số lượng giao cho từng NCC</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Split(int id, string? scenario = null)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        if (SplitBlocked(r) is string err) { TempData["Error"] = err; return RedirectToAction(r.Status == RfqStatus.Opened ? nameof(Compare) : nameof(Details), new { id }); }
        var vm = SplitModel(r);
        var chosen = vm.Scenarios.FirstOrDefault(s => s.Key == scenario) ?? vm.Scenarios.FirstOrDefault(s => s.Shares.Count > 1);
        vm.Selected = chosen?.Key;
        // phương án một NCC có thể là NCC chỉ nhận trọn gói, không có cột trong bảng phân bổ
        vm.Parts = (chosen?.Parts ?? new()).Where(p => vm.Candidates.Any(c => c.VendorId == p.VendorId)).Select(p => new SplitPartInput { LineId = p.LineId, VendorId = p.VendorId, Quantity = p.Quantity }).ToList();
        return View(vm);
    }

    /// <summary>Đề xuất kết quả chia. Đúng báo giá tốt nhất từng mặt hàng và đủ cạnh tranh thì duyệt ngay, ngược lại trình Giám đốc.</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Split(int id, List<SplitPartInput> parts, string? reason)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        if (SplitBlocked(r) is string err) { TempData["Error"] = err; return RedirectToAction(r.Status == RfqStatus.Opened ? nameof(Compare) : nameof(Details), new { id }); }
        var alloc = SplitAwards.Normalize((parts ?? new()).Select(p => new SplitPart(p.LineId, p.VendorId, p.Quantity ?? 0)));
        if (ModelState.IsValid) foreach (var e in SplitAwards.Validate(r, alloc)) ModelState.AddModelError(string.Empty, e);
        if (string.IsNullOrWhiteSpace(reason)) ModelState.AddModelError(nameof(reason), I18n.T("Nhập lý do chọn phương án chia."));
        else if (reason.Trim().Length > 1000) ModelState.AddModelError(nameof(reason), I18n.T("Lý do tối đa 1000 ký tự."));
        if (ModelState.IsValid && await ConflictBlockAsync(alloc.Select(p => (int?)p.VendorId).Distinct().ToArray()) is string cb) ModelState.AddModelError(string.Empty, cb);
        if (!ModelState.IsValid)
        {
            var vm = SplitModel(r);
            vm.Parts = parts ?? new(); vm.Reason = reason;
            return View(vm);
        }

        var shares = SplitAwards.Shares(r, alloc);
        var approval = SplitAwards.ApprovalReasons(r, alloc, Settings.MinValidQuotes);
        r.IsSplitAward = true;
        r.ProposedVendorId = shares[0].Quote.VendorId;   // NCC nhận phần lớn nhất đại diện ở các màn hình chỉ hiện một NCC
        r.AwardReason = reason!.Trim();
        r.ResultApprovalReason = approval.Count == 0 ? null : SplitAwards.Clip(string.Join("; ", approval));
        foreach (var p in alloc)
        {
            var v = r.Vendors.First(x => x.VendorId == p.VendorId);
            r.Awards.Add(new RfqAward { RfqLineId = p.LineId, VendorId = p.VendorId, Vendor = v.Vendor, Quantity = p.Quantity, UnitPrice = SplitAwards.PriceOf(v, p.LineId) });
        }
        Log(DocType.RFQ, id, $"Đề xuất chia kết quả cho {shares.Count} NCC", SplitAwards.Clip($"Lý do: {r.AwardReason} – {SplitAwards.Describe(r, alloc)}"));
        if (approval.Count > 0 && !User.IsAdmin())
        {
            r.Status = RfqStatus.PendingApproval;
            Log(DocType.RFQ, id, "Trình Giám đốc duyệt kết quả", r.ResultApprovalReason);
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã đề xuất chia kết quả cho {0} nhà cung cấp. Kết quả cần Giám đốc duyệt: {1}.", shares.Count, r.ResultApprovalReason);
            return RedirectToAction(nameof(Details), new { id });
        }
        Log(DocType.RFQ, id, approval.Count > 0 ? "Quản trị duyệt kết quả" : "Duyệt kết quả (báo giá tốt nhất từng mặt hàng)");
        var pos = await FinalizeAwardAsync(r);
        TempData["Success"] = I18n.T("Đã chia kết quả cho {0} nhà cung cấp và tạo các đơn mua hàng nháp {1}. Kiểm tra rồi trình duyệt từng đơn.", shares.Count, string.Join(", ", pos.Select(p => p.Number)));
        return RedirectToAction(nameof(Details), new { id });
    }

    private string? SplitBlocked(Rfq r)
    {
        if (r.Status != RfqStatus.Opened) return I18n.T("Chỉ chia kết quả sau khi mở báo giá và trước khi đề xuất kết quả.");
        if (!RfqEvaluation.AllTechnicallyEvaluated(r)) return I18n.T("Đánh giá kỹ thuật tất cả báo giá trước khi đề xuất kết quả.");
        if (SplitAwards.Candidates(r).Count < 2) return I18n.T("Cần ít nhất hai nhà cung cấp đạt kỹ thuật và nhận giao từng phần để chia kết quả.");
        return null;
    }

    private SplitAwardViewModel SplitModel(Rfq r)
    {
        var candidates = SplitAwards.Candidates(r);
        var scenarios = SplitAwards.Scenarios(r);
        return new SplitAwardViewModel
        {
            Rfq = r, Candidates = candidates, Scenarios = scenarios, Offers = r.Lines.ToDictionary(l => l.Id, l => SplitAwards.Offers(r, l.Id, candidates)),
            NeedsApproval = scenarios.Where(s => s.Shares.Count > 1).ToDictionary(s => s.Key, s => SplitAwards.ApprovalReasons(r, s.Parts, Settings.MinValidQuotes)),
            Excluded = r.Vendors.Where(v => v.Responded && candidates.All(c => c.Id != v.Id)).ToList()
        };
    }
}
