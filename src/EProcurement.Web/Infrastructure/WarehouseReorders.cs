using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Tồn và mức đặt của một mặt hàng tại một kho; Point = 0: kho không đặt mức</summary>
public record WarehouseLevel(int WarehouseId, decimal OnHand, decimal Point, decimal Target);
public record TransferHint(int FromWarehouseId, int ToWarehouseId, decimal Quantity);
/// <summary>Một kho đang thiếu: số cần bù, trong đó bao nhiêu chuyển được từ kho khác, đang về (đơn ghi kho này, rồi đơn chưa chỉ định kho), và còn phải mua</summary>
public record WarehouseShort(int ItemId, int WarehouseId, decimal OnHand, decimal Point, decimal Target, List<TransferHint> Transfers, decimal Incoming, decimal Buy)
{
    public decimal Need => Target - OnHand;
}

/// <summary>
/// Điểm đặt hàng lại theo từng kho: kho có tồn ≤ mức riêng thì được báo thiếu dù tổng công ty còn đủ. Trừ hàng đã đặt về đúng kho đó,
/// rồi chuyển từ kho đang dư, rồi hàng đang về chưa chỉ định kho; phần còn lại mới đề xuất mua.
/// </summary>
public static class WarehouseReorders
{
    public static decimal TargetOf(decimal point, decimal? target) => target is decimal t && t > point ? t : point * 2;

    /// <param name="onOrder">Hàng đang về chưa chỉ định kho (dùng chung cho mọi kho)</param>
    /// <param name="incomingTo">Hàng đang về theo đơn có ghi kho nhận: chỉ bù cho đúng kho đó</param>
    public static List<WarehouseShort> Plan(int itemId, IEnumerable<WarehouseLevel> levels, decimal onOrder, IReadOnlyDictionary<int, decimal>? incomingTo = null)
    {
        var all = levels.ToList();
        var shorts = all.Where(l => l.Point > 0 && l.OnHand <= l.Point).OrderBy(l => l.OnHand / l.Point).ThenBy(l => l.WarehouseId).ToList();
        if (shorts.Count == 0) return new();
        // kho dư: giữ lại đủ mức mục tiêu của chính kho đó; kho không đặt mức thì chuyển được toàn bộ
        var spare = all.Except(shorts).Select(l => (l.WarehouseId, Left: l.Point > 0 ? l.OnHand - l.Target : l.OnHand)).Where(x => x.Left > 0).ToDictionary(x => x.WarehouseId, x => x.Left);
        var coming = Math.Max(0, onOrder);
        var res = new List<WarehouseShort>();
        foreach (var s in shorts)
        {
            var need = s.Target - s.OnHand; var hints = new List<TransferHint>();
            // hàng đã đặt về đúng kho này tính trước tiên, khỏi chuyển kho thừa
            var own = Math.Min(need, Math.Max(0, incomingTo?.GetValueOrDefault(s.WarehouseId) ?? 0)); need -= own;
            foreach (var from in spare.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Select(x => x.Key).ToList())
            {
                if (need <= 0) break;
                var q = Math.Min(need, spare[from]);
                if (q <= 0) continue;
                hints.Add(new TransferHint(from, s.WarehouseId, q)); spare[from] -= q; need -= q;
            }
            var inc = Math.Min(need, coming); coming -= inc; need -= inc;
            res.Add(new WarehouseShort(itemId, s.WarehouseId, s.OnHand, s.Point, s.Target, hints, own + inc, need));
        }
        return res;
    }

    /// <summary>Các kho đang thiếu hàng theo mức riêng (pháp nhân đang xem); kho đã ngừng dùng không xét</summary>
    public static async Task<List<WarehouseShort>> LoadAsync(EProcDbContext db)
    {
        var points = await db.WarehouseStockLevels.AsNoTracking().Where(p => p.ReorderPoint > 0).ToListAsync();
        if (points.Count == 0) return new();
        var ids = points.Select(p => p.ItemId).Distinct().ToList();
        var stock = await WarehouseStock.LoadAsync(db, ids);
        var warehouses = await db.Warehouses.AsNoTracking().Where(w => w.IsActive).Select(w => new { w.Id, w.CompanyId }).ToListAsync();
        var tracked = (await db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive && ids.Contains(p.ItemId)).Select(p => new { p.CompanyId, p.ItemId }).ToListAsync()).Select(p => (p.CompanyId, p.ItemId)).ToHashSet();
        var open = (await db.PurchaseOrderLines.AsNoTracking().Where(l => l.ItemId != null && ids.Contains(l.ItemId.Value) && l.PurchaseOrder!.Status >= PoStatus.Approved && l.PurchaseOrder.Status < PoStatus.Received)
                .Select(l => new { l.PurchaseOrder!.CompanyId, Item = l.ItemId!.Value, Wh = l.PurchaseOrder.WarehouseId, Left = l.Quantity - l.ReceivedQuantity }).ToListAsync())
            .Where(x => x.Left > 0).ToList();
        var pool = open.Where(x => x.Wh == null).GroupBy(x => (x.CompanyId, x.Item)).ToDictionary(g => g.Key, g => g.Sum(x => x.Left));
        var toWh = open.Where(x => x.Wh != null).GroupBy(x => (x.CompanyId, x.Item)).ToDictionary(g => g.Key, g => g.GroupBy(x => x.Wh!.Value).ToDictionary(w => w.Key, w => w.Sum(x => x.Left)));
        var res = new List<WarehouseShort>();
        foreach (var g in points.GroupBy(p => (p.CompanyId, p.ItemId)).Where(g => tracked.Contains(g.Key)))
        {
            var byWh = g.ToDictionary(p => p.WarehouseId);
            var levels = warehouses.Where(w => w.CompanyId == g.Key.CompanyId).Select(w =>
            {
                var p = byWh.GetValueOrDefault(w.Id);
                return new WarehouseLevel(w.Id, stock.GetValueOrDefault((g.Key.ItemId, w.Id)), p?.ReorderPoint ?? 0, p == null ? 0 : TargetOf(p.ReorderPoint, p.TargetQty));
            });
            res.AddRange(Plan(g.Key.ItemId, levels, pool.GetValueOrDefault(g.Key), toWh.GetValueOrDefault(g.Key)));
        }
        return res;
    }
}
