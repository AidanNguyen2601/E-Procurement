using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một dòng chi tiêu (một dòng đơn hàng đã duyệt, trước VAT)</summary>
public record SpendRow(int PoId, string PoNumber, DateTime Date, int? VendorId, string Vendor, string Department, string Category, string Field, ProcurementMethod? Method, bool HasContract, decimal Amount);

public record PivotLine(string Key, int Orders, decimal Spend, decimal Share, decimal Cumulative);
public record AbcLine(string Key, decimal Spend, decimal Share, decimal Cumulative, string Class);
public record Concentration(decimal Hhi, string Level, decimal Top1, decimal Top3, int Suppliers);
public record CoverageLine(string Category, decimal Spend, decimal OnContract, decimal Spot, int Vendors, decimal TopVendorShare);
public record Opportunity(string Category, decimal Spend, decimal SpotSpend, int Vendors, int SmallOrders, string Reason, decimal Estimated);

/// <summary>Phân tích chi tiêu: pivot theo chiều bất kỳ, ABC (Pareto), tập trung nhà cung cấp (HHI), bao phủ hợp đồng, cơ hội gom nhu cầu</summary>
public static class SpendAnalytics
{
    public static readonly Dictionary<string, (string Label, Func<SpendRow, string> Key)> Dimensions = new()
    {
        ["category"] = ("Nhóm hàng", r => r.Category),
        ["vendor"] = ("Nhà cung cấp", r => r.Vendor),
        ["department"] = ("Phòng ban", r => r.Department),
        ["month"] = ("Tháng", r => r.Date.ToString("yyyy-MM")),
        ["method"] = ("Hình thức", r => r.Method?.GetDisplayName() ?? "—"),
        ["field"] = ("Lĩnh vực", r => string.IsNullOrEmpty(r.Field) ? "—" : r.Field),
        ["contract"] = ("Theo hợp đồng", r => r.HasContract ? "Theo hợp đồng" : "Mua ngoài hợp đồng"),
    };

    public static async Task<List<SpendRow>> LoadAsync(EProcDbContext db, DateTime from, DateTime to, string? department = null, ProcurementMethod? method = null)
    {
        var q = db.PurchaseOrderLines.AsNoTracking().Where(l => l.PurchaseOrder!.Status >= PoStatus.Approved && l.PurchaseOrder.Status != PoStatus.Cancelled
                    && l.PurchaseOrder.OrderDate >= from.Date && l.PurchaseOrder.OrderDate < to.Date.AddDays(1));
        if (!string.IsNullOrEmpty(department)) q = q.Where(l => l.PurchaseOrder!.PurchaseRequest != null && l.PurchaseOrder.PurchaseRequest.Department == department);
        if (method.HasValue) q = q.Where(l => l.PurchaseOrder!.Method == method);
        return await q.Select(l => new SpendRow(l.PurchaseOrderId, l.PurchaseOrder!.Number, l.PurchaseOrder.OrderDate, l.PurchaseOrder.VendorId,
            l.PurchaseOrder.Vendor != null ? l.PurchaseOrder.Vendor.Name : "—",
            l.PurchaseOrder.PurchaseRequest != null ? l.PurchaseOrder.PurchaseRequest.Department : "(Không qua đề nghị)",
            l.Item != null && l.Item.Category != null ? l.Item.Category.Name : "(Ngoài danh mục)",
            l.PurchaseOrder.Package != null && l.PurchaseOrder.Package.Field != null ? l.PurchaseOrder.Package.Field : "",
            l.PurchaseOrder.Method, l.PurchaseOrder.ContractId != null, l.Amount)).ToListAsync();
    }

    public static List<PivotLine> Pivot(IEnumerable<SpendRow> rows, Func<SpendRow, string> key, bool byKey = false)
    {
        var list = rows.ToList(); var total = list.Sum(r => r.Amount);
        var g = list.GroupBy(key).Select(x => (Key: x.Key, Orders: x.Select(r => r.PoId).Distinct().Count(), Spend: x.Sum(r => r.Amount)));
        var ordered = (byKey ? g.OrderBy(x => x.Key) : g.OrderByDescending(x => x.Spend)).ToList();
        decimal cum = 0;
        return ordered.Select(x => { cum += x.Spend; return new PivotLine(x.Key, x.Orders, x.Spend, total == 0 ? 0 : Math.Round(x.Spend * 100 / total, 1), total == 0 ? 0 : Math.Round(cum * 100 / total, 1)); }).ToList();
    }

