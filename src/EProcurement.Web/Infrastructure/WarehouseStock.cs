using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Số liệu gốc để tính tồn một kho (thuần tính toán để kiểm thử)</summary>
public record StockFlow(int ItemId, int CompanyId, int? WarehouseId, DateTime Date, decimal Qty);

/// <summary>
/// Tồn theo kho. Tồn của (mặt hàng, kho) = tồn đầu kỳ (chỉ kho mặc định) + nhập (số đạt, theo kho của phiếu nhận) − trả NCC (theo kho của phiếu nhận)
/// − xuất + điều chỉnh kiểm kê + chuyển đến − chuyển đi, tính từ ngày bắt đầu theo dõi của mặt hàng. Dòng không ghi kho thuộc kho mặc định của pháp nhân,
/// nên tổng các kho luôn bằng số tồn toàn công ty của <see cref="Stock"/>.
/// </summary>
public static class WarehouseStock
{
    public const string DefaultCode = "KHO-CHINH";

    public static Dictionary<(int Item, int Warehouse), decimal> Compute(IEnumerable<ItemStockPolicy> policies, IReadOnlyDictionary<int, int> defaultByCompany,
        IEnumerable<StockFlow> receipts, IEnumerable<StockFlow> returns, IEnumerable<StockMovement> moves)
    {
        int Eff(int company, int? wh) => wh ?? defaultByCompany.GetValueOrDefault(company);
        var res = new Dictionary<(int, int), decimal>();
        void Add(int item, int wh, decimal q) { res[(item, wh)] = res.GetValueOrDefault((item, wh)) + q; }
        var pol = policies.GroupBy(p => (p.CompanyId, p.ItemId)).ToDictionary(g => g.Key, g => g.First());
        foreach (var p in pol.Values) Add(p.ItemId, Eff(p.CompanyId, p.OpeningWarehouseId), p.Opening);
        bool Counts(int company, int item, DateTime date) => pol.TryGetValue((company, item), out var p) && date.Date >= p.TrackFrom.Date;
        foreach (var r in receipts.Where(r => Counts(r.CompanyId, r.ItemId, r.Date))) Add(r.ItemId, Eff(r.CompanyId, r.WarehouseId), r.Qty);
        foreach (var r in returns.Where(r => Counts(r.CompanyId, r.ItemId, r.Date))) Add(r.ItemId, Eff(r.CompanyId, r.WarehouseId), -r.Qty);
        foreach (var m in moves.Where(m => Counts(m.CompanyId, m.ItemId, m.Date)))
            Add(m.ItemId, Eff(m.CompanyId, m.WarehouseId), m.Type switch
            {
                StockMovementType.Issue or StockMovementType.TransferOut => -m.Quantity,
                _ => m.Quantity   // điều chỉnh có dấu, chuyển đến cộng
            });
        return res;
    }

    /// <summary>Tồn mọi mặt hàng đang theo dõi theo từng kho (trong phạm vi pháp nhân đang xem)</summary>
    public static async Task<Dictionary<(int Item, int Warehouse), decimal>> LoadAsync(EProcDbContext db, IReadOnlyCollection<int>? itemIds = null)
    {
        var pols = await db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive && (itemIds == null || itemIds.Contains(p.ItemId))).ToListAsync();
        var ids = pols.Select(p => p.ItemId).ToList();
        var defaults = (await db.Warehouses.AsNoTracking().Where(w => w.IsDefault).Select(w => new { w.CompanyId, w.Id }).ToListAsync()).ToDictionary(w => w.CompanyId, w => w.Id);
        var receipts = (await db.GoodsReceiptLines.AsNoTracking().Where(l => l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
            .Select(l => new { Item = l.PurchaseOrderLine!.ItemId!.Value, l.GoodsReceipt!.CompanyId, l.GoodsReceipt.WarehouseId, l.GoodsReceipt.ReceiptDate, l.QuantityAccepted }).ToListAsync())
            .Select(x => new StockFlow(x.Item, x.CompanyId, x.WarehouseId, x.ReceiptDate, x.QuantityAccepted)).ToList();
        var returns = (await db.VendorReturnLines.AsNoTracking().Where(l => l.VendorReturn!.Status == ReturnStatus.Confirmed && l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
            .Select(l => new { Item = l.PurchaseOrderLine!.ItemId!.Value, l.VendorReturn!.CompanyId, Wh = l.VendorReturn.WarehouseId ?? (l.VendorReturn.GoodsReceipt != null ? l.VendorReturn.GoodsReceipt.WarehouseId : null), At = l.VendorReturn.ConfirmedAt ?? l.VendorReturn.ReturnDate, l.Quantity }).ToListAsync())
            .Select(x => new StockFlow(x.Item, x.CompanyId, x.Wh, x.At, x.Quantity)).ToList();
        var moves = await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ItemId)).ToListAsync();
        return Compute(pols, defaults, receipts, returns, moves);
    }

    public static async Task<decimal> OnHandAsync(EProcDbContext db, int itemId, int warehouseId) =>
        (await LoadAsync(db, new[] { itemId })).GetValueOrDefault((itemId, warehouseId));

    /// <summary>Bảo đảm pháp nhân có kho mặc định (tạo "Kho chính" nếu chưa có); trả về kho mặc định</summary>
    public static async Task<Warehouse> EnsureDefaultAsync(EProcDbContext db, int companyId)
    {
        var w = await db.Warehouses.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.CompanyId == companyId && x.IsDefault);
        if (w != null) return w;
        var code = DefaultCode;
        if (await db.Warehouses.IgnoreQueryFilters().AnyAsync(x => x.CompanyId == companyId && x.Code == code)) code += "-1";
        w = new Warehouse { CompanyId = companyId, Code = code, Name = "Kho chính", IsDefault = true, IsActive = true };
        db.Warehouses.Add(w);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            // người khác vừa tạo cùng lúc: dùng kho đó
            db.Entry(w).State = EntityState.Detached;
            return await db.Warehouses.IgnoreQueryFilters().FirstAsync(x => x.CompanyId == companyId && x.IsDefault);
        }
        return w;
    }

    /// <summary>Số kiểm kê: chênh lệch &gt; 0 là thừa, &lt; 0 là thiếu. Dòng chưa đếm không điều chỉnh.</summary>
    public static List<(StocktakeLine Line, decimal Diff)> Variances(IEnumerable<StocktakeLine> lines) =>
        lines.Where(l => l.CountedQty.HasValue && l.CountedQty.Value != l.SystemQty).Select(l => (l, l.CountedQty!.Value - l.SystemQty)).ToList();

    /// <summary>Mặt hàng sẽ âm tồn nếu áp dụng điều chỉnh vào số tồn hiện tại của kho</summary>
    /// (một mặt hàng có thể có nhiều dòng theo lô: cộng chênh lệch các dòng của mặt hàng)
    public static List<StocktakeLine> WouldGoNegative(IEnumerable<StocktakeLine> lines, Func<int, decimal> onHand) =>
        Variances(lines).GroupBy(v => v.Line.ItemId).Where(g => onHand(g.Key) + g.Sum(v => v.Diff) < 0).Select(g => g.First().Line).ToList();
}
