using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một lô nhập có hạn dùng (từ phiếu nhận)</summary>
public record LotIn(string? LotNo, DateTime Expiry, decimal Qty, DateTime ReceiptDate, string ReceiptNumber);

/// <summary>Lô ước tính còn trong một kho</summary>
public record LotLeft(int ItemId, int WarehouseId, string? LotNo, DateTime Expiry, decimal Qty, string ReceiptNumber);

/// <summary>
/// Tồn theo lô / hạn dùng, ước tính theo nguyên tắc hết hạn trước xuất trước (FEFO): phiếu xuất không ghi lô, nên số đang còn trong kho
/// được coi là thuộc các lô hạn xa nhất. Hàng nhập không ghi hạn dùng coi như hạn xa nhất (xuất sau cùng).
/// </summary>
public static class LotStock
{
    public static List<(LotIn Lot, decimal Left)> Remaining(decimal onHand, IEnumerable<LotIn> lots, decimal withoutExpiry)
    {
        var res = new List<(LotIn, decimal)>();
        var left = onHand - Math.Max(0, withoutExpiry);   // hàng không hạn dùng chiếm phần "xa nhất"
        foreach (var l in lots.OrderByDescending(l => l.Expiry).ThenByDescending(l => l.ReceiptDate))
        {
            if (left <= 0) break;
            var q = Math.Min(left, l.Qty);
            res.Add((l, q)); left -= q;
        }
        res.Reverse();   // hạn gần trước
        return res;
    }

    /// <summary>Lô còn trong kho của mọi mặt hàng đang theo dõi (pháp nhân đang xem)</summary>
    public static async Task<List<LotLeft>> LoadAsync(EProcDbContext db, IReadOnlyCollection<int>? itemIds = null)
    {
        var stock = await WarehouseStock.LoadAsync(db, itemIds);
        var ids = stock.Keys.Select(k => k.Item).Distinct().ToList();
        var defaults = (await db.Warehouses.AsNoTracking().Where(w => w.IsDefault).Select(w => new { w.CompanyId, w.Id }).ToListAsync()).ToDictionary(w => w.CompanyId, w => w.Id);
        var pols = await db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive && ids.Contains(p.ItemId)).Select(p => new { p.CompanyId, p.ItemId, p.TrackFrom }).ToListAsync();
        var lines = await db.GoodsReceiptLines.AsNoTracking().Where(l => l.QuantityAccepted > 0 && l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
            .Select(l => new { Item = l.PurchaseOrderLine!.ItemId!.Value, l.GoodsReceipt!.CompanyId, l.GoodsReceipt.WarehouseId, l.GoodsReceipt.ReceiptDate, l.GoodsReceipt.Number, l.LotNo, l.ExpiryDate, l.QuantityAccepted })
            .ToListAsync();
        var res = new List<LotLeft>();
        foreach (var g in lines.Where(l => pols.Any(p => p.CompanyId == l.CompanyId && p.ItemId == l.Item && l.ReceiptDate.Date >= p.TrackFrom.Date))
                     .GroupBy(l => (l.Item, Wh: l.WarehouseId ?? defaults.GetValueOrDefault(l.CompanyId))))
        {
            if (!g.Any(l => l.ExpiryDate != null)) continue;
            var lots = g.Where(l => l.ExpiryDate != null).Select(l => new LotIn(l.LotNo, l.ExpiryDate!.Value.Date, l.QuantityAccepted, l.ReceiptDate, l.Number));
            foreach (var (lot, left) in Remaining(stock.GetValueOrDefault((g.Key.Item, g.Key.Wh)), lots, g.Where(l => l.ExpiryDate == null).Sum(l => l.QuantityAccepted)))
                res.Add(new LotLeft(g.Key.Item, g.Key.Wh, lot.LotNo, lot.Expiry, left, lot.ReceiptNumber));
        }
        return res.OrderBy(l => l.Expiry).ToList();
    }

    /// <summary>Lô nên xuất trước của một mặt hàng trong kho (hạn gần nhất còn hàng); null nếu không có lô có hạn dùng</summary>
    public static LotLeft? First(IEnumerable<LotLeft> lots, int itemId, int warehouseId) => lots.Where(l => l.ItemId == itemId && l.WarehouseId == warehouseId).MinBy(l => l.Expiry);
}
