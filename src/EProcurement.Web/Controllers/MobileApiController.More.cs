using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Các loại chứng từ tài chính – hợp đồng – kế hoạch chờ Giám đốc duyệt trên điện thoại.
/// Mỗi loại dùng lại action duyệt của web; vai trò và chức năng được kiểm ở đây vì bộ lọc MVC không chạy khi gọi trực tiếp.
/// </summary>
public partial class MobileApiController
{
    /// <summary>Loại chứng từ → chức năng để áp phân quyền (Thiết lập → Phân quyền)</summary>
    private static readonly Dictionary<string, string> MoreKinds = new()
    {
        ["po-change"] = "PurchaseOrders", ["payment"] = "Payments", ["invoice"] = "Invoices", ["bank-change"] = "VendorBankChanges", ["plan"] = "Plans",
        ["budget-transfer"] = "Budgets", ["contract-amendment"] = "Contracts", ["contract-settlement"] = "Contracts", ["contract-price"] = "Contracts"
    };

    /// <summary>Loại chứng từ của thông báo → khóa dùng trong ứng dụng; null = không mở được (vd. hợp đồng, đấu thầu cần biết giai đoạn)</summary>
    private static string? KindOf(DocType? t) => t switch
    {
        DocType.PR => "pr", DocType.PO => "po", DocType.RFQ => "rfq", DocType.DirectAward => "da", DocType.SelectionPlan => "selection-plan",
        DocType.Prequalification => "prequalification", DocType.StandardPriceList => "price-list", DocType.Payment => "payment", DocType.Invoice => "invoice",
        DocType.Plan => "plan", DocType.BankChange => "bank-change", DocType.BudgetTransfer => "budget-transfer", DocType.StockRequest => StockRequestKind, _ => null
    };

    private async Task<bool> MayDecideMoreAsync(string kind) =>
        MoreKinds.TryGetValue(kind, out var feature) && ApprovalRules.CanDecideOrders(User) && !await DeniedAsync(feature) && !await DeniedAsync("Approvals");

    /// <summary>Hồ sơ trên điện thoại có thể đi theo luồng duyệt cấu hình</summary>
    private static readonly Dictionary<string, DocType> FlowKinds = new()
        { ["payment"] = DocType.Payment, ["da"] = DocType.DirectAward, ["selection-plan"] = DocType.SelectionPlan, ["plan"] = DocType.Plan };

    /// <summary>Người dùng là người duyệt theo luồng của hồ sơ này (được mở và quyết định khi tới lượt)</summary>
    private async Task<bool> IsFlowApproverOfAsync(string kind, int id) =>
        FlowKinds.TryGetValue(kind, out var t) && !await DeniedAsync("Approvals") && await ApprovalFlowService.IsApproverOfAsync(_db, User, t, id);

    /// <summary>Đang chờ người dùng quyết định: luồng đang chạy thì theo bước hiện tại, không có luồng thì theo quyền mặc định</summary>
    private async Task<bool> FlowOrDefaultAsync(DocType type, int id, Func<Task<bool>> byDefault)
    {
        var flows = Service<ApprovalFlowService>();
        return await flows.IsRunningAsync(type, id) ? await flows.CanDecideAsync(User, type, id) : await byDefault();
    }

    /// <summary>Hồ sơ đang chờ duyệt cho danh sách: các hồ sơ có bước luồng đang chờ tôi, cộng (nếu có quyền mặc định) các hồ sơ không đi theo luồng</summary>
    private async Task<(List<int> Flow, bool Default)> PendingFlowAsync(DocType type, Func<Task<bool>> byDefault) =>
        (await Service<ApprovalFlowService>().PendingIdsAsync(User, type), await byDefault());

    private IQueryable<ApprovalTask> RunningTasks(DocType type) => _db.ApprovalTasks.Where(t => t.DocumentType == type && t.Status == ApprovalTaskStatus.Pending);

    /// <summary>Mở / duyệt hồ sơ trên điện thoại: theo quyền mặc định, hoặc là người duyệt theo luồng</summary>
    private async Task<bool> MayOpenMoreAsync(string kind, int id) => await MayDecideMoreAsync(kind) || await IsFlowApproverOfAsync(kind, id);

