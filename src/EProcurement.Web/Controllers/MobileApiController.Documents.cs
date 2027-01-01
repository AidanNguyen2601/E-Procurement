using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Các hồ sơ lựa chọn NCC chờ Giám đốc duyệt: bản tóm tắt cho điện thoại và quyết định (gọi action của web)</summary>
public partial class MobileApiController
{
    private const string SummaryNote = "Đây là bản tóm tắt. Hồ sơ đầy đủ và tệp đính kèm xem trên web.";

    /// <summary>Loại hồ sơ → chức năng để áp phân quyền theo vai trò</summary>
    private static readonly Dictionary<string, string> OtherKinds = new()
    {
        ["rfq"] = "Rfqs", ["da"] = "DirectAwards", ["tender-plan"] = "Tenders", ["tender-result"] = "Tenders",
        ["selection-plan"] = "SelectionPlans", ["prequalification"] = "Prequalifications", ["price-list"] = "StandardPrices"
    };

    private async Task<bool> MayDecideOtherAsync(string kind) =>
        OtherKinds.TryGetValue(kind, out var feature) && ApprovalRules.CanDecideOrders(User) && !await DeniedAsync(feature) && !await DeniedAsync("Approvals");

    /// <summary>Hồ sơ đang chờ duyệt, cho danh sách "Chờ duyệt"</summary>
    private async Task AddOtherApprovalsAsync(List<object> items)
    {
        void Add(string type, int id, string number, string? title, string subtitle, decimal? amount, DateTime? date) =>
            items.Add(new { type, id, number, title = title ?? number, subtitle, amount, date, urgent = false });

        if (await MayDecideOtherAsync("rfq"))
            foreach (var r in await _db.Rfqs.AsNoTracking().Include(x => x.Awards).ThenInclude(a => a.Vendor).Include(x => x.ProposedVendor).Include(x => x.Vendors).Where(x => x.Status == RfqStatus.PendingApproval).OrderBy(x => x.CreatedAt).Take(PageSize).ToListAsync())
                Add("rfq", r.Id, r.Number, r.Title, I18n.T("Kết quả chào hàng · đề xuất {0}", r.PickedNames), r.PickedSubTotal, r.CreatedAt);
        // tờ trình chỉ định, KHLCNT: bước luồng đang chờ tôi; người có quyền mặc định thấy thêm hồ sơ không đi theo luồng
        var (daFlow, daDefault) = await PendingFlowAsync(DocType.DirectAward, () => MayDecideOtherAsync("da"));
        if (daDefault || daFlow.Count > 0)
            foreach (var d in await _db.DirectAwards.AsNoTracking().Include(x => x.Vendor).Where(x => x.Status == DirectAwardStatus.PendingApproval && (x.BuyerId != Me || User.IsAdmin())
                    && (daFlow.Contains(x.Id) || (daDefault && !RunningTasks(DocType.DirectAward).Any(t => t.DocumentId == x.Id)))).OrderBy(x => x.SubmittedAt).Take(PageSize).ToListAsync())
                Add("da", d.Id, d.Number, d.Title, I18n.T("Chỉ định thầu · {0}", d.Vendor?.Name), d.NegotiatedTotal, d.SubmittedAt);
        if (await MayDecideOtherAsync("tender-plan"))
            foreach (var t in await _db.Tenders.AsNoTracking().Include(x => x.AwardedVendor).Where(x => x.Status == TenderStatus.PendingPlanApproval || x.Status == TenderStatus.PendingResultApproval).OrderBy(x => x.CreatedAt).Take(PageSize).ToListAsync())
            {
                var plan = t.Status == TenderStatus.PendingPlanApproval;
                Add(plan ? "tender-plan" : "tender-result", t.Id, t.Number, t.Title, plan ? I18n.T("Kế hoạch & hồ sơ mời thầu") : I18n.T("Kết quả đấu thầu · {0}", t.AwardedVendor?.Name), plan ? t.PackageBudget : t.AwardPrice, t.CreatedAt);
            }
        var (spFlow, spDefault) = await PendingFlowAsync(DocType.SelectionPlan, () => MayDecideOtherAsync("selection-plan"));
        if (spDefault || spFlow.Count > 0)
            foreach (var p in await _db.SelectionPlans.AsNoTracking().Include(x => x.Packages).Where(x => x.Status == SelectionPlanStatus.Submitted && (x.CreatedById != Me || User.IsAdmin())
                    && (spFlow.Contains(x.Id) || (spDefault && !RunningTasks(DocType.SelectionPlan).Any(t => t.DocumentId == x.Id)))).OrderBy(x => x.SubmittedAt).Take(PageSize).ToListAsync())
                Add("selection-plan", p.Id, p.Number, p.Title, I18n.T("Kế hoạch lựa chọn nhà thầu · {0} gói", p.Packages.Count), p.Packages.Sum(x => x.Budget), p.SubmittedAt);
        if (await MayDecideOtherAsync("prequalification"))
            foreach (var p in await _db.Prequalifications.AsNoTracking().Include(x => x.Category).Include(x => x.Applications).Where(x => x.Status == PrequalificationStatus.PendingApproval).OrderBy(x => x.Id).Take(PageSize).ToListAsync())
                Add("prequalification", p.Id, p.Number, p.Category?.Name, I18n.T("Danh sách ngắn · {0} hồ sơ", p.Applications.Count), null, null);
        if (await MayDecideOtherAsync("price-list"))
            foreach (var l in await _db.StandardPriceLists.AsNoTracking().Include(x => x.Lines).Where(x => x.Status == StandardPriceStatus.Submitted).OrderBy(x => x.SubmittedAt).Take(PageSize).ToListAsync())
                Add("price-list", l.Id, l.Number, I18n.T("Bảng giá tiêu chuẩn"), I18n.T("{0} mặt hàng · hiệu lực từ {1:dd/MM/yyyy}", l.Lines.Count, l.EffectiveFrom), null, l.SubmittedAt);
    }