    /// <summary>ABC theo Pareto: A = nhóm đầu tạo 80% chi tiêu, B = đến 95%, C = phần đuôi</summary>
    public static List<AbcLine> Abc(IEnumerable<SpendRow> rows, Func<SpendRow, string> key, decimal aCut = 80, decimal bCut = 95)
    {
        var p = Pivot(rows, key);
        decimal prev = 0;
        return p.Select(x =>
        {
            // phần tử thuộc lớp theo mức lũy kế TRƯỚC nó: phần tử đầu tiên vượt ngưỡng vẫn thuộc lớp hiện tại
            var cls = prev < aCut ? "A" : prev < bCut ? "B" : "C";
            prev = x.Cumulative;
            return new AbcLine(x.Key, x.Spend, x.Share, x.Cumulative, cls);
        }).ToList();
    }

    /// <summary>HHI (0–10.000) theo tỷ trọng chi tiêu của từng nhà cung cấp: &lt; 1.500 thấp, 1.500–2.500 vừa, &gt; 2.500 cao</summary>
    public static Concentration ConcentrationOf(IEnumerable<SpendRow> rows)
    {
        var byVendor = rows.GroupBy(r => r.Vendor).Select(g => g.Sum(r => r.Amount)).OrderByDescending(x => x).ToList();
        var total = byVendor.Sum();
        if (total == 0) return new(0, "—", 0, 0, 0);
        var shares = byVendor.Select(x => x * 100 / total).ToList();
        var hhi = Math.Round(shares.Sum(s => s * s), 0);
        return new(hhi, hhi < 1500 ? "Thấp" : hhi <= 2500 ? "Vừa" : "Cao", Math.Round(shares[0], 1), Math.Round(shares.Take(3).Sum(), 1), shares.Count);
    }

    public static List<CoverageLine> Coverage(IEnumerable<SpendRow> rows) =>
        rows.GroupBy(r => r.Category).Select(g =>
        {
            var spend = g.Sum(r => r.Amount); var byV = g.GroupBy(r => r.Vendor).Select(v => v.Sum(r => r.Amount)).OrderByDescending(x => x).ToList();
            var on = g.Where(r => r.HasContract).Sum(r => r.Amount);
            return new CoverageLine(g.Key, spend, on, spend - on, byV.Count, spend == 0 ? 0 : Math.Round(byV[0] * 100 / spend, 1));
        }).OrderByDescending(c => c.Spend).ToList();

    /// <summary>
    /// Cơ hội gom nhu cầu / ký hợp đồng khung: nhóm hàng có chi tiêu ngoài hợp đồng đáng kể, nhiều nhà cung cấp nhỏ lẻ hoặc nhiều đơn hàng nhỏ.
    /// Ước tính tiết kiệm = chi tiêu ngoài hợp đồng × tỷ lệ giả định (mặc định 3%) – chỉ để xếp thứ tự ưu tiên, không phải cam kết.
    /// </summary>
    public static List<Opportunity> Opportunities(IEnumerable<SpendRow> rows, decimal minSpot = 50_000_000, decimal smallOrder = 20_000_000, decimal assumedPercent = 3)
    {
        var res = new List<Opportunity>();
        foreach (var g in rows.GroupBy(r => r.Category))
        {
            var spot = g.Where(r => !r.HasContract).ToList(); var spotSpend = spot.Sum(r => r.Amount);
            if (spotSpend < minSpot) continue;
            var vendors = spot.Select(r => r.Vendor).Distinct().Count();
            var small = spot.GroupBy(r => r.PoId).Count(o => o.Sum(r => r.Amount) < smallOrder);
            var reasons = new List<string>();
            if (vendors >= 3) reasons.Add(I18n.T("{0} nhà cung cấp mua ngoài hợp đồng", vendors));
            if (small >= 3) reasons.Add(I18n.T("{0} đơn nhỏ (< {1})", small, smallOrder.ToShortMoney()));
            if (reasons.Count == 0) reasons.Add(I18n.T("chi tiêu ngoài hợp đồng cao – cân nhắc hợp đồng khung"));
            res.Add(new Opportunity(g.Key, g.Sum(r => r.Amount), spotSpend, vendors, small, string.Join("; ", reasons), Math.Round(spotSpend * assumedPercent / 100m, 0)));
        }
        return res.OrderByDescending(o => o.Estimated).ToList();
    }

    /// <summary>Đuôi chi tiêu: số nhà cung cấp tạo 20% chi tiêu cuối và số đơn dưới ngưỡng nhỏ</summary>
    public static (int Vendors, int TotalVendors, decimal Spend, int SmallOrders, int TotalOrders) Tail(IEnumerable<SpendRow> rows, decimal smallOrder = 20_000_000)
    {
        var list = rows.ToList(); var total = list.Sum(r => r.Amount);
        var v = list.GroupBy(r => r.Vendor).Select(g => g.Sum(r => r.Amount)).OrderBy(x => x).ToList();
        decimal acc = 0; var n = 0;
        foreach (var x in v) { if (acc + x > total * 0.2m) break; acc += x; n++; }
        var orders = list.GroupBy(r => r.PoId).Select(g => g.Sum(r => r.Amount)).ToList();
        return (n, v.Count, acc, orders.Count(o => o < smallOrder), orders.Count);
    }
}
