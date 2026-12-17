using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Tình hình sử dụng một dòng ngân sách</summary>
public class BudgetStatus
{
    public Budget Budget { get; init; } = null!;
    /// <summary>Đã đặt hàng: dòng PO (trước VAT) đã duyệt / đang thực hiện, theo phòng ban của PR</summary>
    public decimal Ordered { get; set; }
    /// <summary>Giữ chỗ: phần dự toán của PR đã duyệt chưa lập PO</summary>
    public decimal Reserved { get; set; }
    /// <summary>PR đang chờ duyệt (chưa trừ vào ngân sách, chỉ để tham khảo)</summary>
    public decimal Pending { get; set; }
    /// <summary>Cam kết: nghĩa vụ thanh toán chưa chi trong năm của hợp đồng đang hiệu lực thuộc phòng ban (trước VAT) – dự báo, chưa trừ vào Used</summary>
    public decimal Committed { get; set; }
    public decimal AvailableAfterCommitments => BudgetTransferRules.AvailableAfterCommitments(Budget.Amount, Ordered, Reserved, Committed);
    /// <summary>Hàng xuất kho cho phòng ban trong năm, theo giá vốn (khi bật StockIssuesUseBudget)</summary>
    public decimal Issued { get; set; }
    public decimal Used => Ordered + Reserved + Issued;
    public decimal Available => Budget.Amount - Used;
    public decimal UsedPercent => Budget.Amount == 0 ? (Used > 0 ? 100 : 0) : Math.Round(Used * 100 / Budget.Amount, 1);
    public string Pool => Budget.Department + " · " + (Budget.Category?.Name ?? "Tất cả nhóm hàng");
}

/// <summary>Kết quả kiểm tra một PR với ngân sách (theo từng dòng ngân sách mà PR sử dụng)</summary>
public class BudgetCheckLine
{
    public string Pool { get; init; } = "";
    public BudgetStatus? Status { get; init; }
    /// <summary>Giá trị PR rơi vào dòng ngân sách này</summary>
    public decimal Request { get; init; }
    public decimal? AvailableBefore => Status?.Available;
    public decimal? AvailableAfter => Status == null ? null : Status.Available - Request;
    public bool NoBudget => Status == null;
    public bool Over => Status != null && Request > Status.Available;
}

public class BudgetCheck
{
    public int Year { get; init; }
    /// <summary>Năm đã lập ngân sách (chưa có dòng ngân sách nào cho năm → không kiểm soát)</summary>
    public bool Active { get; init; }
    public List<BudgetCheckLine> Lines { get; init; } = new();
    public bool AnyOver => Lines.Any(l => l.Over);
    public bool AnyMissing => Lines.Any(l => l.NoBudget);
    public bool Ok => !AnyOver && !AnyMissing;
}

/// <summary>
/// Kiểm soát ngân sách theo phòng ban × nhóm hàng × năm (trước VAT).
/// Mỗi dòng hàng được phân bổ vào ngân sách đúng nhóm hàng của phòng ban; không có thì vào ngân sách "tất cả nhóm hàng" của phòng ban.
/// Sử dụng = đã đặt hàng (PO) + giữ chỗ (PR đã duyệt chưa đặt hàng). PR thuộc gói thầu hợp đồng khung không giữ chỗ
/// (các đợt đặt hàng có PR riêng của từng phòng ban).
/// </summary>
public class BudgetService
{
    private readonly EProcDbContext _db;
    private readonly bool _stock;
    public BudgetService(EProcDbContext db, Microsoft.Extensions.Options.IOptions<ProcurementSettings>? settings = null) { _db = db; _stock = settings?.Value.StockIssuesUseBudget == true; }

    private static readonly PrStatus[] Reserving = { PrStatus.Approved, PrStatus.Processing };
    private static readonly PrStatus[] Waiting = { PrStatus.Submitted, PrStatus.PendingDirector, PrStatus.InApproval };

