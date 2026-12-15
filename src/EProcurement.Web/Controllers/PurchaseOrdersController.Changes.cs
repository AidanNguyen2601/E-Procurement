using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Điều chỉnh đơn đã gửi NCC (có duyệt lại khi làm tăng nghĩa vụ) và đóng đơn khi NCC giao thiếu</summary>
public partial class PurchaseOrdersController
{
    private IActionResult ToDetails(int id, string? error = null) { if (error != null) TempData["Error"] = error; return RedirectToAction(nameof(Details), new { id }); }
    private static string? Clip(string? s, int max) { s = s?.Trim(); return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s; }
    private Task<PurchaseOrder?> TrackedPoAsync(int id) => Db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);
    private Task<bool> HasPendingChangeAsync(int poId) => Db.PurchaseOrderChanges.AnyAsync(c => c.PurchaseOrderId == poId && c.Status == PoChangeStatus.Pending);
    private async Task<int> NextRevisionAsync(int poId) => await Db.PurchaseOrderChanges.CountAsync(c => c.PurchaseOrderId == poId) + 1;

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Adjust(int id)
    {
        var po = await LoadPoAsync(id);
        if (po == null) return NotFound();
        if (!PoChangeRules.CanChange(po)) return ToDetails(id, I18n.T("Chỉ điều chỉnh đơn đã gửi NCC và chưa nhận đủ."));
        if (await HasPendingChangeAsync(id)) return ToDetails(id, I18n.T("Đơn đang có điều chỉnh chờ duyệt."));
        ViewBag.Invoiced = await InvoicedLinesAsync(id);
        return View(po);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Adjust(int id, DateTime? deliveryDate, string? deliveryAddress, string? reason, List<int> lineIds, List<decimal> quantities, List<decimal> prices)
    {
        var po = await TrackedPoAsync(id);
        if (po == null) return NotFound();
        IActionResult Back(string e) { TempData["Error"] = e; return RedirectToAction(nameof(Adjust), new { id }); }
        if (!PoChangeRules.CanChange(po)) return ToDetails(id, I18n.T("Chỉ điều chỉnh đơn đã gửi NCC và chưa nhận đủ."));
        if (await HasPendingChangeAsync(id)) return ToDetails(id, I18n.T("Đơn đang có điều chỉnh chờ duyệt."));
        if (Clip(reason, 1000) is not string why) return Back(I18n.T("Nhập lý do điều chỉnh."));
        if (!ModelState.IsValid || lineIds.Count != quantities.Count || lineIds.Count != prices.Count) return Back(I18n.T("Số liệu các dòng không hợp lệ."));

        var ch = PoChangeRules.Build(po, lineIds.Select((l, i) => new PoLineInput(l, quantities[i], prices[i])), deliveryDate ?? po.DeliveryDate, Clip(deliveryAddress, 300), why,
            await NextRevisionAsync(id), Me, DateTime.Now);
        var errors = await ProblemsAsync(po, ch);
        if (errors.Count > 0) return Back(string.Join(" ", errors));
        var (blocked, reasons) = await ReviewAsync(po, ch);
        if (blocked != null) return Back(blocked);

        Db.PurchaseOrderChanges.Add(ch);
        if (reasons.Count > 0 && !User.IsAdmin())
        {
            ch.ApprovalReason = Clip(string.Join("; ", reasons), 1000);
            await Db.SaveChangesAsync();
            Log(DocType.PO, id, $"Trình Giám đốc duyệt điều chỉnh {ch.Code}", $"{PoChangeRules.Summary(ch)}. Lý do: {why}");
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã trình Giám đốc duyệt điều chỉnh {0}. Đơn hàng giữ nguyên cho tới khi được duyệt.", ch.Code);
            return ToDetails(id);
        }
        await ApplyChangeAsync(po, ch, $"Điều chỉnh đơn hàng {ch.Code}", why);
        TempData["Success"] = I18n.T("Đã điều chỉnh {0}. Nhà cung cấp cần xác nhận lại đơn trên cổng.", po.Number);
        return ToDetails(id);
    }

    /// <summary>Giám đốc duyệt / không duyệt. <paramref name="id"/> là Id đơn hàng (chữ ký gắn với đơn), <paramref name="changeId"/> là phiếu đã xem.</summary>
    [Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director)]
    [HttpPost, ValidateAntiForgeryToken]
    [RequireSignature(DocType.PO)]
    public async Task<IActionResult> DecideChange(int id, int changeId, bool approve, string? comment, string? returnUrl)
    {
        var po = await TrackedPoAsync(id);
        var ch = await Db.PurchaseOrderChanges.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == changeId && c.PurchaseOrderId == id);
        if (po == null || ch == null) return NotFound();
        if (ch.Status != PoChangeStatus.Pending) return ToDetails(id, I18n.T("Điều chỉnh này đã được xử lý."));
        if (ch.RequestedById == Me && !User.IsAdmin()) return ToDetails(id, I18n.T("Người lập điều chỉnh không tự duyệt."));
        if (await ConflictBlockAsync(po.VendorId) is string cb) return ToDetails(id, cb);
        var note = Clip(comment, 1000);
        if (approve)
        {
            if (await SodGuardAsync(Sod.PoApprove, new int?[] { await Sod.PoCreatorAsync(Db, po.Id) }, I18n.T("người lập PO không được tự duyệt PO đó")) is string sod) return ToDetails(id, sod);
            if (!PoChangeRules.CanChange(po)) return ToDetails(id, I18n.T("Đơn hàng không còn ở trạng thái điều chỉnh được – trả lại phiếu."));
            // trong lúc chờ duyệt có thể đã nhận thêm hàng, có hóa đơn hoặc hợp đồng khung đã được đặt hết
            var errors = await ProblemsAsync(po, ch);
            if (errors.Count > 0) return ToDetails(id, I18n.T("Không duyệt được – số liệu đã thay đổi: ") + string.Join(" ", errors));
            var (blocked, _) = await ReviewAsync(po, ch);
            if (blocked != null) return ToDetails(id, blocked);
            ch.DecidedById = Me; ch.DecidedAt = DateTime.Now; ch.DecisionNote = note;
            await ApplyChangeAsync(po, ch, $"Giám đốc duyệt điều chỉnh {ch.Code}", note);
            TempData["Success"] = I18n.T("Đã duyệt điều chỉnh {0} của {1}.", ch.Code, po.Number);
        }
        else
        {
            if (note == null) return ToDetails(id, I18n.T("Nhập lý do không duyệt."));
            ch.Status = PoChangeStatus.Rejected; ch.DecidedById = Me; ch.DecidedAt = DateTime.Now; ch.DecisionNote = note;
            Log(DocType.PO, id, $"Giám đốc từ chối điều chỉnh {ch.Code}", note);
            await Db.SaveChangesAsync();
            TempData["Success"] = I18n.T("Đã từ chối điều chỉnh {0}. Đơn hàng giữ nguyên.", ch.Code);
        }
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : ToDetails(id);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> WithdrawChange(int id, int changeId)
    {
        var ch = await Db.PurchaseOrderChanges.FirstOrDefaultAsync(c => c.Id == changeId && c.PurchaseOrderId == id);
        if (ch == null) return NotFound();
        if (ch.Status != PoChangeStatus.Pending) return ToDetails(id, I18n.T("Điều chỉnh này đã được xử lý."));
        ch.Status = PoChangeStatus.Withdrawn; ch.DecidedById = Me; ch.DecidedAt = DateTime.Now;
        Log(DocType.PO, id, $"Rút điều chỉnh {ch.Code}");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã rút điều chỉnh {0}.", ch.Code);
        return ToDetails(id);
    }

    /// <summary>Đóng đơn nhận một phần khi NCC không giao nốt: số đặt hạ về số đã nhận, đơn kết thúc</summary>
    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseShort(int id, string? reason)
    {
        var po = await TrackedPoAsync(id);
        if (po == null) return NotFound();
        if (!PoChangeRules.CanCloseShort(po)) return ToDetails(id, I18n.T("Chỉ đóng đơn đã nhận một phần. Đơn chưa nhận hàng thì dùng chức năng hủy."));
        if (await HasPendingChangeAsync(id)) return ToDetails(id, I18n.T("Đơn đang có điều chỉnh chờ duyệt."));
        if (Clip(reason, 1000) is not string why) return ToDetails(id, I18n.T("Nhập lý do đóng đơn."));
        var ch = PoChangeRules.BuildCloseShort(po, why, await NextRevisionAsync(id), Me, DateTime.Now);
        Db.PurchaseOrderChanges.Add(ch);
        await ApplyChangeAsync(po, ch, "Đóng đơn – NCC giao thiếu", why);
        TempData["Success"] = I18n.T("Đã đóng {0} theo số đã nhận. Phần chưa giao không còn giữ ngân sách.", po.Number);
        return ToDetails(id);
    }

    private async Task ApplyChangeAsync(PurchaseOrder po, PurchaseOrderChange ch, string action, string? note)
    {
        PoChangeRules.Apply(po, ch, DateTime.Now);
        await Db.SaveChangesAsync();
        Log(DocType.PO, po.Id, action, PoChangeRules.Summary(ch) + (note == null ? "" : ". " + note));
        await PoLifecycle.CompleteUpstreamAsync(Db, po, ch.Kind == PoChangeKind.CloseShort ? "Đóng đơn giao thiếu" : "Nhận đủ hàng", (t, i, a) => Log(t, i, a));
        await Db.SaveChangesAsync();
    }

    private async Task<HashSet<int>> InvoicedLinesAsync(int poId) =>
        (await Db.InvoiceLines.Where(l => l.PurchaseOrderLine!.PurchaseOrderId == poId && l.Invoice!.Status != InvoiceStatus.Rejected).Select(l => l.PurchaseOrderLineId).Distinct().ToListAsync()).ToHashSet();

    private async Task<List<string>> ProblemsAsync(PurchaseOrder po, PurchaseOrderChange ch) => PoChangeRules.Validate(po, ch, await InvoicedLinesAsync(po.Id));

    /// <summary>Đối chiếu nguồn của đơn (hợp đồng, PO tham chiếu, tờ trình, ngân sách, hạn mức): lỗi chặn hẳn, hoặc danh sách lý do phải trình Giám đốc</summary>
    private async Task<(string? Blocked, List<string> Reasons)> ReviewAsync(PurchaseOrder po, PurchaseOrderChange ch)
    {
        var more = ch.Lines.Where(l => l.NewQuantity > l.OldQuantity).ToList();
        var byId = po.Lines.ToDictionary(l => l.Id);
        if (po.ContractId.HasValue && more.Count > 0)
        {
            var c = await Db.Contracts.Include(x => x.Lines).FirstAsync(x => x.Id == po.ContractId);
            if (c.Status != ContractStatus.Active) return (I18n.T("Hợp đồng {0} không còn hiệu lực nên không tăng được số lượng.", c.Number), new());
            var used = await Db.PurchaseOrders.Where(p => p.ContractId == c.Id && p.Id != po.Id && p.Status != PoStatus.Cancelled).SumAsync(p => (decimal?)p.SubTotal) ?? 0;
            if (used + PoChangeRules.SubTotalOf(ch) > c.Value) return (I18n.T("Vượt giá trị hợp đồng {0} – lập phụ lục trước.", c.Number), new());
            var avail = await OrderingController.AvailabilityAsync(Db, c);
            foreach (var l in more)
            {
                var pl = byId[l.PurchaseOrderLineId];
                var cl = c.Lines.FirstOrDefault(x => x.ItemId == pl.ItemId && x.Description == pl.Description);
                if (cl != null && l.NewQuantity - l.OldQuantity > avail[cl.Id].Available)
                    return (I18n.T("\"{0}\": vượt khối lượng còn lại của hợp đồng ({1}).", l.Description, avail[cl.Id].Available.ToQty()), new());
            }
        }
        if (po.Method == ProcurementMethod.DirectPurchase && po.ReferencePoId.HasValue && more.Count > 0)
        {
            var refPo = await Db.PurchaseOrders.AsNoTracking().Include(p => p.Lines).FirstAsync(p => p.Id == po.ReferencePoId);
            var cand = await ProcurementRules.BuildCandidateAsync(Db, refPo, Settings, excludePoId: po.Id);
            foreach (var g in ch.Lines.GroupBy(l => byId[l.PurchaseOrderLineId].ItemId).Where(g => g.Key.HasValue && g.Any(more.Contains)))
                if (g.Sum(l => l.NewQuantity) > cand.RemainingByItem.GetValueOrDefault(g.Key!.Value))
                    return (I18n.T("\"{0}\": vượt khối lượng được mua trực tiếp theo PO tham chiếu {1}.", g.First().Description, refPo.Number), new());
        }

        string? budget = null;
        if (po.PurchaseRequestId is int prId && !string.Equals(Settings.BudgetControl, "Off", StringComparison.OrdinalIgnoreCase) && ch.Lines.Sum(l => l.Delta) > 0)
        {
            budget = await HttpContext.RequestServices.GetRequiredService<BudgetService>()
                .IncreaseProblemAsync(prId, po.OrderDate.Year, ch.Lines.Select(l => (byId[l.PurchaseOrderLineId].ItemId, l.Delta)).ToList());
            if (budget != null && string.Equals(Settings.BudgetControl, "Block", StringComparison.OrdinalIgnoreCase))
                return (I18n.T("Không điều chỉnh được – vượt ngân sách: ") + budget, new());
        }
        var dept = po.PurchaseRequestId == null ? null : await Db.PurchaseRequests.Where(p => p.Id == po.PurchaseRequestId).Select(p => p.Department).FirstOrDefaultAsync();
        var award = po.DirectAwardId.HasValue ? await Db.DirectAwards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == po.DirectAwardId) : null;
        return (null, PoChangeRules.ApprovalReasons(po, ch, await Matrix.PoDirectorAsync(dept), award?.NegotiatedGrandTotal, budget, DateTime.Today));
    }
}
