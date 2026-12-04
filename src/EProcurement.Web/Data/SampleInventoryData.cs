using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>Dữ liệu mẫu tồn kho (ưu tiên D): chính sách cho các mặt hàng mua nhiều nhất, xuất kho 8 tháng gần nhất để dự báo; một mặt hàng dưới tồn an toàn, một mặt hàng tới điểm đặt hàng lại</summary>
public static class SampleInventoryData
{
    public const string Note = "Dữ liệu mẫu";

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        if (await db.ItemStockPolicies.AnyAsync(p => p.Note == Note)) return done;
        var since = DateTime.Today.AddMonths(-12);
        var top = (await db.PurchaseOrderLines.AsNoTracking().Where(l => l.ItemId != null && l.PurchaseOrder!.Status >= PoStatus.Approved && l.PurchaseOrder.Status != PoStatus.Cancelled && l.PurchaseOrder.OrderDate >= since)
                .Select(l => new { Item = l.ItemId!.Value, l.Quantity }).ToListAsync())
            .GroupBy(x => x.Item).Select(g => new { Item = g.Key, Qty = g.Sum(x => x.Quantity) }).OrderByDescending(x => x.Qty).Take(6).ToList();
        if (top.Count == 0) return done;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer") ?? await db.Users.FirstAsync();
        var trackFrom = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-9);
        foreach (var t in top) if (!await db.ItemStockPolicies.AnyAsync(p => p.ItemId == t.Item))
            db.ItemStockPolicies.Add(new ItemStockPolicy { ItemId = t.Item, TrackFrom = trackFrom, Opening = 0, LeadTimeDays = 14, Note = Note });
        await db.SaveChangesAsync();
        var rows = (await Stock.LoadAsync(db, DateTime.Today)).Where(r => r.Policy.Note == Note).ToList();     // opening 0, chưa xuất → tồn = tổng nhập
        var rnd = new Random(7);
        foreach (var (r, idx) in rows.Select((r, i) => (r, i)))
        {
            var monthly = Math.Max(5m, Math.Round(top.First(x => x.Item == r.Item.Id).Qty / 12m));
            var issued = 0m;
            for (var m = 8; m >= 1; m--)
            {
                var d = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-m).AddDays(10 + rnd.Next(0, 10));
                var q = Math.Max(1m, Math.Round(monthly * (0.75m + (decimal)rnd.NextDouble() * 0.5m) * (1 + (8 - m) * 0.02m)));
                db.StockMovements.Add(new StockMovement { ItemId = r.Item.Id, Type = StockMovementType.Issue, Quantity = q, Date = d, Department = idx % 2 == 0 ? "Kỹ thuật" : "Hành chính", Note = Note, UserId = user.Id });
                issued += q;
            }
            var p = await db.ItemStockPolicies.FirstAsync(x => x.ItemId == r.Item.Id);
            p.Opening = issued + Math.Max(20m, Math.Round(r.OnHand * 0.3m));
            var onHand = p.Opening + r.OnHand - issued;
            switch (idx)
            {
                case 0: p.SafetyStock = Math.Ceiling(onHand * 1.2m); p.ReorderPoint = Math.Ceiling(onHand * 1.6m); break;                 // dưới tồn an toàn
                case 1: p.SafetyStock = Math.Floor(onHand * 0.3m); p.ReorderPoint = Math.Ceiling((onHand + r.OnOrder) * 1.1m); break;     // tới điểm đặt lại
                default: p.SafetyStock = Math.Floor(onHand * 0.2m); p.ReorderPoint = Math.Floor(onHand * 0.5m); break;
            }
            p.ReorderQty = Math.Max(10m, Math.Round(monthly * 2)); p.UpdatedAt = DateTime.Now;
        }
        await db.SaveChangesAsync();
        done.Add($"tồn kho {rows.Count} mặt hàng (xuất kho 8 tháng)");
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        db.StockMovements.RemoveRange(await db.StockMovements.Where(m => m.Note == Note).ToListAsync());
        db.ItemStockPolicies.RemoveRange(await db.ItemStockPolicies.Where(p => p.Note == Note).ToListAsync());
        await db.SaveChangesAsync();
    }
}