    public async Task<List<BudgetStatus>> StatusAsync(int year, int? excludePrId = null, int? excludeStockRequestId = null)
    {
        var budgets = await _db.Budgets.AsNoTracking().Include(b => b.Category).Where(b => b.Year == year).ToListAsync();
        var result = budgets.Select(b => new BudgetStatus { Budget = b }).ToList();
        if (result.Count == 0) return result;
        BudgetStatus? PoolOf(string dept, int? cat) =>
            result.FirstOrDefault(s => s.Budget.Department == dept && cat != null && s.Budget.CategoryId == cat)
            ?? result.FirstOrDefault(s => s.Budget.Department == dept && s.Budget.CategoryId == null);

        // Đã đặt hàng
        var poLines = await _db.PurchaseOrderLines.AsNoTracking()
            .Where(l => l.PurchaseOrder!.Status != PoStatus.Draft && l.PurchaseOrder.Status != PoStatus.Cancelled
                        && l.PurchaseOrder.OrderDate.Year == year && l.PurchaseOrder.PurchaseRequestId != null && l.PurchaseOrder.PurchaseRequestId != excludePrId)
            .Select(l => new { Dept = l.PurchaseOrder!.PurchaseRequest!.Department, Cat = l.Item != null ? l.Item.CategoryId : null, l.Amount })
            .ToListAsync();
        foreach (var l in poLines) { var p = PoolOf(l.Dept, l.Cat); if (p != null) p.Ordered += l.Amount; }

        // Giữ chỗ + chờ duyệt
        var framework = await _db.Contracts.Where(c => c.IsFramework && c.TenderId != null).Select(c => c.Tender!.PurchaseRequestId).ToListAsync();
        var prLines = await _db.PurchaseRequestLines.AsNoTracking()
            .Where(l => l.PurchaseRequest!.RequestDate.Year == year && l.PurchaseRequestId != excludePrId
                        && (Reserving.Contains(l.PurchaseRequest.Status) || Waiting.Contains(l.PurchaseRequest.Status))
                        && !framework.Contains(l.PurchaseRequestId))
            .Select(l => new { l.PurchaseRequestId, l.PurchaseRequest!.Department, l.PurchaseRequest.Status, Cat = l.Item != null ? l.Item.CategoryId : null, l.Amount })
            .ToListAsync();
        var prIds = prLines.Where(l => Reserving.Contains(l.Status)).Select(l => l.PurchaseRequestId).Distinct().ToList();
        var orderedByPr = (await _db.PurchaseOrderLines.AsNoTracking()
                .Where(l => l.PurchaseOrder!.PurchaseRequestId != null && prIds.Contains(l.PurchaseOrder.PurchaseRequestId.Value)
                            && l.PurchaseOrder.Status != PoStatus.Draft && l.PurchaseOrder.Status != PoStatus.Cancelled)
                .Select(l => new { Pr = l.PurchaseOrder!.PurchaseRequestId!.Value, Cat = l.Item != null ? l.Item.CategoryId : null, l.Amount }).ToListAsync())
            .GroupBy(x => (x.Pr, x.Cat)).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        foreach (var g in prLines.GroupBy(l => (l.PurchaseRequestId, l.Department, l.Status, l.Cat)))
        {
            var p = PoolOf(g.Key.Department, g.Key.Cat);
            if (p == null) continue;
            var amount = g.Sum(x => x.Amount);
            if (Waiting.Contains(g.Key.Status)) p.Pending += amount;
            else p.Reserved += Math.Max(0, amount - orderedByPr.GetValueOrDefault((g.Key.PurchaseRequestId, g.Key.Cat)));
        }

        // Cam kết hợp đồng: các đợt thanh toán chưa chi đến hạn trong năm của hợp đồng đang hiệu lực (phòng ban lấy từ PR của gói thầu)
        var ms = await _db.ContractMilestones.AsNoTracking()
            .Where(m => m.Contract!.Status == ContractStatus.Active && m.Contract.TenderId != null
                        && ((m.DueDate != null && m.DueDate.Value.Year == year) || (m.DueDate == null && m.Contract.EndDate.Year == year)))
            .Select(m => new { m.Id, m.Amount, m.Contract!.VatPercent, Dept = m.Contract.Tender!.PurchaseRequest!.Department }).ToListAsync();
        var msIds = ms.Select(m => m.Id).ToList();
        var paidMs = (await _db.Payments.AsNoTracking().Where(p => p.MilestoneId != null && msIds.Contains(p.MilestoneId.Value) && p.Status != PaymentStatus.Rejected).Select(p => p.MilestoneId!.Value).ToListAsync()).ToHashSet();
        foreach (var m in ms) { var p = PoolOf(m.Dept, null); if (p != null) p.Committed += BudgetTransferRules.OpenCommitment(m.Amount, m.VatPercent, paidMs.Contains(m.Id)); }
        if (_stock) await AddStockAsync(result, year, PoolOf, excludeStockRequestId);
        return result.OrderBy(s => s.Budget.Department).ThenBy(s => s.Budget.CategoryId == null ? 0 : 1).ThenBy(s => s.Budget.Category?.Name).ToList();
    }

