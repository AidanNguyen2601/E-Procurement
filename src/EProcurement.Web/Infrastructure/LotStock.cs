using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một lô nhập (từ phiếu nhận, hoặc chuyển từ kho khác đến); Expiry null = không ghi hạn dùng</summary>
public record LotIn(string? LotNo, DateTime? Expiry, decimal Qty, DateTime ReceiptDate, string ReceiptNumber);

/// <summary>Lô còn trong một kho</summary>
public record LotLeft(int ItemId, int WarehouseId, string? LotNo, DateTime? Expiry, decimal Qty, string ReceiptNumber)
{
    /// <summary>Khóa chọn lô trên form: số lô + hạn dùng</summary>
    public string Key => LotStock.KeyOf(LotNo, Expiry);
}

/// <summary>Phần xuất lấy từ một lô; cả hai null = không ghi lô</summary>
public record LotPick(string? LotNo, DateTime? Expiry, decimal Qty);

/// <summary>
/// Tồn theo lô. Xuất kho, chuyển kho, trả NCC và điều chỉnh kiểm kê có ghi lô được trừ (hoặc cộng) đúng lô đó. Phần ra không ghi lô (chứng từ cũ,
/// người xuất chọn «không ghi lô») được ước tính theo nguyên tắc hết hạn trước xuất trước (FEFO). Hàng nhập không ghi lô lẫn hạn dùng coi như xuất sau cùng.
/// </summary>
public static class LotStock
{
    /// <summary>Lựa chọn trên form: để hệ thống chia theo hạn dùng / không ghi lô</summary>
    public const string Auto = "auto", None = "none";

    public static string KeyOf(string? lotNo, DateTime? expiry) => (expiry?.ToString("yyyyMMdd") ?? "") + "|" + (lotNo ?? "").Trim().ToUpperInvariant();

    public static List<(LotIn Lot, decimal Left)> Remaining(decimal onHand, IEnumerable<LotIn> lots, decimal withoutLot)
    {
        var res = new List<(LotIn, decimal)>();
        var left = onHand - Math.Max(0, withoutLot);   // hàng không ghi lô chiếm phần "xa nhất"
        foreach (var l in lots.Where(l => l.Qty > 0).OrderByDescending(l => l.Expiry ?? DateTime.MaxValue).ThenByDescending(l => l.ReceiptDate))
        {
            if (left <= 0) break;
            var q = Math.Min(left, l.Qty);
            res.Add((l, q)); left -= q;
        }
        res.Reverse();   // hạn gần trước
        return res;
    }

    /// <summary>
    /// Chia một lần ra kho theo lô. <paramref name="choice"/>: Auto = hết hạn trước ra trước; None = không ghi lô; khác = khóa của một lô.
    /// Khi <paramref name="skipExpired"/> (xuất dùng), lô đã hết hạn không tự động được lấy; phải chọn đích danh.
    /// </summary>
    public static (List<LotPick> Picks, string? Error) Allocate(decimal qty, string? choice, IEnumerable<LotLeft> lots, decimal onHand, DateTime date, bool skipExpired)
    {
        var own = lots.Where(l => l.Qty > 0).OrderBy(l => l.Expiry ?? DateTime.MaxValue).ToList();
        if (choice == None) return (new() { new LotPick(null, null, qty) }, null);
        if (!string.IsNullOrEmpty(choice) && choice != Auto)
        {
            var mine = own.Where(l => l.Key == choice).ToList();
            if (mine.Count == 0) return (new(), I18n.T("Lô đã chọn không còn trong kho này."));
            var have = mine.Sum(l => l.Qty);
            if (qty > have) return (new(), I18n.T("Lô {0} chỉ còn {1}.", mine[0].LotNo ?? mine[0].ReceiptNumber, have.ToQty()));
            return (new() { new LotPick(mine[0].LotNo, mine[0].Expiry, qty) }, null);
        }
        bool Expired(LotLeft l) => l.Expiry is DateTime e && e.Date < date.Date;
        if (skipExpired)
        {
            var expired = own.Where(Expired).Sum(l => l.Qty);
            if (expired > 0 && qty > onHand - expired)
                return (new(), I18n.T("Kho có {0} đã hết hạn dùng, chỉ còn {1} dùng được. Chọn đích danh lô nếu vẫn muốn xuất.", expired.ToQty(), Math.Max(0, onHand - expired).ToQty()));
        }
        var res = new List<LotPick>(); var need = qty;
        foreach (var l in own.Where(l => !skipExpired || !Expired(l)))
        {
            if (need <= 0) break;
            var q = Math.Min(need, l.Qty);
            res.Add(new LotPick(l.LotNo, l.Expiry, q)); need -= q;
        }
        if (need > 0) res.Add(new LotPick(null, null, need));   // phần hàng không ghi lô
        // cùng lô từ nhiều phiếu nhận: gộp một dòng
        return (res.GroupBy(p => KeyOf(p.LotNo, p.Expiry)).Select(g => new LotPick(g.First().LotNo, g.First().Expiry, g.Sum(p => p.Qty))).ToList(), null);
    }

