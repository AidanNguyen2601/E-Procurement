using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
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
        if (!PoChangeRules.CanChange(po)) return ToDetails(id, I18n.T("Chỉ điều chỉnh đơn đã gửi NCC."));
        if (PoChangeRules.PriceOnly(po) && po.ContractId.HasValue) return ToDetails(id, I18n.T("Đơn theo hợp đồng đã nhận đủ: giá điều chỉnh bằng phụ lục hoặc điều chỉnh giá của hợp đồng."));
        if (await HasPendingChangeAsync(id)) return ToDetails(id, I18n.T("Đơn đang có điều chỉnh chờ duyệt."));
        ViewBag.Invoiced = await InvoicedLinesAsync(id);
        ViewBag.AddItems = System.Text.Json.JsonSerializer.Serialize(await AddableItemsAsync(po));
        return View(po);
    }

    /// <summary>Hàng được thêm vào đơn: theo hợp đồng – hạng mục của hợp đồng; mua trực tiếp – hàng của PO tham chiếu; còn lại – cả danh mục</summary>
    private async Task<List<object>> AddableItemsAsync(PurchaseOrder po)
    {
        if (po.ContractId.HasValue)
            return (await Db.ContractLines.AsNoTracking().Where(l => l.ContractId == po.ContractId && l.ItemId != null).OrderBy(l => l.SortOrder)
                .Select(l => new { id = l.ItemId, code = l.Item!.Code, name = l.Description, unit = l.Unit, price = l.UnitPrice }).ToListAsync()).Cast<object>().ToList();
        if (po.Method == ProcurementMethod.DirectPurchase && po.ReferencePoId.HasValue)
            return (await Db.PurchaseOrderLines.AsNoTracking().Where(l => l.PurchaseOrderId == po.ReferencePoId && l.ItemId != null).OrderBy(l => l.SortOrder)
                .Select(l => new { id = l.ItemId, code = l.Item!.Code, name = l.Description, unit = l.Unit, price = l.UnitPrice }).ToListAsync()).Cast<object>().ToList();
        return (await Db.Items.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.Code).Select(i => new { id = i.Id, code = i.Code, name = i.Name, unit = i.Unit, price = i.ReferencePrice }).ToListAsync()).Cast<object>().ToList();
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Adjust(int id, DateTime? deliveryDate, string? deliveryAddress, string? reason, List<int> lineIds, List<decimal> quantities, List<decimal> prices, List<LineInput>? lines = null)
    {
        var po = await TrackedPoAsync(id);
        if (po == null) return NotFound();
        IActionResult Back(string e) { TempData["Error"] = e; return RedirectToAction(nameof(Adjust), new { id }); }
        if (!PoChangeRules.CanChange(po)) return ToDetails(id, I18n.T("Chỉ điều chỉnh đơn đã gửi NCC."));
        if (await HasPendingChangeAsync(id)) return ToDetails(id, I18n.T("Đơn đang có điều chỉnh chờ duyệt."));
        if (Clip(reason, 1000) is not string why) return Back(I18n.T("Nhập lý do điều chỉnh."));
        if (!ModelState.IsValid || lineIds.Count != quantities.Count || lineIds.Count != prices.Count) return Back(I18n.T("Số liệu các dòng không hợp lệ."));

        var ch = PoChangeRules.Build(po, lineIds.Select((l, i) => new PoLineInput(l, quantities[i], prices[i])), deliveryDate ?? po.DeliveryDate, Clip(deliveryAddress, 300), why,
            await NextRevisionAsync(id), Me, DateTime.Now,
            (lines ?? new()).Where(l => l.ItemId.HasValue || !string.IsNullOrWhiteSpace(l.Description)).Select(l => new PoNewLine(l.ItemId, (l.Description ?? "").Trim(), Clip(l.Unit, 30), l.Quantity, l.Price)));
        var errors = PoChangeRules.Validate(po, ch);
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
        TempData["Success"] = po.NeedsReconfirm ? I18n.T("Đã điều chỉnh {0}. Nhà cung cấp cần xác nhận lại đơn trên cổng.", po.Number) : I18n.T("Đã điều chỉnh {0}.", po.Number);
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
            // trong lúc chờ duyệt có thể đã nhận thêm hàng hoặc hợp đồng khung đã được đặt hết
            var errors = PoChangeRules.Validate(po, ch);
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
        var before = po.Status;
        var repriced = ch.Lines.Where(l => !l.IsNew && l.NewPrice != l.OldPrice).ToList();
        PoChangeRules.Apply(po, ch, DateTime.Now);
        await Db.SaveChangesAsync();
        Log(DocType.PO, po.Id, action, PoChangeRules.Summary(ch) + (note == null ? "" : ". " + note));
        if (before != PoStatus.Received)
            await PoLifecycle.CompleteUpstreamAsync(Db, po, ch.Kind == PoChangeKind.CloseShort ? "Đóng đơn giao thiếu" : "Nhận đủ hàng", (t, i, a) => Log(t, i, a));
        if (repriced.Count > 0)
        {
            foreach (var (inv, ok) in await HttpContext.RequestServices.GetRequiredService<FinanceService>().RematchAsync(po, repriced.Any(l => l.NewPrice < l.OldPrice)))
                Log(DocType.Invoice, inv.Id, ok ? "Đối chiếu lại sau khi đơn đổi giá: khớp" : "Đối chiếu lại sau khi đơn đổi giá: lệch", inv.MatchNote);
            var gap = await PriceSettlement.LoadAsync(Db, po.Id);
            if (gap.Net != 0)
            {
                var vat = Math.Round(Math.Abs(gap.Net) * po.VatPercent / 100m, 0);
                Log(DocType.PO, po.Id, gap.Net > 0 ? "Chênh lệch giá: chờ hóa đơn điều chỉnh tăng của NCC" : "Chênh lệch giá: chờ hóa đơn ghi có của NCC", $"Tiền hàng {Math.Abs(gap.Net).ToMoney()} đ, thuế {vat.ToMoney()} đ");
                TempData["Info"] = gap.Net > 0 ? I18n.T("Hàng đã có hóa đơn giá cũ: nhà cung cấp cần xuất hóa đơn điều chỉnh tăng {0} đ (chưa VAT).", gap.Net.ToMoney())
                    : I18n.T("Hàng đã có hóa đơn giá cũ: nhà cung cấp cần xuất hóa đơn ghi có {0} đ (chưa VAT).", (-gap.Net).ToMoney());
            }
        }
        await Db.SaveChangesAsync();
        await VendorMail.OrderChangedAsync(po, PoChangeRules.Summary(ch), Me);
    }

    /// <summary>Tổng giá trị các đơn khác sinh từ cùng một RFQ, kể cả các RFQ mời bổ sung của nó (0 nếu chỉ có một đơn)</summary>
    private async Task<decimal> SplitSiblingsAsync(PurchaseOrder po)
    {
        if (po.RfqId is not int rfq) return 0;
        var family = await RfqRemainders.FamilyAsync(Db, rfq);
        return await Db.PurchaseOrders.Where(p => p.RfqId != null && family.Contains(p.RfqId.Value) && p.Id != po.Id && p.Status != PoStatus.Cancelled).SumAsync(p => (decimal?)p.Total) ?? 0;
    }

    private async Task<HashSet<int>> InvoicedLinesAsync(int poId) =>
        (await Db.InvoiceLines.Where(l => l.PurchaseOrderLine!.PurchaseOrderId == poId && l.Invoice!.Status != InvoiceStatus.Rejected).Select(l => l.PurchaseOrderLineId).Distinct().ToListAsync()).ToHashSet();


    /// <summary>Đối chiếu nguồn của đơn (hợp đồng, PO tham chiếu, tờ trình, ngân sách, hạn mức): lỗi chặn hẳn, hoặc danh sách lý do phải trình Giám đốc</summary>
    private async Task<(string? Blocked, List<string> Reasons)> ReviewAsync(PurchaseOrder po, PurchaseOrderChange ch)
    {
        var more = ch.Lines.Where(l => l.NewQuantity > l.OldQuantity).ToList();
        var added = ch.Lines.Where(l => l.IsNew).ToList();
        if (po.ContractId.HasValue && more.Count > 0)
        {
            var c = await Db.Contracts.Include(x => x.Lines).FirstAsync(x => x.Id == po.ContractId);
            if (c.Status != ContractStatus.Active) return (I18n.T("Hợp đồng {0} không còn hiệu lực nên không tăng được số lượng.", c.Number), new());
            var used = await Db.PurchaseOrders.Where(p => p.ContractId == c.Id && p.Id != po.Id && p.Status != PoStatus.Cancelled).SumAsync(p => (decimal?)p.SubTotal) ?? 0;
            if (used + PoChangeRules.SubTotalOf(ch) > c.Value) return (I18n.T("Vượt giá trị hợp đồng {0} – lập phụ lục trước.", c.Number), new());
            var avail = await OrderingController.AvailabilityAsync(Db, c);
            foreach (var l in more)
            {
                var cl = c.Lines.FirstOrDefault(x => x.ItemId == l.ItemId && x.Description == l.Description);
                if (l.IsNew && cl == null) return (I18n.T("\"{0}\" không có trong hợp đồng {1} – lập phụ lục hợp đồng trước.", l.Description, c.Number), new());
                if (l.IsNew && l.NewPrice != cl!.UnitPrice) return (I18n.T("\"{0}\": đơn giá phải đúng giá hợp đồng ({1}).", l.Description, cl.UnitPrice.ToMoney()), new());
                if (cl != null && l.NewQuantity - l.OldQuantity > avail[cl.Id].Available)
                    return (I18n.T("\"{0}\": vượt khối lượng còn lại của hợp đồng ({1}).", l.Description, avail[cl.Id].Available.ToQty()), new());
            }
        }
        if (po.Method == ProcurementMethod.DirectPurchase && po.ReferencePoId.HasValue && more.Count > 0)
        {
            var refPo = await Db.PurchaseOrders.AsNoTracking().Include(p => p.Lines).FirstAsync(p => p.Id == po.ReferencePoId);
            var cand = await ProcurementRules.BuildCandidateAsync(Db, refPo, Settings, excludePoId: po.Id);
            if (added.FirstOrDefault(l => l.ItemId == null || !cand.RemainingByItem.ContainsKey(l.ItemId.Value)) is { } alien)
                return (I18n.T("\"{0}\" không có trong PO tham chiếu {1}, không được mua trực tiếp.", alien.Description, refPo.Number), new());
            foreach (var g in ch.Lines.GroupBy(l => l.ItemId).Where(g => g.Key.HasValue && g.Any(more.Contains)))
                if (g.Sum(l => l.NewQuantity) > cand.RemainingByItem.GetValueOrDefault(g.Key!.Value))
                    return (I18n.T("\"{0}\": vượt khối lượng được mua trực tiếp theo PO tham chiếu {1}.", g.First().Description, refPo.Number), new());
        }

        string? budget = null;
        if (po.PurchaseRequestId is int prId && !string.Equals(Settings.BudgetControl, "Off", StringComparison.OrdinalIgnoreCase) && ch.Lines.Sum(l => l.Delta) > 0)
        {
            budget = await HttpContext.RequestServices.GetRequiredService<BudgetService>()
                .IncreaseProblemAsync(prId, po.OrderDate.Year, ch.Lines.Select(l => (l.ItemId, l.Delta)).ToList());
            if (budget != null && string.Equals(Settings.BudgetControl, "Block", StringComparison.OrdinalIgnoreCase))
                return (I18n.T("Không điều chỉnh được – vượt ngân sách: ") + budget, new());
        }
        var dept = po.PurchaseRequestId == null ? null : await Db.PurchaseRequests.Where(p => p.Id == po.PurchaseRequestId).Select(p => p.Department).FirstOrDefaultAsync();
        var award = po.DirectAwardId.HasValue ? await Db.DirectAwards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == po.DirectAwardId) : null;
        var reasons = PoChangeRules.ApprovalReasons(po, ch, await Matrix.PoDirectorAsync(dept), award?.NegotiatedGrandTotal, budget, DateTime.Today, await InvoicedLinesAsync(po.Id), await SplitSiblingsAsync(po));
        // mặt hàng thêm mới cũng phải đối chiếu bảng giá tiêu chuẩn như khi lập đơn
        if (added.Count > 0)
        {
            var std = await StandardPrices.CurrentAsync(Db, added.Where(l => l.ItemId.HasValue).Select(l => l.ItemId!.Value).Distinct().ToList(), DateTime.Today);
            reasons.AddRange(StandardPrices.Exceeding(added.Select(l => (l.ItemId, l.Description, l.NewPrice)), std).Select(o => $"{o.Description}: {o.Price.ToMoney()} vượt giá trần {o.Std.Ceiling.ToMoney()} ({o.Std.ListNumber})"));
        }
        return (null, reasons);
    }
}