    /// <summary>Hàng đã xuất cho phòng ban (giá vốn) vào «đã dùng»; phiếu cấp phát đã duyệt chưa xuất vào «giữ chỗ», phiếu chờ duyệt vào «chờ duyệt» (theo đơn giá bình quân hiện tại)</summary>
    private async Task AddStockAsync(List<BudgetStatus> result, int year, Func<string, int?, BudgetStatus?> poolOf, int? excludeRequest)
    {
        var from = new DateTime(year, 1, 1); var to = from.AddYears(1);
        var issues = await _db.StockMovements.AsNoTracking().Where(m => m.Type == StockMovementType.Issue && m.Department != null && m.Date >= from && m.Date < to)
            .Select(m => new { m.Id, Dept = m.Department!, m.Item!.CategoryId }).ToListAsync();
        var open = await _db.StockRequestLines.AsNoTracking()
            .Where(l => l.StockRequestId != excludeRequest && (l.StockRequest!.Status == StockRequestStatus.Approved || l.StockRequest.Status == StockRequestStatus.Pending) && l.StockRequest.NeededDate >= from && l.StockRequest.NeededDate < to)
            .Select(l => new { l.StockRequest!.CompanyId, l.StockRequest.Department, l.StockRequest.Status, l.ItemId, l.Item!.CategoryId, l.Quantity }).ToListAsync();
        if (issues.Count == 0 && open.Count == 0) return;
        var val = await StockValuation.LoadAsync(_db);
        foreach (var m in issues) if (poolOf(m.Dept, m.CategoryId) is { } p) p.Issued += val.MovementCost.GetValueOrDefault(m.Id);
        foreach (var l in open)
            if (poolOf(l.Department, l.CategoryId) is { } p)
            {
                var est = Math.Round(l.Quantity * (val.Items.GetValueOrDefault((l.CompanyId, l.ItemId))?.AvgCost ?? 0), 0);
                if (l.Status == StockRequestStatus.Approved) p.Reserved += est; else p.Pending += est;
            }
    }

    /// <summary>Kiểm tra một phiếu cấp phát với ngân sách của phòng ban nhận (null = tắt / không áp dụng)</summary>
    public async Task<BudgetCheck?> CheckAsync(StockRequest r)
    {
        if (!_stock) return null;
        var val = await StockValuation.LoadAsync(_db);
        var pr = new PurchaseRequest { RequestDate = r.NeededDate, Department = r.Department };
        foreach (var l in r.Lines)
        {
            var price = val.Items.GetValueOrDefault((r.CompanyId, l.ItemId))?.AvgCost ?? 0;
            pr.Lines.Add(new PurchaseRequestLine { ItemId = l.ItemId, Quantity = l.Quantity, EstimatedPrice = Math.Round(price, 0), Amount = Math.Round(l.Quantity * price, 0) });
        }
        return await CheckAsync(pr, r.Id);
    }

