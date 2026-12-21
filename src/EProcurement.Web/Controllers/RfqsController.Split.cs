using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Chia kết quả chào giá cho nhiều nhà cung cấp và xử lý phần chưa có người nhận</summary>
public partial class RfqsController
{
    /// <summary>So sánh các phương án và chỉnh tay số lượng giao cho từng NCC (lần đầu, hoặc chuyển phần còn lại sau khi đã có kết quả)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Split(int id, string? scenario = null)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        if (SplitBlocked(r) is string err) { TempData["Error"] = err; return RedirectToAction(r.Status == RfqStatus.Opened ? nameof(Compare) : nameof(Details), new { id }); }
        var vm = SplitModel(r);
        var usable = vm.Scenarios.Where(vm.CanUse).ToList();
        var chosen = usable.FirstOrDefault(s => s.Key == scenario) ?? usable.FirstOrDefault();
        vm.Selected = chosen?.Key;
        vm.Parts = (chosen?.Parts ?? new()).Select(p => new SplitPartInput { LineId = p.LineId, VendorId = p.VendorId, Quantity = p.Quantity }).ToList();
        return View(vm);
    }

    /// <summary>
    /// Đề xuất kết quả chia. Đúng báo giá tốt nhất từng mặt hàng và đủ cạnh tranh thì duyệt ngay, ngược lại trình Giám đốc.
    /// Chuyển phần còn lại sau khi đã duyệt kết quả thì luôn trình Giám đốc.
    /// </summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Split(int id, List<SplitPartInput> parts, string? reason, bool allowRemainder = false)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        if (SplitBlocked(r) is string err) { TempData["Error"] = err; return RedirectToAction(r.Status == RfqStatus.Opened ? nameof(Compare) : nameof(Details), new { id }); }
        var first = SplitAwards.IsFirst(r);
        var alloc = SplitAwards.Normalize((parts ?? new()).Select(p => new SplitPart(p.LineId, p.VendorId, p.Quantity ?? 0)));
        if (ModelState.IsValid) foreach (var e in SplitAwards.Validate(r, alloc, allowRemainder)) ModelState.AddModelError(string.Empty, e);
        if (string.IsNullOrWhiteSpace(reason)) ModelState.AddModelError(nameof(reason), I18n.T("Nhập lý do chọn phương án chia."));
        else if (reason.Trim().Length > 1000) ModelState.AddModelError(nameof(reason), I18n.T("Lý do tối đa 1000 ký tự."));
        if (ModelState.IsValid && await ConflictBlockAsync(alloc.Select(p => (int?)p.VendorId).Distinct().ToArray()) is string cb) ModelState.AddModelError(string.Empty, cb);
        if (ModelState.IsValid && ExpiredAmong(r, alloc.Select(p => p.VendorId)) is string exp) ModelState.AddModelError(string.Empty, exp);
        if (!ModelState.IsValid)
        {
            var vm = SplitModel(r);
            vm.Parts = parts ?? new(); vm.Reason = reason; vm.AllowRemainder = allowRemainder;
            return View(vm);
        }

        var shares = SplitAwards.Shares(r, alloc);
        var approval = SplitAwards.ApprovalReasons(r, alloc, Settings.MinValidQuotes);
        approval.AddRange(await RiskReasonsAsync(alloc.Select(p => p.VendorId)));
        var why = reason!.Trim();
        var described = SplitAwards.Describe(r, alloc);
        if (first)
        {
            r.IsSplitAward = true;
            r.ProposedVendorId = shares[0].Quote.VendorId;   // NCC nhận phần lớn nhất đại diện ở các màn hình chỉ hiện một NCC
            r.AwardReason = why;
        }
        else
        {
            r.Round++;
            approval.Insert(1, "Lý do: " + why);   // lý do của kết quả ban đầu (AwardReason) giữ nguyên
        }
        r.ResultApprovalReason = approval.Count == 0 ? null : SplitAwards.Clip(string.Join("; ", approval));
        foreach (var p in alloc)
        {
            var v = r.Vendors.First(x => x.VendorId == p.VendorId);
            r.Awards.Add(new RfqAward
            {
                RfqLineId = p.LineId, VendorId = p.VendorId, Vendor = v.Vendor, Quantity = p.Quantity, Round = r.Round, State = RfqAwardState.Proposed,
                UnitPrice = SplitAwards.PriceOf(v, r.Lines.First(l => l.Id == p.LineId), p.Quantity)
            });
        }
        Log(DocType.RFQ, id, first ? $"Đề xuất chia kết quả cho {shares.Count} NCC" : $"Đề xuất chuyển phần còn lại cho {shares.Count} NCC", SplitAwards.Clip($"Lý do: {why} – {described}"));
        if (approval.Count > 0 && !User.IsAdmin())
        {
            r.Status = RfqStatus.PendingApproval;
            Log(DocType.RFQ, id, "Trình Giám đốc duyệt kết quả", r.ResultApprovalReason);
            await Db.SaveChangesAsync();
            TempData["Success"] = first ? I18n.T("Đã đề xuất chia kết quả cho {0} nhà cung cấp. Kết quả cần Giám đốc duyệt: {1}.", shares.Count, r.ResultApprovalReason)
                : I18n.T("Đã đề xuất chuyển phần còn lại cho {0} nhà cung cấp, chờ Giám đốc duyệt.", shares.Count);
            return RedirectToAction(nameof(Details), new { id });
        }
        Log(DocType.RFQ, id, approval.Count > 0 ? "Quản trị duyệt kết quả" : "Duyệt kết quả (báo giá tốt nhất từng mặt hàng)");
        var pos = await FinalizeAwardAsync(r);
        TempData["Success"] = I18n.T("Đã chia kết quả cho {0} nhà cung cấp và tạo các đơn mua hàng nháp {1}. Kiểm tra rồi trình duyệt từng đơn.", shares.Count, string.Join(", ", pos.Select(p => p.Number)));
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Lập RFQ nháp mời báo giá bổ sung cho phần chưa có NCC nhận</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> FollowUp(int id)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        var need = SplitAwards.Need(r);
        if (r.Status != RfqStatus.Awarded || need.Count == 0) return NoRemainder(id);
        var title = "Bổ sung: " + r.Title;
        var child = new Rfq
        {
            Number = await DocNumbers.NextAsync(Db.Rfqs.Select(x => x.Number), "RFQ"), Title = title.Length > 200 ? title[..200] : title, ParentRfqId = id, PurchaseRequestId = r.PurchaseRequestId, PackageId = r.PackageId,
            BuyerId = Me, Requirements = r.Requirements, IssueDate = DateTime.Today, Deadline = DateTime.Today.AddDays(7), Status = RfqStatus.Draft, CreatedAt = DateTime.Now,
            AllowSplitAward = r.AllowSplitAward, EvaluationMethod = r.EvaluationMethod, PriceWeight = r.PriceWeight, TechnicalWeight = r.TechnicalWeight, DeliveryWeight = r.DeliveryWeight,
            UseEvaluatedPrice = r.UseEvaluatedPrice, RequiredWarrantyMonths = r.RequiredWarrantyMonths, CostOfFundsPercent = r.CostOfFundsPercent, WarrantyPenaltyPercent = r.WarrantyPenaltyPercent, MinValidityDays = r.MinValidityDays
        };
        var s = 1;
        foreach (var l in r.Lines.Where(l => need.ContainsKey(l.Id)))
        {
            child.Lines.Add(new RfqLine { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = need[l.Id], SortOrder = s++ });
            r.Remainders.Add(new RfqRemainder { RfqLineId = l.Id, Quantity = need[l.Id], FollowUpRfq = child, CreatedById = Me, CreatedAt = DateTime.Now });
        }
        foreach (var v in r.Vendors.Where(v => v.Vendor?.Status == VendorStatus.Approved && !SplitAwards.Declined(r, v.VendorId))) child.Vendors.Add(new RfqVendor { VendorId = v.VendorId });
        r.RemainderChangedAt = DateTime.Now;
        Db.Rfqs.Add(child);
        await Db.SaveChangesAsync();
        Log(DocType.RFQ, child.Id, "Tạo RFQ nháp", $"Mời bổ sung phần chưa có NCC của {r.Number}");
        Log(DocType.RFQ, id, $"Lập {child.Number} mời báo giá bổ sung", RemainderText(r, need));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã tạo {0} cho phần chưa có nhà cung cấp. Bổ sung nhà cung cấp được mời rồi phát hành.", child.Number);
        return RedirectToAction(nameof(Edit), new { id = child.Id });
    }

    /// <summary>Không mua phần chưa có NCC nhận nữa</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseRemainder(int id, string? reason)
    {
        var r = await LoadRfqAsync(id, track: true);
        if (r == null) return NotFound();
        var need = SplitAwards.Need(r);
        if (r.Status != RfqStatus.Awarded || need.Count == 0) return NoRemainder(id);
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = I18n.T("Nhập lý do không mua phần còn lại."); return RedirectToAction(nameof(Details), new { id }); }
        foreach (var (line, quantity) in need)
            r.Remainders.Add(new RfqRemainder { RfqLineId = line, Quantity = quantity, Reason = SplitAwards.Clip(reason.Trim(), 500), CreatedById = Me, CreatedAt = DateTime.Now });
        r.RemainderChangedAt = DateTime.Now;
        Log(DocType.RFQ, id, "Không mua phần còn lại", SplitAwards.Clip($"{reason.Trim()} – {RemainderText(r, need)}"));
        await Db.SaveChangesAsync();
        if (r.PackageId.HasValue) { await Packages.CompleteIfDoneAsync(Db, r.PackageId.Value); await Db.SaveChangesAsync(); }
        TempData["Success"] = I18n.T("Đã đóng phần chưa có nhà cung cấp của {0}.", r.Number);
        return RedirectToAction(nameof(Details), new { id });
    }

    private IActionResult NoRemainder(int id) { TempData["Error"] = I18n.T("RFQ không còn phần nào chưa có nhà cung cấp."); return RedirectToAction(nameof(Details), new { id }); }

    private static string RemainderText(Rfq r, IReadOnlyDictionary<int, decimal> need) =>
        SplitAwards.Clip(string.Join(", ", r.Lines.Where(l => need.ContainsKey(l.Id)).Select(l => $"{l.Description} × {need[l.Id].ToQty()}")), 800);

    private static string? SplitBlocked(Rfq r)
    {
        if (r.Status == RfqStatus.Awarded)
            return SplitAwards.Need(r).Count == 0 ? I18n.T("RFQ không còn phần nào chưa có nhà cung cấp.")
                : SplitAwards.Candidates(r).Count == 0 ? I18n.T("Không còn báo giá nào nhận được phần này. Mời báo giá bổ sung.") : null;
        if (r.Status != RfqStatus.Opened) return I18n.T("Chỉ chia kết quả sau khi mở báo giá và trước khi đề xuất kết quả.");
        if (Bafo.Running(r)) return I18n.T("Đang chờ chào giá cuối – mở giá chào cuối trước khi đề xuất kết quả.");
        if (!RfqEvaluation.AllTechnicallyEvaluated(r)) return I18n.T("Đánh giá kỹ thuật tất cả báo giá trước khi đề xuất kết quả.");
        if (SplitAwards.Candidates(r).Count == 0) return I18n.T("Không có nhà cung cấp nào đạt kỹ thuật và nhận giao từng phần để chia kết quả.");
        return null;
    }

    private SplitAwardViewModel SplitModel(Rfq r)
    {
        var candidates = SplitAwards.Candidates(r);
        var scenarios = SplitAwards.Scenarios(r);
        var need = SplitAwards.Need(r);
        var vm = new SplitAwardViewModel
        {
            Rfq = r, Candidates = candidates, Scenarios = scenarios, Need = need, IsFirst = SplitAwards.IsFirst(r),
            Offers = need.ToDictionary(n => n.Key, n => SplitAwards.Offers(r, n.Key, candidates, n.Value)),
            Excluded = r.Vendors.Where(v => v.Responded && candidates.All(c => c.Id != v.Id)).ToList()
        };
        vm.NeedsApproval = scenarios.Where(vm.CanUse).ToDictionary(s => s.Key, s => SplitAwards.ApprovalReasons(r, s.Parts, Settings.MinValidQuotes));
        return vm;
    }
}