    private async Task AddMoreApprovalsAsync(List<object> items)
    {
        void Add(string type, int id, string number, string? title, string subtitle, decimal? amount, DateTime? date) =>
            items.Add(new { type, id, number, title = title ?? number, subtitle, amount, date, urgent = false });

        if (await MayDecideMoreAsync("po-change"))
            foreach (var c in await _db.PurchaseOrderChanges.AsNoTracking().Include(x => x.PurchaseOrder).ThenInclude(p => p!.Vendor).Where(x => x.Status == PoChangeStatus.Pending).OrderBy(x => x.RequestedAt).Take(PageSize).ToListAsync())
                Add("po-change", c.Id, $"{c.PurchaseOrder!.Number} · {c.Code}", c.PurchaseOrder.Vendor?.Name, I18n.T("Điều chỉnh đơn hàng"), c.NewTotal, c.RequestedAt);
        // đề nghị thanh toán: bước luồng đang chờ tôi; Giám đốc thấy thêm đề nghị không đi theo luồng
        var payFlow = await Service<ApprovalFlowService>().PendingIdsAsync(User, DocType.Payment);
        var payDefault = await MayDecideMoreAsync("payment");
        if (payDefault || payFlow.Count > 0)
            foreach (var p in await _db.Payments.AsNoTracking().Include(x => x.Vendor).Where(x => x.Status == PaymentStatus.Requested && x.RequestedById != Me
                    && (payFlow.Contains(x.Id) || (payDefault && !_db.ApprovalTasks.Any(t => t.DocumentType == DocType.Payment && t.DocumentId == x.Id && t.Status == ApprovalTaskStatus.Pending))))
                .OrderBy(x => x.RequestedAt).Take(PageSize).ToListAsync())
                Add("payment", p.Id, p.Number, p.Vendor?.Name, p.Type.GetDisplayName(), p.NetAmount, p.RequestedAt);
        if (await MayDecideMoreAsync("invoice"))
            foreach (var i in await _db.Invoices.AsNoTracking().Include(x => x.Vendor).Where(x => x.Status == InvoiceStatus.Exception).OrderBy(x => x.CreatedAt).Take(PageSize).ToListAsync())
                Add("invoice", i.Id, i.Number, i.Vendor?.Name, I18n.T("Hóa đơn lệch · {0} {1}", i.Series, i.InvoiceNo), i.Total, i.CreatedAt);
        if (await MayDecideMoreAsync("bank-change"))
            foreach (var c in await _db.VendorBankChanges.AsNoTracking().Include(x => x.Vendor).Where(x => x.Status == BankChangeStatus.Verified && x.RequestedById != Me && x.VerifiedById != Me).OrderBy(x => x.RequestedAt).Take(PageSize).ToListAsync())
                Add("bank-change", c.Id, $"NCC-{c.Id}", c.Vendor?.Name, I18n.T("Đổi tài khoản → {0}", c.NewBankName), null, c.RequestedAt);
        var (plFlow, plDefault) = await PendingFlowAsync(DocType.Plan, () => MayDecideMoreAsync("plan"));
        if (plDefault || plFlow.Count > 0)
            foreach (var p in await _db.ProcurementPlans.AsNoTracking().Include(x => x.Lines).Where(x => x.Status == PlanStatus.Submitted
                    && (plFlow.Contains(x.Id) || (plDefault && !RunningTasks(DocType.Plan).Any(t => t.DocumentId == x.Id)))).OrderBy(x => x.SubmittedAt).Take(PageSize).ToListAsync())
                Add("plan", p.Id, $"KH-{p.Year}-{p.Id}", I18n.T("Kế hoạch mua sắm {0} – {1}", p.Year, p.Department), I18n.T("{0} dòng", p.Lines.Count), p.Total, p.SubmittedAt);
        if (await MayDecideMoreAsync("budget-transfer"))
            foreach (var t in await _db.BudgetTransfers.AsNoTracking().Include(x => x.FromBudget).Include(x => x.ToBudget).Where(x => x.Status == BudgetTransferStatus.Requested && (x.RequestedById != Me || User.IsAdmin())).OrderBy(x => x.CreatedAt).Take(PageSize).ToListAsync())
                Add("budget-transfer", t.Id, t.Number, $"{t.FromBudget?.Department} → {t.ToBudget?.Department}", I18n.T("Chuyển ngân sách"), t.Amount, t.CreatedAt);
        if (await MayDecideMoreAsync("contract-amendment"))
            foreach (var a in await _db.ContractAmendments.AsNoTracking().Include(x => x.Contract).Where(x => x.Status == AmendmentStatus.Pending).OrderBy(x => x.CreatedAt).Take(PageSize).ToListAsync())
                Add("contract-amendment", a.Id, a.Number, a.Contract?.Title, I18n.T("Phụ lục hợp đồng {0}", a.Contract?.Number), a.ValueChange, a.CreatedAt);
        if (await MayDecideMoreAsync("contract-settlement"))
            foreach (var s in await _db.ContractSettlements.AsNoTracking().Include(x => x.Contract).Where(x => x.Status == SettlementStatus.Pending).OrderBy(x => x.CreatedAt).Take(PageSize).ToListAsync())
                Add("contract-settlement", s.Id, s.Number, s.Contract?.Title, I18n.T("Quyết toán hợp đồng {0}", s.Contract?.Number), s.FinalGross, s.CreatedAt);
        if (await MayDecideMoreAsync("contract-price"))
            foreach (var a in await _db.ContractPriceAdjustments.AsNoTracking().Include(x => x.Contract).Where(x => x.Status == SettlementStatus.Pending).OrderBy(x => x.CreatedAt).Take(PageSize).ToListAsync())
                Add("contract-price", a.Id, a.Number, a.Contract?.Title, I18n.T("Điều chỉnh giá · {0}", a.Period), a.Amount, a.CreatedAt);
    }