    /// <summary>
    /// Phần TĂNG THÊM của một đơn đã đặt (điều chỉnh đơn hàng) có vượt ngân sách còn lại không. Phần dự toán của đề nghị còn giữ chỗ
    /// được dùng trước. null = ổn, hoặc năm / phòng ban chưa lập ngân sách.
    /// </summary>
    public async Task<string?> IncreaseProblemAsync(int prId, int year, IReadOnlyList<(int? ItemId, decimal Delta)> deltas)
    {
        var pr = await _db.PurchaseRequests.AsNoTracking().Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == prId);
        var status = await StatusAsync(year);
        if (pr == null || status.Count == 0) return null;
        var ordered = await _db.PurchaseOrderLines.AsNoTracking()
            .Where(l => l.PurchaseOrder!.PurchaseRequestId == prId && l.PurchaseOrder.Status != PoStatus.Draft && l.PurchaseOrder.Status != PoStatus.Cancelled)
            .Select(l => new { l.ItemId, l.Amount }).ToListAsync();
        var ids = deltas.Select(d => d.ItemId).Concat(pr.Lines.Select(l => l.ItemId)).Concat(ordered.Select(o => o.ItemId)).OfType<int>().Distinct().ToList();
        var cats = await _db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.CategoryId);
        int? Cat(int? item) => item is int i ? cats.GetValueOrDefault(i) : null;
        BudgetStatus? Pool(int? cat) => status.FirstOrDefault(s => s.Budget.Department == pr.Department && cat != null && s.Budget.CategoryId == cat)
                                        ?? status.FirstOrDefault(s => s.Budget.Department == pr.Department && s.Budget.CategoryId == null);
        var parts = new List<string>();
        foreach (var g in deltas.GroupBy(d => Pool(Cat(d.ItemId))).Where(g => g.Key != null))
        {
            var add = 0m;
            foreach (var c in g.GroupBy(d => Cat(d.ItemId)))
            {
                var held = Reserving.Contains(pr.Status) ? Math.Max(0, pr.Lines.Where(l => Cat(l.ItemId) == c.Key).Sum(l => l.Amount) - ordered.Where(o => Cat(o.ItemId) == c.Key).Sum(o => o.Amount)) : 0;
                var d = c.Sum(x => x.Delta);
                add += d > 0 ? Math.Max(0, d - held) : d;
            }
            if (add > 0 && add > g.Key!.Available) parts.Add(I18n.T("{0}: cần {1} đ, còn {2} đ", g.Key.Pool, add.ToMoney(), g.Key.Available.ToMoney()));
        }
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>Kiểm tra PR (đã nạp Lines) với ngân sách năm của ngày đề nghị; PR không tự giữ chỗ cho chính nó</summary>
    public async Task<BudgetCheck> CheckAsync(PurchaseRequest pr) => await CheckAsync(pr, null);

    private async Task<BudgetCheck> CheckAsync(PurchaseRequest pr, int? stockRequestId)
    {
        var year = pr.RequestDate.Year;
        var status = await StatusAsync(year, pr.Id == 0 ? null : pr.Id, stockRequestId);
        var itemIds = pr.Lines.Where(l => l.ItemId.HasValue).Select(l => l.ItemId!.Value).ToList();
        var cats = await _db.Items.Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.CategoryId);
        var catNames = await _db.Categories.ToDictionaryAsync(c => c.Id, c => c.Name);
        var lines = new List<BudgetCheckLine>();
        foreach (var g in pr.Lines.GroupBy(l => l.ItemId.HasValue ? cats.GetValueOrDefault(l.ItemId.Value) : null))
        {
            var pool = status.FirstOrDefault(s => s.Budget.Department == pr.Department && g.Key != null && s.Budget.CategoryId == g.Key)
                       ?? status.FirstOrDefault(s => s.Budget.Department == pr.Department && s.Budget.CategoryId == null);
            var label = pool?.Pool ?? $"{pr.Department} · {(g.Key is int c ? catNames.GetValueOrDefault(c, "?") : "Hàng ngoài danh mục")}";
            var existing = lines.FirstOrDefault(x => x.Status != null && x.Status == pool);
            var amount = g.Sum(l => l.Amount);
            if (existing != null) { lines.Remove(existing); amount += existing.Request; }
            lines.Add(new BudgetCheckLine { Pool = label, Status = pool, Request = amount });
        }
        return new BudgetCheck { Year = year, Active = status.Count > 0, Lines = lines };
    }

    /// <summary>Thông điệp chặn / cảnh báo (null = trong ngân sách)</summary>
    public static string? Problem(BudgetCheck c, bool localize = true)
    {
        if (!c.Active) return null;
        var parts = new List<string>();
        // localize = false: chuỗi được lưu vào nhật ký nên giữ tiếng Việt, không theo ngôn ngữ người duyệt
        string Say(string vi, params object?[] args) => localize ? I18n.T(vi, args) : string.Format(vi, args);
        foreach (var l in c.Lines.Where(l => l.Over))
            parts.Add(Say("{0}: cần {1} đ, còn {2} đ", l.Pool, l.Request.ToMoney(), l.AvailableBefore!.Value.ToMoney()));
        foreach (var l in c.Lines.Where(l => l.NoBudget))
            parts.Add(Say("{0}: chưa có ngân sách năm {1}", l.Pool, c.Year));
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }
}
