using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Dự toán – giá chọn – hợp đồng / đơn hàng – thực tế của một gói mua sắm (mọi hình thức)</summary>
public class PackageActualsView
{
    public ProcurementPackage Package { get; set; } = null!;
    public BoqActualsResult Result { get; set; } = new();
    /// <summary>Đã chọn được nhà cung cấp (có kết quả lựa chọn hoặc đã đặt hàng)</summary>
    public bool HasSelection { get; set; }
    /// <summary>Nhãn giá chọn theo hình thức: giá trúng thầu / báo giá được chọn / giá chỉ định sau thương thảo / giá đơn hàng</summary>
    public string SelectedLabel { get; set; } = "";
    public string? Vendor { get; set; }
    /// <summary>Có cam kết (hợp đồng hoặc đơn hàng) để tính thực tế</summary>
    public bool HasCommitment { get; set; }
    /// <summary>"Giá hợp đồng hiện hành" hoặc "Giá trị đơn hàng"</summary>
    public string CommitmentLabel { get; set; } = "";
    public Contract? Contract { get; set; }
    public Tender? Tender { get; set; }
    public int? RfqId { get; set; }
    public int? DirectAwardId { get; set; }
    public List<PurchaseOrder> Orders { get; set; } = new();
    public decimal SelectedVsEstimate => Result.AwardPrice - Result.EstTotal;
    public decimal? SelectedVsEstimatePct => Result.EstTotal > 0 && Result.AwardPrice > 0 ? Math.Round((Result.AwardPrice / Result.EstTotal - 1) * 100, 1) : null;
}

/// <summary>
/// Tính dự toán – thực tế theo gói mua sắm:
/// đấu thầu → dòng gói thầu + hợp đồng (nghiệm thu khối lượng / nhận hàng); các hình thức khác → dòng dự toán (BOQ hoặc đề nghị mua hàng)
/// + các đơn mua hàng của gói (hàng đã nhận đạt × đơn giá đơn hàng, thanh toán theo hóa đơn).
/// </summary>
public class PackageActualsService
{
    private readonly EProcDbContext _db;
    public PackageActualsService(EProcDbContext db) => _db = db;

    /// <summary>Dòng dự toán của gói khi không có gói thầu: lá BOQ nếu có, không thì dòng các đề nghị mua hàng</summary>
    public static List<TenderLine> EstimateLines(ProcurementPackage p, IReadOnlyCollection<BoqItem> boq)
    {
        var leaves = Boq.Leaves(boq);
        var s = 0;
        if (leaves.Count > 0)
            return leaves.Select(l => new TenderLine { Id = -(++s), Description = l.Node.Item.Name, Unit = l.Node.Item.Unit, Quantity = l.Node.Item.Quantity, EstimatedPrice = l.Node.Item.UnitPrice, BoqCode = l.Node.Code, BoqPath = l.Path, SortOrder = s }).ToList();
        return p.PurchaseRequests.OrderBy(r => r.Id).SelectMany(r => r.Lines.OrderBy(l => l.SortOrder))
            .Select(l => new TenderLine { Id = -(++s), ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, EstimatedPrice = l.EstimatedPrice, SortOrder = s }).ToList();
    }