    private static object Line(string? description, string detail, decimal? amount) => new { description = description == null ? null : I18n.T(description), detail = I18n.T(detail), amount };

    private async Task<IActionResult> Summary(string type, DocType docType, int id, string number, string? title, string status, decimal? amount,
        IEnumerable<object> fields, IEnumerable<object> lines, bool canDecide, string? warning = null, bool warningBlocks = false, int? historyDocId = null) =>
        Ok(new
        {
            type, id, number, title, status, amount, fields, lines, history = await HistoryAsync(docType, historyDocId ?? id), canDecide, warning = warning == null ? null : I18n.T(warning), warningBlocks, note = I18n.T(SummaryNote),
            needsSignature = _settings.RequireSignature && docType != DocType.BudgetTransfer
        });

    [HttpGet("documents/{kind}/{id:int}")]
    public async Task<IActionResult> Document(string kind, int id)
    {
        if (kind == StockRequestKind) return await StockRequestDocumentAsync(id);
        if (MoreKinds.ContainsKey(kind)) return await MayOpenMoreAsync(kind, id) ? await MoreDocument(kind, id) : Forbid(MobileAuthHandler.SchemeName);
        if (!await MayDecideOtherAsync(kind) && !await IsFlowApproverOfAsync(kind, id)) return Forbid(MobileAuthHandler.SchemeName);
        var missing = NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") });
        switch (kind)
        {
            case "rfq":
            {
                var r = await _db.Rfqs.AsNoTracking().Include(x => x.Buyer).Include(x => x.ProposedVendor).Include(x => x.PurchaseRequest).Include(x => x.Vendors).ThenInclude(v => v.Vendor)
                    .Include(x => x.Lines).Include(x => x.Awards).ThenInclude(a => a.Vendor).AsSplitQuery().Where(x => x.Id == id).OrderBy(x => x.Id).FirstOrDefaultAsync();
                if (r == null) return missing;
                // chỉ công khai giá khi đã mở báo giá (trạng thái chờ duyệt trở đi)
                var priced = r.Status is RfqStatus.PendingApproval or RfqStatus.Awarded;
                return await Summary(kind, DocType.RFQ, id, r.Number, r.Title, r.Status.GetDisplayName(), priced ? r.PickedSubTotal : null,
                    Fields(("NCC đề xuất", r.PickedNames), ("Phương pháp", r.EvaluationMethod.GetDisplayName()), ("Lý do đề xuất", r.ResultApprovalReason),
                        ("Từ đề nghị", r.PurchaseRequest?.Number), ("Người phụ trách", r.Buyer?.FullName)),
                    r.IsSplitAward && priced
                        // chia kết quả: người duyệt phải thấy giao gì, cho ai, giá nào
                        ? r.ShownAwards.OrderBy(a => r.Lines.FirstOrDefault(l => l.Id == a.RfqLineId)?.SortOrder).ThenByDescending(a => a.Amount)
                            .Select(a => { var l = r.Lines.First(x => x.Id == a.RfqLineId); return Line(l.Description, $"{a.Vendor?.Name}: {a.Quantity:0.###} {l.Unit} × {a.UnitPrice.ToMoney()} đ", a.Amount); })
                        : r.Vendors.Where(v => v.Responded).OrderBy(v => v.TotalAmount).Select(v => Line(v.Vendor?.Name, v.VendorId == r.ProposedVendorId ? "Được đề xuất" : "Báo giá hợp lệ đã nhận", priced ? v.TotalAmount : null)),
                    r.Status == RfqStatus.PendingApproval);
            }
            case "da":
            {
                var d = await _db.DirectAwards.AsNoTracking().Include(x => x.Vendor).Include(x => x.Buyer).Include(x => x.PurchaseRequest).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
                if (d == null) return missing;
                return await Summary(kind, DocType.DirectAward, id, d.Number, d.Title, d.Status.GetDisplayName(), d.NegotiatedTotal,
                    Fields(("Nhà cung cấp", d.Vendor?.Name), ("Căn cứ", d.Reason.GetDisplayName()), ("Thuyết minh", d.Justification), ("Giá chào", d.ProposedTotal.ToMoney() + " đ"),
                        ("Giảm sau thương thảo", $"{d.SavingPercent:0.#}%"), ("Từ đề nghị", d.PurchaseRequest?.Number), ("Người lập", d.Buyer?.FullName)),
                    d.Lines.OrderBy(l => l.SortOrder).Select(l => Line(l.Description, $"{l.Quantity:0.###} {l.Unit} × {l.NegotiatedPrice.ToMoney()} đ", l.Quantity * l.NegotiatedPrice)),
                    d.Status == DirectAwardStatus.PendingApproval && (d.BuyerId != Me || User.IsAdmin()) && await FlowOrDefaultAsync(DocType.DirectAward, id, () => MayDecideOtherAsync(kind)), d.SplitWarning);
            }
            case "tender-plan":
            {
                var t = await _db.Tenders.AsNoTracking().Include(x => x.Buyer).Include(x => x.Committee).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
                if (t == null) return missing;
                return await Summary(kind, DocType.Tender, id, t.Number, t.Title, t.Status.GetDisplayName(), t.PackageBudget,
                    Fields(("Phương thức", t.EnvelopeMethod.GetDisplayName()), ("Đánh giá", t.EvaluationMethod.GetDisplayName()), ("Đóng thầu", t.ClosingAt.ToString("dd/MM/yyyy HH:mm")),
                        ("Tổ chuyên gia", I18n.T("{0} thành viên", t.Committee.Count)), ("Bên mời thầu", t.Buyer?.FullName)),
                    t.Lines.OrderBy(l => l.SortOrder).Select(l => Line(l.Description, $"{l.Quantity:0.###} {l.Unit} × {l.EstimatedPrice.ToMoney()} đ", l.Quantity * l.EstimatedPrice)),
                    t.Status == TenderStatus.PendingPlanApproval);
            }
            case "tender-result":
            {
                var t = await _db.Tenders.AsNoTracking().Include(x => x.AwardedVendor).Include(x => x.Appraisals).ThenInclude(a => a.Appraiser)
                    .Include(x => x.Negotiations).FirstOrDefaultAsync(x => x.Id == id);
                if (t == null) return missing;
                var pending = t.Status == TenderStatus.PendingResultApproval;
                var visible = pending || t.Status == TenderStatus.Awarded;
                var bidders = await _db.TenderBidders.AsNoTracking().Include(b => b.Vendor).Where(b => b.TenderId == id && b.Submitted).ToListAsync();
                var appraisal = TenderEvaluation.CurrentAppraisal(t.Appraisals);
                var blocker = pending ? TenderEvaluation.ApprovalBlocker(t, _settings.TenderAppraisalRequired) : null;
                return await Summary(kind, DocType.Tender, id, t.Number, t.Title, t.Status.GetDisplayName(), visible ? t.AwardPrice : null,
                    Fields(("Nhà thầu đề xuất", visible ? t.AwardedVendor?.Name : null), ("Lý do đề xuất", visible ? t.AwardReason : null), ("Giá gói thầu", t.PackageBudget.ToMoney() + " đ"),
                        ("Thẩm định", appraisal?.CompletedAt == null ? null : I18n.T(appraisal.Agree == true ? "Thống nhất" : "Không thống nhất") + " – " + appraisal.Appraiser?.FullName),
                        ("Nội dung thẩm định", appraisal?.CompletedAt == null ? null : appraisal.Content), ("Kiến nghị", appraisal?.CompletedAt == null ? null : appraisal.Recommendation)),
                    t.Negotiations.Where(n => !n.IsVoid).OrderBy(n => n.Rank).Select(n => Line(bidders.FirstOrDefault(b => b.Id == n.TenderBidderId)?.Vendor?.Name,
                        I18n.T(n.Success ? "Đàm phán hạng {0}: thành công" : "Đàm phán hạng {0}: không thành công", n.Rank), visible ? n.NegotiatedPrice : null)),
                    pending, blocker, blocker != null);
            }
            case "selection-plan":
            {
                var p = await _db.SelectionPlans.AsNoTracking().Include(x => x.CreatedBy).Include(x => x.Packages).FirstOrDefaultAsync(x => x.Id == id);
                if (p == null) return missing;
                return await Summary(kind, DocType.SelectionPlan, id, p.Number, p.Title, p.Status.GetDisplayName(), p.Packages.Sum(x => x.Budget),
                    Fields(("Người lập", p.CreatedBy?.FullName), ("Số gói", p.Packages.Count.ToString())),
                    p.Packages.OrderBy(x => x.Id).Select(x => Line($"{x.Number} – {x.Title}", x.Method.GetDisplayName(), x.Budget)),
                    p.Status == SelectionPlanStatus.Submitted && (p.CreatedById != Me || User.IsAdmin()) && await FlowOrDefaultAsync(DocType.SelectionPlan, id, () => MayDecideOtherAsync(kind)));
            }
            case "prequalification":
            {
                var p = await _db.Prequalifications.AsNoTracking().Include(x => x.Category).Include(x => x.Applications).ThenInclude(a => a.Vendor).FirstOrDefaultAsync(x => x.Id == id);
                if (p == null) return missing;
                return await Summary(kind, DocType.Prequalification, id, p.Number, p.Category?.Name, p.Status.GetDisplayName(), null,
                    Fields(("Nhóm hàng", p.Category?.Name), ("Điểm đạt tối thiểu", p.MinScore.ToString("0.##")), ("Hiệu lực", I18n.T("{0} tháng", p.ValidityMonths))),
                    p.Applications.OrderByDescending(a => a.TotalScore).Select(a => Line(a.Vendor?.Name, I18n.T("{0} · {1:0.##} điểm", a.Status.GetDisplayName(), a.TotalScore), null)),
                    p.Status == PrequalificationStatus.PendingApproval);
            }
            default:
            {
                var l = await _db.StandardPriceLists.AsNoTracking().Include(x => x.CreatedBy).Include(x => x.Lines).ThenInclude(x => x.Item).FirstOrDefaultAsync(x => x.Id == id);
                if (l == null) return missing;
                return await Summary("price-list", DocType.StandardPriceList, id, l.Number, I18n.T("Bảng giá tiêu chuẩn"), l.Status.GetDisplayName(), null,
                    Fields(("Người lập", l.CreatedBy?.FullName), ("Hiệu lực từ", l.EffectiveFrom.ToString("dd/MM/yyyy")), ("Đến", l.EffectiveTo?.ToString("dd/MM/yyyy"))),
                    l.Lines.OrderBy(x => x.Item?.Code).Select(x => Line(x.Item?.Name, I18n.T("{0} · giá trần {1} đ", x.Item?.Code, x.CeilingPrice.ToMoney()), x.StandardPrice)),
                    l.Status == StandardPriceStatus.Submitted);
            }
        }
    }

