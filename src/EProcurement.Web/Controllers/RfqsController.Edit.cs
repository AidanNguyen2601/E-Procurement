using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Sửa RFQ còn nháp; thu hồi RFQ đã phát hành mà chưa có báo giá</summary>
public partial class RfqsController
{
    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Edit(int id)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.Draft)
        {
            TempData["Error"] = I18n.T("Chỉ sửa được RFQ còn nháp. RFQ đã phát hành mà chưa có báo giá thì thu hồi trước.");
            return RedirectToAction(nameof(Details), new { id });
        }
        var vm = new RfqCreateViewModel
        {
            Id = r.Id, Number = r.Number, PackageId = r.PackageId, PurchaseRequestId = r.PurchaseRequestId, Title = r.Title, Deadline = r.Deadline, Requirements = r.Requirements,
            AllowSplitAward = r.AllowSplitAward, EvaluationMethod = r.EvaluationMethod, PriceWeight = r.PriceWeight, TechnicalWeight = r.TechnicalWeight, DeliveryWeight = r.DeliveryWeight,
            UseEvaluatedPrice = r.UseEvaluatedPrice, RequiredWarrantyMonths = r.RequiredWarrantyMonths, CostOfFundsPercent = r.CostOfFundsPercent, WarrantyPenaltyPercent = r.WarrantyPenaltyPercent, MinValidityDays = r.MinValidityDays,
            VendorIds = r.Vendors.Select(v => v.VendorId).ToList(),
            Lines = r.Lines.Select(l => new LineInput { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity }).ToList()
        };
        return await EditViewAsync(vm);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(RfqCreateViewModel vm)
    {
        var r = await Db.Rfqs.Include(x => x.Lines).Include(x => x.Vendors).ThenInclude(v => v.QuoteLines).AsSplitQuery().Where(x => x.Id == vm.Id).OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.Draft) return BadRequest();
        vm.Number = r.Number; vm.PackageId = r.PackageId; vm.PurchaseRequestId = r.PurchaseRequestId;   // gói và đề nghị không đổi được
        await ValidateFormAsync(vm);
        // NCC từng nộp rồi rút báo giá: hồ sơ nộp phải được giữ nên không bỏ khỏi danh sách mời
        var dropped = r.Vendors.Where(v => !vm.VendorIds.Contains(v.VendorId)).ToList();
        var droppedIds = dropped.Select(v => v.Id).ToList();
        var kept = await Db.VendorSubmissions.Where(s => s.RfqVendorId != null && droppedIds.Contains(s.RfqVendorId.Value)).Select(s => s.RfqVendor!.Vendor!.Name).Distinct().ToListAsync();
        if (kept.Count > 0) ModelState.AddModelError(nameof(vm.VendorIds), I18n.T("Không bỏ được nhà cung cấp đã từng nộp báo giá: {0}.", string.Join(", ", kept)));
        if (!ModelState.IsValid) return await EditViewAsync(vm);

        var changes = new List<string>();
        if (r.Title != vm.Title) changes.Add("tiêu đề");
        if (r.Deadline.Date != vm.Deadline.Date) changes.Add($"hạn nộp {r.Deadline.ToDate()} → {vm.Deadline.ToDate()}");
        if (r.Requirements != vm.Requirements) changes.Add("yêu cầu");
        if (r.AllowSplitAward != vm.AllowSplitAward) changes.Add(vm.AllowSplitAward ? "cho phép chia kết quả" : "bỏ cho phép chia kết quả");
        if ((r.EvaluationMethod, r.PriceWeight, r.TechnicalWeight, r.DeliveryWeight) != (vm.EvaluationMethod, vm.PriceWeight, vm.TechnicalWeight, vm.DeliveryWeight)) changes.Add("phương pháp đánh giá");
        if ((r.UseEvaluatedPrice, r.RequiredWarrantyMonths, r.CostOfFundsPercent, r.WarrantyPenaltyPercent) != (vm.UseEvaluatedPrice, vm.RequiredWarrantyMonths, vm.CostOfFundsPercent, vm.WarrantyPenaltyPercent)) changes.Add("cách tính giá đánh giá");
        if (r.MinValidityDays != vm.MinValidityDays) changes.Add("hiệu lực báo giá tối thiểu");
        static string Sign(IEnumerable<(int? Item, string Text, string? Unit, decimal Q)> l) => string.Join("|", l.Select(x => $"{x.Item}~{x.Text}~{x.Unit}~{x.Q:0.##}"));
        if (Sign(r.Lines.OrderBy(l => l.SortOrder).Select(l => (l.ItemId, l.Description, l.Unit, l.Quantity))) != Sign(vm.Lines.Select(l => (l.ItemId, l.Description.Trim(), l.Unit, l.Quantity)))) changes.Add("danh mục hàng");
        var added = vm.VendorIds.Except(r.Vendors.Select(v => v.VendorId)).ToList();
        if (added.Count + dropped.Count > 0) changes.Add($"NCC được mời (+{added.Count} / −{dropped.Count})");

        r.Title = vm.Title; r.Deadline = vm.Deadline; r.Requirements = vm.Requirements; r.AllowSplitAward = vm.AllowSplitAward;
        r.EvaluationMethod = vm.EvaluationMethod; r.PriceWeight = vm.PriceWeight; r.TechnicalWeight = vm.TechnicalWeight; r.DeliveryWeight = vm.DeliveryWeight;
        r.UseEvaluatedPrice = vm.UseEvaluatedPrice; r.RequiredWarrantyMonths = vm.RequiredWarrantyMonths; r.CostOfFundsPercent = vm.CostOfFundsPercent; r.WarrantyPenaltyPercent = vm.WarrantyPenaltyPercent; r.MinValidityDays = vm.MinValidityDays;
        Db.VendorQuoteLines.RemoveRange(r.Vendors.SelectMany(v => v.QuoteLines));
        Db.RfqLines.RemoveRange(r.Lines);
        Db.RfqVendors.RemoveRange(dropped);
        var s = 1;
        foreach (var l in vm.Lines) Db.RfqLines.Add(new RfqLine { RfqId = r.Id, ItemId = l.ItemId, Description = l.Description.Trim(), Unit = l.Unit, Quantity = l.Quantity, SortOrder = s++ });
        foreach (var v in added) Db.RfqVendors.Add(new RfqVendor { RfqId = r.Id, VendorId = v });
        if (changes.Count > 0) Log(DocType.RFQ, r.Id, "Sửa RFQ", SplitAwards.Clip(string.Join("; ", changes)));
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã lưu {0}.", r.Number);
        return RedirectToAction(nameof(Details), new { id = r.Id });
    }

    /// <summary>Thu hồi RFQ đã phát hành về nháp để sửa. Chỉ khi chưa NCC nào gửi báo giá; phát hành lại thì kiểm tra thời hạn như lần đầu.</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Recall(int id, string? reason)
    {
        var r = await Db.Rfqs.Include(x => x.Vendors).FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.Open) return BadRequest();
        if (r.Vendors.Any(v => v.Responded)) TempData["Error"] = I18n.T("Đã có báo giá nên không thu hồi được. Gia hạn hoặc hủy RFQ.");
        else if (string.IsNullOrWhiteSpace(reason)) TempData["Error"] = I18n.T("Nhập lý do thu hồi.");
        else
        {
            r.Status = RfqStatus.Draft;
            Log(DocType.RFQ, id, "Thu hồi RFQ để sửa", reason.Trim());
            await Db.SaveChangesAsync();
            await VendorMail.RfqRecalledAsync((await LoadRfqAsync(id))!, reason.Trim(), Me);
            TempData["Success"] = I18n.T("Đã thu hồi {0}. Sửa xong thì phát hành lại và báo cho các nhà cung cấp được mời.", r.Number);
            return RedirectToAction(nameof(Edit), new { id });
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Người mua gửi lại thư mời cho một NCC (thư tự động đã gửi lúc phát hành)</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendInvitation(int id, int vendorId)
    {
        var r = await LoadRfqAsync(id);
        if (r == null) return NotFound();
        if (r.Status != RfqStatus.Open || r.Vendors.All(v => v.VendorId != vendorId)) return BadRequest();
        await VendorMail.RfqInvitedAsync(r, vendorId, Me);
        Log(DocType.RFQ, id, "Gửi lại email thư mời", r.Vendors.First(v => v.VendorId == vendorId).Vendor?.Name);
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã xếp email thư mời gửi {0}. Xem trạng thái ở khung Email gửi NCC.", r.Vendors.First(v => v.VendorId == vendorId).Vendor?.Name);
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<IActionResult> EditViewAsync(RfqCreateViewModel vm)
    {
        if (vm.Lines.Count == 0) vm.Lines.Add(new LineInput());
        if (vm.PurchaseRequestId.HasValue) vm.PurchaseRequest = await Db.PurchaseRequests.FindAsync(vm.PurchaseRequestId);
        if (vm.PackageId.HasValue) ViewBag.Package = await Packages.LoadAsync(Db, vm.PackageId.Value);
        await LoadVendorChoicesAsync(vm);
        await LoadItemsJsonAsync();
        return View("Create", vm);
    }

    /// <summary>Kiểm tra dùng chung cho tạo và sửa</summary>
    private async Task ValidateFormAsync(RfqCreateViewModel vm)
    {
        vm.Lines = CleanLines(vm.Lines);
        vm.VendorIds = vm.VendorIds.Distinct().ToList();
        if (vm.VendorIds.Count < Settings.MinVendorsPerRfq)
            ModelState.AddModelError(nameof(vm.VendorIds), I18n.T("Cần mời tối thiểu {0} nhà cung cấp để đảm bảo cạnh tranh.", Settings.MinVendorsPerRfq));
        if (vm.Deadline < DateTime.Today) ModelState.AddModelError(nameof(vm.Deadline), I18n.T("Hạn nộp báo giá không được ở quá khứ"));
        if (vm.EvaluationMethod == EvaluationMethod.WeightedScore && vm.PriceWeight + vm.TechnicalWeight + vm.DeliveryWeight != 100)
            ModelState.AddModelError(nameof(vm.PriceWeight), I18n.T("Tổng trọng số giá + kỹ thuật + tiến độ phải bằng 100%."));
        var invalid = await Db.Vendors.Where(v => vm.VendorIds.Contains(v.Id) && v.Status != VendorStatus.Approved).Select(v => v.Name).ToListAsync();
        if (invalid.Count > 0) ModelState.AddModelError(nameof(vm.VendorIds), I18n.T("NCC chưa được phê duyệt: ") + string.Join(", ", invalid));
    }
}