    private async Task<IActionResult> MoreDocument(string kind, int id)
    {
        var missing = NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") });
        switch (kind)
        {
            case "payment":
            {
                var p = await _db.Payments.AsNoTracking().Include(x => x.Vendor).Include(x => x.Invoice).Include(x => x.Contract).Include(x => x.RequestedBy).FirstOrDefaultAsync(x => x.Id == id);
                if (p == null) return missing;
                var can = p.Status == PaymentStatus.Requested && (p.RequestedById != Me || User.IsAdmin()) && await FlowOrDefaultAsync(DocType.Payment, id, () => MayDecideMoreAsync(kind));
                return await Summary(kind, DocType.Payment, id, p.Number, p.Vendor?.Name, p.Status.GetDisplayName(), p.NetAmount,
                    Fields(("Loại", p.Type.GetDisplayName()), ("Nhà cung cấp", p.Vendor?.Name), ("Hóa đơn", p.Invoice?.InvoiceNo), ("Hợp đồng", p.Contract?.Number),
                        ("Người đề nghị", p.RequestedBy?.FullName), ("Diễn giải", p.Note)),
                    new[]
                    {
                        Line("Số tiền đề nghị", "", p.Amount), p.PenaltyAmount != 0 ? Line("Phạt chậm giao", "trừ", p.PenaltyAmount) : null,
                        p.AdvanceDeduction != 0 ? Line("Khấu trừ tạm ứng", "trừ", p.AdvanceDeduction) : null, p.RetentionAmount != 0 ? Line("Giữ lại bảo hành", "trừ", p.RetentionAmount) : null,
                        p.CreditDeduction != 0 ? Line("Trừ hóa đơn ghi có", "trừ", p.CreditDeduction) : null, Line("Thực chi", "", p.NetAmount)
                    }.OfType<object>(),
                    can, p.RequestedById == Me && !User.IsAdmin() ? "Bạn là người đề nghị nên không tự duyệt được." : null, p.RequestedById == Me && !User.IsAdmin());
            }
            case "invoice":
            {
                var i = await _db.Invoices.AsNoTracking().Include(x => x.Vendor).Include(x => x.PurchaseOrder).FirstOrDefaultAsync(x => x.Id == id);
                if (i == null) return missing;
                return await Summary(kind, DocType.Invoice, id, i.Number, i.Vendor?.Name, i.Status.GetDisplayName(), i.Total,
                    Fields(("Số hóa đơn", $"{i.Series} {i.InvoiceNo}".Trim()), ("Ngày hóa đơn", i.InvoiceDate.ToString("dd/MM/yyyy")), ("Đơn mua hàng", i.PurchaseOrder?.Number),
                        ("Kết quả đối chiếu", i.MatchNote), ("Lý do xử lý", i.DecisionNote)),
                    new[] { Line("Tiền hàng", "", i.SubTotal), Line("Thuế GTGT", "", i.VatAmount), Line("Tổng thanh toán", "", i.Total) },
                    i.Status == InvoiceStatus.Exception);
            }
            case "bank-change":
            {
                var c = await _db.VendorBankChanges.AsNoTracking().Include(x => x.Vendor).Include(x => x.RequestedBy).Include(x => x.VerifiedBy).FirstOrDefaultAsync(x => x.Id == id);
                if (c == null) return missing;
                var self = c.RequestedById == Me || c.VerifiedById == Me;
                return await Summary(kind, DocType.BankChange, id, $"NCC-{c.Id}", c.Vendor?.Name, c.Status.GetDisplayName(), null,
                    Fields(("Nhà cung cấp", c.Vendor?.Name), ("Tài khoản hiện tại", $"{c.OldBankName} · {c.OldBankAccount}".Trim(' ', '·')), ("Tài khoản mới", $"{c.NewBankName} · {c.NewBankAccount}"),
                        ("Lý do", c.Reason), ("Người đề nghị", c.RequestedBy?.FullName), ("Người xác minh", c.VerifiedBy?.FullName), ("Kết quả gọi lại", c.VerifyNote)),
                    Array.Empty<object>(), c.Status == BankChangeStatus.Verified && !self,
                    c.DuplicateWarning ?? (self ? "Bạn là người đề nghị hoặc xác minh nên không duyệt được (phân tách nhiệm vụ)." : null), self);
            }
            case "plan":
            {
                var p = await _db.ProcurementPlans.AsNoTracking().Include(x => x.CreatedBy).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
                if (p == null) return missing;
                return await Summary(kind, DocType.Plan, id, $"KH-{p.Year}-{p.Id}", I18n.T("Kế hoạch mua sắm {0} – {1}", p.Year, p.Department), p.Status.GetDisplayName(), p.Total,
                    Fields(("Phòng ban", p.Department), ("Năm", p.Year.ToString()), ("Người lập", p.CreatedBy?.FullName), ("Ghi chú", p.Note)),
                    p.Lines.OrderBy(l => l.Quarter).ThenBy(l => l.Id).Select(l => Line(l.Description, I18n.T("Quý {0} · {1:0.##} {2} × {3} đ", l.Quarter, l.Quantity, l.Unit, l.EstimatedPrice.ToMoney()), l.Quantity * l.EstimatedPrice)),
                    p.Status == PlanStatus.Submitted && await FlowOrDefaultAsync(DocType.Plan, id, () => MayDecideMoreAsync(kind)));
            }
            case "budget-transfer":
            {
                var t = await _db.BudgetTransfers.AsNoTracking().Include(x => x.FromBudget).ThenInclude(b => b!.Category).Include(x => x.ToBudget).ThenInclude(b => b!.Category).Include(x => x.RequestedBy).FirstOrDefaultAsync(x => x.Id == id);
                if (t == null) return missing;
                var self = !BudgetTransferRules.CanDecide(t.RequestedById, Me, User.IsAdmin());
                return await Summary(kind, DocType.BudgetTransfer, id, t.Number, $"{t.FromBudget?.Department} → {t.ToBudget?.Department}", t.Status.GetDisplayName(), t.Amount,
                    Fields(("Từ", $"{t.FromBudget?.Department} · {t.FromBudget?.Category?.Name ?? I18n.T("Chung")} · {t.FromBudget?.Year}"), ("Đến", $"{t.ToBudget?.Department} · {t.ToBudget?.Category?.Name ?? I18n.T("Chung")} · {t.ToBudget?.Year}"),
                        ("Lý do", t.Reason), ("Người đề nghị", t.RequestedBy?.FullName)),
                    Array.Empty<object>(), t.Status == BudgetTransferStatus.Requested && !self, self ? "Người đề nghị không tự duyệt đề nghị của mình." : null, self);
            }
            case "contract-amendment":
            {
                var a = await _db.ContractAmendments.AsNoTracking().Include(x => x.Contract).ThenInclude(c => c!.Vendor).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
                if (a == null) return missing;
                return await Summary(kind, DocType.Contract, id, a.Number, a.Contract?.Title, a.Status.GetDisplayName(), a.ValueChange,
                    Fields(("Hợp đồng", a.Contract?.Number), ("Nhà cung cấp", a.Contract?.Vendor?.Name), ("Nội dung", a.Description), ("Giá trị hợp đồng hiện tại", a.Contract == null ? null : a.Contract.Value.ToMoney() + " đ"),
                        ("Gia hạn đến", a.NewEndDate?.ToString("dd/MM/yyyy"))),
                    a.Lines.Select(l => Line(l.Description, $"{l.OldQuantity:0.###} → {l.NewQuantity:0.###} {l.Unit}", l.Delta)),
                    a.Status == AmendmentStatus.Pending, historyDocId: a.ContractId);
            }
            case "po-change":
            {
                var c = await _db.PurchaseOrderChanges.AsNoTracking().Include(x => x.PurchaseOrder).ThenInclude(p => p!.Vendor).Include(x => x.RequestedBy).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
                if (c == null) return missing;
                var self = c.RequestedById == Me && !User.IsAdmin();
                return await Summary(kind, DocType.PO, id, $"{c.PurchaseOrder!.Number} · {c.Code}", c.PurchaseOrder.Vendor?.Name, c.Status.GetDisplayName(), c.NewTotal,
                    Fields(("Đơn mua hàng", c.PurchaseOrder.Number), ("Nhà cung cấp", c.PurchaseOrder.Vendor?.Name), ("Giá trị hiện tại", c.OldTotal.ToMoney() + " đ"), ("Giá trị sau điều chỉnh", c.NewTotal.ToMoney() + " đ"),
                        ("Ngày giao", c.OldDeliveryDate == c.NewDeliveryDate ? null : $"{c.OldDeliveryDate:dd/MM/yyyy} → {c.NewDeliveryDate:dd/MM/yyyy}"),
                        ("Địa điểm giao", c.OldDeliveryAddress == c.NewDeliveryAddress ? null : c.NewDeliveryAddress), ("Lý do", c.Reason), ("Cần duyệt vì", c.ApprovalReason), ("Người đề nghị", c.RequestedBy?.FullName)),
                    c.Lines.Where(l => l.Changed).Select(l => Line(l.Description, l.IsNew ? I18n.T("Thêm mới: {0} {1} × {2}", l.NewQuantity.ToQty(), l.Unit, l.NewPrice.ToMoney()) : $"{l.OldQuantity:0.###} × {l.OldPrice.ToMoney()} → {l.NewQuantity:0.###} × {l.NewPrice.ToMoney()} {l.Unit}", l.Delta)),
                    c.Status == PoChangeStatus.Pending && !self, self ? "Người đề nghị không tự duyệt đề nghị của mình." : null, self, historyDocId: c.PurchaseOrderId);
            }
            case "contract-settlement":
            {
                var s = await _db.ContractSettlements.AsNoTracking().Include(x => x.Contract).ThenInclude(c => c!.Vendor).FirstOrDefaultAsync(x => x.Id == id);
                if (s == null) return missing;
                return await Summary(kind, DocType.Contract, id, s.Number, s.Contract?.Title, s.Status.GetDisplayName(), s.FinalGross,
                    Fields(("Hợp đồng", s.Contract?.Number), ("Nhà cung cấp", s.Contract?.Vendor?.Name), ("Ngày quyết toán", s.SettlementDate.ToString("dd/MM/yyyy")), ("Ghi chú", s.Note)),
                    new[]
                    {
                        Line("Giá trị quyết toán (trước VAT)", "", s.FinalValue), Line("Giá trị quyết toán (gồm VAT)", "", s.FinalGross), Line("Điều chỉnh giá", "", s.PriceAdjustment),
                        Line("Phạt đã trừ", "trừ", s.PenaltyTotal), Line("Giảm trừ khác", s.OtherDeductionNote ?? "", s.OtherDeduction), Line("Đã thanh toán", "", s.PaidTotal),
                        Line("Giữ lại bảo hành", "", s.RetentionHeld), Line("Thanh toán thêm lúc quyết toán", "", s.PayNow)
                    },
                    s.Status == SettlementStatus.Pending, historyDocId: s.ContractId);
            }
            default:
            {
                var a = await _db.ContractPriceAdjustments.AsNoTracking().Include(x => x.Contract).ThenInclude(c => c!.Vendor).FirstOrDefaultAsync(x => x.Id == id);
                if (a == null) return missing;
                return await Summary("contract-price", DocType.Contract, id, a.Number, a.Contract?.Title, a.Status.GetDisplayName(), a.Amount,
                    Fields(("Hợp đồng", a.Contract?.Number), ("Nhà cung cấp", a.Contract?.Vendor?.Name), ("Kỳ điều chỉnh", a.Period), ("Hệ số", a.Factor.ToString("0.######")), ("Ghi chú", a.Note)),
                    Array.Empty<object>(), a.Status == SettlementStatus.Pending, historyDocId: a.ContractId);
            }
        }
    }