    /// <summary>Gộp các dòng đơn hàng của gói thành "dòng cam kết" (theo hàng hóa / mô tả): khối lượng cộng dồn, đơn giá bình quân gia quyền</summary>
    public static (Contract Synthetic, Dictionary<int, int> PoLineToSynthetic) AggregateOrders(IEnumerable<PurchaseOrder> orders)
    {
        var c = new Contract { Id = 0 };
        var map = new Dictionary<int, int>();
        var groups = orders.SelectMany(o => o.Lines).GroupBy(l => l.ItemId.HasValue ? "i" + l.ItemId : "d" + l.Description.Trim().ToLowerInvariant());
        var id = 0;
        foreach (var g in groups.OrderBy(g => g.Min(l => l.SortOrder)))
        {
            id++;
            var first = g.First(); var qty = g.Sum(l => l.Quantity); var amount = g.Sum(l => l.Quantity * l.UnitPrice);
            c.Lines.Add(new ContractLine { Id = id, ItemId = first.ItemId, Description = first.Description, Unit = first.Unit, Quantity = qty, UnitPrice = qty > 0 ? Math.Round(amount / qty, 0) : first.UnitPrice, SortOrder = id });
            foreach (var l in g) map[l.Id] = id;
        }
        c.Value = c.Lines.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 0));
        return (c, map);
    }

    /// <summary>Dữ liệu liên quan của một nhóm gói, tải một lần (tránh vài truy vấn cho mỗi gói ở trang tổng hợp)</summary>
    private sealed class Batch
    {
        public Dictionary<int, Tender> Tenders = new();
        public Dictionary<int, Contract> ContractByTender = new();
        public ILookup<int, Payment> PaymentsByContract = null!;
        public ILookup<int, BoqAcceptance> AcceptancesByContract = null!;
        public ILookup<int, GoodsReceiptLine> ReceiptsByContract = null!;
        public Dictionary<int, decimal> OrderedByContract = new();
        public ILookup<int, BoqItem> BoqByPackage = null!;
        public ILookup<int, PurchaseOrder> OrdersByPackage = null!;
        public ILookup<int, (int PoLineId, decimal Qty)> ReceivedByPo = null!;
        public ILookup<int, Payment> PaymentsByPo = null!;
        public ILookup<int, Rfq> RfqsByPackage = null!;
        public Dictionary<int, DirectAward> DirectAwards = new();
    }

    private async Task<Batch> LoadBatchAsync(IReadOnlyCollection<ProcurementPackage> packages)
    {
        var ids = packages.Select(p => p.Id).Distinct().ToList();
        var b = new Batch();
        // gói thầu mới nhất chưa hủy của từng gói
        var tenders = await _db.Tenders.AsNoTracking().Include(t => t.Lines).Include(t => t.AwardedVendor).AsSplitQuery()
            .Where(t => t.PackageId != null && ids.Contains(t.PackageId.Value) && t.Status != TenderStatus.Cancelled).ToListAsync();
        b.Tenders = tenders.GroupBy(t => t.PackageId!.Value).ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.Id).First());
        var tenderIds = b.Tenders.Values.Select(t => t.Id).ToList();
        var contracts = await _db.Contracts.AsNoTracking().Include(c => c.Vendor).Include(c => c.Lines).AsSplitQuery()
            .Where(c => c.TenderId != null && tenderIds.Contains(c.TenderId.Value)).ToListAsync();
        b.ContractByTender = contracts.GroupBy(c => c.TenderId!.Value).ToDictionary(g => g.Key, g => g.OrderBy(c => c.Id).First());
        var contractIds = b.ContractByTender.Values.Select(c => c.Id).ToList();
        b.PaymentsByContract = (await _db.Payments.AsNoTracking().Where(x => x.ContractId != null && contractIds.Contains(x.ContractId.Value)).ToListAsync()).ToLookup(x => x.ContractId!.Value);
        b.AcceptancesByContract = (await _db.BoqAcceptances.AsNoTracking().Include(a => a.Lines).Where(a => contractIds.Contains(a.ContractId) && a.Status == AcceptanceStatus.Confirmed).ToListAsync()).ToLookup(a => a.ContractId);
        b.ReceiptsByContract = (await _db.GoodsReceiptLines.AsNoTracking().Include(g => g.PurchaseOrderLine).Include(g => g.GoodsReceipt).ThenInclude(g => g!.PurchaseOrder)
            .Where(g => g.GoodsReceipt!.PurchaseOrder!.ContractId != null && contractIds.Contains(g.GoodsReceipt.PurchaseOrder.ContractId.Value) && g.GoodsReceipt.PurchaseOrder.Status != PoStatus.Cancelled).ToListAsync())
            .ToLookup(g => g.GoodsReceipt!.PurchaseOrder!.ContractId!.Value);
        b.OrderedByContract = await _db.PurchaseOrders.AsNoTracking().Where(o => o.ContractId != null && contractIds.Contains(o.ContractId.Value) && o.Status >= PoStatus.Approved && o.Status != PoStatus.Cancelled)
            .GroupBy(o => o.ContractId!.Value).Select(g => new { g.Key, Sum = g.Sum(o => o.SubTotal) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
        // các gói không qua đấu thầu
        var other = ids.Where(id => !b.Tenders.ContainsKey(id)).ToList();
        b.BoqByPackage = (await _db.BoqItems.AsNoTracking().Where(x => other.Contains(x.PackageId)).ToListAsync()).ToLookup(x => x.PackageId);
        var orders = await _db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).Include(o => o.Vendor).AsSplitQuery()
            .Where(o => o.PackageId != null && other.Contains(o.PackageId.Value) && o.Status >= PoStatus.Approved && o.Status != PoStatus.Cancelled).OrderBy(o => o.OrderDate).ThenBy(o => o.Id).ToListAsync();
        b.OrdersByPackage = orders.ToLookup(o => o.PackageId!.Value);
        var poIds = orders.Select(o => o.Id).ToList();
        b.ReceivedByPo = (await _db.GoodsReceiptLines.AsNoTracking().Where(g => poIds.Contains(g.PurchaseOrderLine!.PurchaseOrderId))
            .Select(g => new { g.PurchaseOrderLine!.PurchaseOrderId, g.PurchaseOrderLineId, g.QuantityAccepted }).ToListAsync())
            .ToLookup(g => g.PurchaseOrderId, g => (g.PurchaseOrderLineId, g.QuantityAccepted));
        var invoices = await _db.Invoices.AsNoTracking().Where(i => poIds.Contains(i.PurchaseOrderId)).Select(i => new { i.Id, i.PurchaseOrderId }).ToListAsync();
        var invoiceIds = invoices.Select(i => i.Id).ToList();
        var poOfInvoice = invoices.ToDictionary(i => i.Id, i => i.PurchaseOrderId);
        b.PaymentsByPo = (await _db.Payments.AsNoTracking().Where(x => x.InvoiceId != null && invoiceIds.Contains(x.InvoiceId.Value)).ToListAsync()).ToLookup(x => poOfInvoice[x.InvoiceId!.Value]);
        var cq = packages.Where(p => other.Contains(p.Id) && p.Method == ProcurementMethod.CompetitiveQuotation).Select(p => p.Id).ToList();
        b.RfqsByPackage = (cq.Count == 0 ? new List<Rfq>() : await _db.Rfqs.AsNoTracking().Include(r => r.Vendors).Include(r => r.AwardedVendor).Include(r => r.Awards).ThenInclude(a => a.Vendor).AsSplitQuery()
            .Where(r => r.PackageId != null && cq.Contains(r.PackageId.Value) && (r.Status == RfqStatus.Awarded || r.Status == RfqStatus.PendingApproval)).OrderBy(r => r.Id).ToListAsync()).ToLookup(r => r.PackageId!.Value);
        var da = packages.Where(p => other.Contains(p.Id) && p.Method == ProcurementMethod.DirectAward).Select(p => p.Id).ToList();
        b.DirectAwards = da.Count == 0 ? new() : (await _db.DirectAwards.AsNoTracking().Include(d => d.Vendor).Where(d => d.PackageId != null && da.Contains(d.PackageId.Value) && d.Status == DirectAwardStatus.Approved).ToListAsync())
            .GroupBy(d => d.PackageId!.Value).ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.Id).First());
        return b;
    }

    private static Dictionary<int, decimal> ContractActualQuantities(Contract c, Batch b)
    {
        var cum = BoqAcceptances.Cumulative(b.AcceptancesByContract[c.Id]);
        if (cum.Count > 0 || c.Lines.Any(l => l.BoqCode != null)) return cum;
        var map = new Dictionary<int, decimal>();
        foreach (var r in b.ReceiptsByContract[c.Id])
        {
            var pl = r.PurchaseOrderLine!;
            var cl = c.Lines.FirstOrDefault(l => (pl.ItemId != null && l.ItemId == pl.ItemId) || l.Description == pl.Description);
            if (cl != null) map[cl.Id] = map.GetValueOrDefault(cl.Id) + r.QuantityAccepted;
        }
        return map;
    }

    public async Task<PackageActualsView?> BuildAsync(int packageId)
    {
        var p = await _db.ProcurementPackages.AsNoTracking().Include(x => x.PurchaseRequests).ThenInclude(r => r.Lines).Include(x => x.Buyer).Include(x => x.ExtraFields).AsSplitQuery()
            .Where(x => x.Id == packageId).OrderBy(x => x.Id).FirstOrDefaultAsync();
        return p == null ? null : await BuildAsync(p);
    }

    public async Task<PackageActualsView> BuildAsync(ProcurementPackage p) => Build(p, await LoadBatchAsync(new[] { p }));

    private static PackageActualsView Build(ProcurementPackage p, Batch b)
    {
        var v = new PackageActualsView { Package = p };
        var tender = b.Tenders.GetValueOrDefault(p.Id);

        if (tender != null)
        {
            v.Tender = tender;
            var contract = b.ContractByTender.GetValueOrDefault(tender.Id);
            if (contract != null)
            {
                contract.Lines = contract.Lines.OrderBy(l => l.SortOrder).ToList();
                var pays = b.PaymentsByContract[contract.Id].ToList();
                v.Result = BoqActuals.Build(contract, tender.Lines.ToList(), ContractActualQuantities(contract, b), pays);
                v.Result.OrderedTotal = b.OrderedByContract.GetValueOrDefault(contract.Id);
                v.Contract = contract; v.HasCommitment = true; v.CommitmentLabel = "Giá hợp đồng hiện hành";
            }
            else v.Result = BoqActuals.EstimateOnly(tender.Lines.ToList());
            v.HasSelection = tender.Status >= TenderStatus.Awarded;
            v.SelectedLabel = "Giá trúng thầu"; v.Vendor = tender.AwardedVendor?.Name;
            v.Result.AwardPrice = v.HasSelection ? tender.AwardPrice ?? 0 : 0;
        }
        else
        {
            var est = EstimateLines(p, b.BoqByPackage[p.Id].ToList());
            var orders = b.OrdersByPackage[p.Id].ToList();
            v.Orders = orders;
            if (orders.Count > 0)
            {
                var (synthetic, map) = AggregateOrders(orders);
                var actual = new Dictionary<int, decimal>();
                foreach (var (lineId, qty) in orders.SelectMany(o => b.ReceivedByPo[o.Id]))
                    if (map.TryGetValue(lineId, out var sid)) actual[sid] = actual.GetValueOrDefault(sid) + qty;
                var pays = orders.SelectMany(o => b.PaymentsByPo[o.Id]).ToList();
                v.Result = BoqActuals.Build(synthetic, est, actual, pays);
                v.Result.OrderedTotal = orders.Sum(o => o.SubTotal);
                v.HasCommitment = true; v.CommitmentLabel = "Giá trị đơn hàng";
            }
            else v.Result = BoqActuals.EstimateOnly(est);

            switch (p.Method)
            {
                case ProcurementMethod.CompetitiveQuotation:
                {
                    // gói có thể có thêm các RFQ mời bổ sung cho phần chưa có NCC: cộng mọi kết quả đang có hiệu lực
                    var rfqs = b.RfqsByPackage[p.Id].Where(r => r.HasResult && r.WonNames != null).ToList();
                    v.SelectedLabel = "Giá báo giá được chọn";
                    if (rfqs.Count > 0)
                    {
                        v.RfqId = rfqs[0].Id; v.HasSelection = true; v.Vendor = string.Join(", ", rfqs.SelectMany(r => r.WonNames!.Split(", ")).Distinct()); v.Result.AwardPrice = rfqs.Sum(r => r.WonSubTotal);
                    }
                    break;
                }
                case ProcurementMethod.DirectAward:
                {
                    var da = b.DirectAwards.GetValueOrDefault(p.Id);
                    v.SelectedLabel = "Giá chỉ định sau thương thảo";
                    if (da != null) { v.DirectAwardId = da.Id; v.HasSelection = true; v.Vendor = da.Vendor?.Name; v.Result.AwardPrice = da.NegotiatedTotal; }
                    break;
                }
                default:
                    v.SelectedLabel = "Giá đơn hàng";
                    if (orders.Count > 0) { v.HasSelection = true; v.Vendor = string.Join(", ", orders.Select(o => o.Vendor?.Name).Where(n => n != null).Distinct()); v.Result.AwardPrice = orders.Sum(o => o.SubTotal); }
                    break;
            }
            // đã đặt hàng mà chưa ghi nhận kết quả lựa chọn (dữ liệu cũ): coi như đã chọn theo đơn hàng
            if (!v.HasSelection && orders.Count > 0) { v.HasSelection = true; v.Vendor = string.Join(", ", orders.Select(o => o.Vendor?.Name).Where(n => n != null).Distinct()); v.Result.AwardPrice = orders.Sum(o => o.SubTotal); }
        }
        v.Result.PackageBudget = p.Budget;
        return v;
    }

    /// <summary>Tổng hợp các gói đã chọn được nhà cung cấp (lọc theo hình thức / lĩnh vực); dữ liệu liên quan tải theo lô</summary>
    public async Task<List<PackageActualsView>> SummaryAsync(ProcurementMethod? method, string? field, int take = 300)
    {
        var q = _db.ProcurementPackages.AsNoTracking().Include(x => x.PurchaseRequests).ThenInclude(r => r.Lines).Include(x => x.Buyer)
            .Where(p => p.Status != PackageStatus.Cancelled && p.Status != PackageStatus.Draft && p.Status != PackageStatus.InPlan);
        if (method.HasValue) q = q.Where(p => p.Method == method);
        if (!string.IsNullOrEmpty(field)) q = q.Where(p => p.Field == field || p.ExtraFields.Any(f => f.Field == field));
        var packages = await q.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(take).AsSplitQuery().ToListAsync();
        if (packages.Count == 0) return new();
        var b = await LoadBatchAsync(packages);
        return packages.Select(p => Build(p, b)).Where(v => v.HasSelection).ToList();
    }
}