    private sealed record In(int CompanyId, int Item, int Wh, string? LotNo, DateTime? Expiry, decimal Qty, DateTime Date, string Source);

    /// <summary>Lô còn trong kho của mọi mặt hàng đang theo dõi (pháp nhân đang xem)</summary>
    public static async Task<List<LotLeft>> LoadAsync(EProcDbContext db, IReadOnlyCollection<int>? itemIds = null)
    {
        var stock = await WarehouseStock.LoadAsync(db, itemIds);
        var ids = stock.Keys.Select(k => k.Item).Distinct().ToList();
        var defaults = (await db.Warehouses.AsNoTracking().Where(w => w.IsDefault).Select(w => new { w.CompanyId, w.Id }).ToListAsync()).ToDictionary(w => w.CompanyId, w => w.Id);
        var from = (await db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive && ids.Contains(p.ItemId)).Select(p => new { p.CompanyId, p.ItemId, p.TrackFrom }).ToListAsync())
            .GroupBy(p => (p.CompanyId, p.ItemId)).ToDictionary(g => g.Key, g => g.First().TrackFrom.Date);
        bool Counts(int company, int item, DateTime date) => from.TryGetValue((company, item), out var d) && date.Date >= d;

        var ins = (await db.GoodsReceiptLines.AsNoTracking().Where(l => l.QuantityAccepted > 0 && l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
                .Select(l => new { Item = l.PurchaseOrderLine!.ItemId!.Value, l.GoodsReceipt!.CompanyId, l.GoodsReceipt.WarehouseId, l.GoodsReceipt.ReceiptDate, l.GoodsReceipt.Number, l.LotNo, l.ExpiryDate, l.QuantityAccepted }).ToListAsync())
            .Select(l => new In(l.CompanyId, l.Item, l.WarehouseId ?? defaults.GetValueOrDefault(l.CompanyId), l.LotNo, l.ExpiryDate?.Date, l.QuantityAccepted, l.ReceiptDate, l.Number)).ToList();
        var moves = await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ItemId) && (m.LotNo != null || m.LotExpiry != null))
            .Select(m => new { m.CompanyId, m.ItemId, m.WarehouseId, m.Type, m.Quantity, m.Date, m.LotNo, m.LotExpiry, m.Note }).ToListAsync();
        ins.AddRange(moves.Where(m => m.Type == StockMovementType.TransferIn || m.Type == StockMovementType.Adjust && m.Quantity > 0)
            .Select(m => new In(m.CompanyId, m.ItemId, m.WarehouseId ?? defaults.GetValueOrDefault(m.CompanyId), m.LotNo, m.LotExpiry?.Date, m.Quantity, m.Date, m.Note ?? "")));
        var outRows = moves.Where(m => (m.Type is StockMovementType.Issue or StockMovementType.TransferOut || m.Type == StockMovementType.Adjust && m.Quantity < 0) && Counts(m.CompanyId, m.ItemId, m.Date))
            .Select(m => (m.ItemId, Wh: m.WarehouseId ?? defaults.GetValueOrDefault(m.CompanyId), Key: KeyOf(m.LotNo, m.LotExpiry), Qty: Math.Abs(m.Quantity))).ToList();
        // trả NCC đã xác nhận có ghi lô: ra khỏi kho xuất trả
        outRows.AddRange((await db.VendorReturnLines.AsNoTracking().Where(l => l.VendorReturn!.Status == ReturnStatus.Confirmed && (l.LotNo != null || l.LotExpiry != null) && l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
                .Select(l => new { Item = l.PurchaseOrderLine!.ItemId!.Value, l.VendorReturn!.CompanyId, Wh = l.VendorReturn.WarehouseId ?? (l.VendorReturn.GoodsReceipt != null ? l.VendorReturn.GoodsReceipt.WarehouseId : null),
                    At = l.VendorReturn.ConfirmedAt ?? l.VendorReturn.ReturnDate, l.LotNo, l.LotExpiry, l.Quantity }).ToListAsync())
            .Where(l => Counts(l.CompanyId, l.Item, l.At)).Select(l => (l.Item, l.Wh ?? defaults.GetValueOrDefault(l.CompanyId), KeyOf(l.LotNo, l.LotExpiry), l.Quantity)));
        var outs = outRows.GroupBy(o => (o.ItemId, o.Wh, o.Key)).ToDictionary(g => g.Key, g => g.Sum(o => o.Qty));

        var res = new List<LotLeft>();
        foreach (var g in ins.Where(l => Counts(l.CompanyId, l.Item, l.Date)).GroupBy(l => (l.Item, l.Wh)))
        {
            static bool HasLot(In l) => l.Expiry != null || !string.IsNullOrWhiteSpace(l.LotNo);
            if (!g.Any(HasLot)) continue;
            // trừ đúng lô phần đã ghi lô khi ra; một lô nhập nhiều lần thì trừ lần nhập trước
            var net = new List<LotIn>();
            foreach (var lot in g.Where(HasLot).GroupBy(l => KeyOf(l.LotNo, l.Expiry)))
            {
                var used = outs.GetValueOrDefault((g.Key.Item, g.Key.Wh, lot.Key));
                foreach (var l in lot.OrderBy(l => l.Date))
                {
                    var take = Math.Min(used, l.Qty); used -= take;
                    if (l.Qty > take) net.Add(new LotIn(l.LotNo, l.Expiry, l.Qty - take, l.Date, l.Source));
                }
            }
            foreach (var (lot, left) in Remaining(stock.GetValueOrDefault((g.Key.Item, g.Key.Wh)), net, g.Where(l => !HasLot(l)).Sum(l => l.Qty)))
                res.Add(new LotLeft(g.Key.Item, g.Key.Wh, lot.LotNo, lot.Expiry, left, lot.ReceiptNumber));
        }
        // một lô nhập nhiều lần (phiếu nhận, chuyển đến, kiểm kê thừa) hiện thành một dòng
        return res.GroupBy(l => (l.ItemId, l.WarehouseId, l.Key)).Select(g => g.First() with { Qty = g.Sum(l => l.Qty) }).OrderBy(l => l.Expiry ?? DateTime.MaxValue).ToList();
    }

    /// <summary>Lô nên xuất trước của một mặt hàng trong kho (hạn gần nhất còn hàng); null nếu không có lô</summary>
    public static LotLeft? First(IEnumerable<LotLeft> lots, int itemId, int warehouseId) =>
        lots.Where(l => l.ItemId == itemId && l.WarehouseId == warehouseId).MinBy(l => l.Expiry ?? DateTime.MaxValue);
}