    private async Task<IActionResult> DecideMore(string kind, int id, MobileDecision m)
    {
        switch (kind)
        {
            case "payment": return await DecideOnWebAsync<PaymentsController>(DocType.Payment, id, m, c => c.Decide(id, m.Approve, m.Comment));
            case "invoice": return await DecideOnWebAsync<InvoicesController>(DocType.Invoice, id, m, c => c.Decide(id, m.Approve, m.Comment));
            case "bank-change": return await DecideOnWebAsync<VendorBankChangesController>(DocType.BankChange, id, m, c => c.Decide(id, m.Approve, m.Comment));
            case "plan": return await DecideOnWebAsync<PlansController>(DocType.Plan, id, m, c => c.Decide(id, m.Approve, m.Comment));
            case "budget-transfer": return await DecideTransferAsync(id, m);
            case "po-change":
            {
                var pid = await _db.PurchaseOrderChanges.Where(x => x.Id == id).Select(x => (int?)x.PurchaseOrderId).FirstOrDefaultAsync();
                return pid == null ? NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") }) : await DecideOnWebAsync<PurchaseOrdersController>(DocType.PO, pid.Value, m, c => c.DecideChange(pid.Value, id, m.Approve, m.Comment, null));
            }
            case "contract-amendment":
            {
                var cid = await _db.ContractAmendments.Where(x => x.Id == id).Select(x => (int?)x.ContractId).FirstOrDefaultAsync();
                return cid == null ? NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") }) : await DecideOnWebAsync<ContractsController>(DocType.Contract, cid.Value, m, c => c.DecideAmendment(cid.Value, id, m.Approve, m.Comment));
            }
            case "contract-settlement":
            {
                var cid = await _db.ContractSettlements.Where(x => x.Id == id).Select(x => (int?)x.ContractId).FirstOrDefaultAsync();
                return cid == null ? NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") }) : await DecideOnWebAsync<ContractsController>(DocType.Contract, cid.Value, m, c => c.DecideSettlement(cid.Value, id, m.Approve, m.Comment));
            }
            default:
            {
                var cid = await _db.ContractPriceAdjustments.Where(x => x.Id == id).Select(x => (int?)x.ContractId).FirstOrDefaultAsync();
                return cid == null ? NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") }) : await DecideOnWebAsync<ContractsController>(DocType.Contract, cid.Value, m, c => c.DecidePriceAdjustment(cid.Value, id, m.Approve, m.Comment));
            }
        }
    }

    /// <summary>Chuyển ngân sách không dùng chữ ký (giống web); action web tự ghi lịch sử và thông báo</summary>
    private async Task<IActionResult> DecideTransferAsync(int id, MobileDecision m)
    {
        var web = Raw<BudgetsController>();
        try { await web.DecideTransfer(id, m.Approve, m.Comment); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Đề nghị vừa được người khác xử lý – tải lại rồi thử lại."); }
        if (web.TempData["Error"] is string error) return Fail(400, error);
        return Ok(new { message = web.TempData["Success"] as string ?? I18n.T("Đã ghi nhận.") });
    }
}