    [HttpPost("documents/{kind}/{id:int}/decision")]
    public async Task<IActionResult> DecideDocument(string kind, int id, MobileDecision m)
    {
        if (kind == StockRequestKind) return await DecideStockRequestAsync(id, m);
        if (MoreKinds.ContainsKey(kind)) return await MayOpenMoreAsync(kind, id) ? await DecideMore(kind, id, m) : Forbid(MobileAuthHandler.SchemeName);
        if (!await MayDecideOtherAsync(kind) && !await IsFlowApproverOfAsync(kind, id)) return Forbid(MobileAuthHandler.SchemeName);
        return kind switch
        {
            "rfq" => await DecideOnWebAsync<RfqsController>(DocType.RFQ, id, m, c => c.DecideResult(id, m.Approve, m.Comment, null)),
            "da" => await DecideOnWebAsync<DirectAwardsController>(DocType.DirectAward, id, m, c => c.Decide(id, m.Approve, m.Comment, null)),
            "tender-plan" => await DecideOnWebAsync<TendersController>(DocType.Tender, id, m, c => c.DecidePlan(id, m.Approve, m.Comment, null)),
            "tender-result" => await DecideOnWebAsync<TendersController>(DocType.Tender, id, m, c => c.DecideResult(id, m.Approve, m.Comment, null)),
            "selection-plan" => await DecideOnWebAsync<SelectionPlansController>(DocType.SelectionPlan, id, m, c => c.Decide(id, m.Approve, m.Comment, null)),
            "prequalification" => await DecideOnWebAsync<PrequalificationsController>(DocType.Prequalification, id, m, c => c.Decide(id, m.Approve, m.Comment)),
            _ => await DecideOnWebAsync<StandardPricesController>(DocType.StandardPriceList, id, m, c => c.Decide(id, m.Approve, m.Comment))
        };
    }
}
