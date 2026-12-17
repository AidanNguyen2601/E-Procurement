using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public enum ValKind { Opening = 0, Receipt = 1, Adjust = 2, Return = 3, Issue = 4 }

/// <summary>Một biến động có giá trị: nhập có đơn giá; các loại khác xuất / điều chỉnh theo giá bình quân tại thời điểm đó</summary>
public record ValFlow(int CompanyId, int ItemId, DateTime Date, ValKind Kind, decimal Qty, decimal UnitCost = 0, int? MovementId = null);

public record ItemValue(decimal Qty, decimal Value, decimal AvgCost);

public class ValuationResult
{
    /// <summary>(Pháp nhân, mặt hàng) → số lượng, giá trị, đơn giá bình quân hiện tại</summary>
    public Dictionary<(int Company, int Item), ItemValue> Items { get; } = new();
    /// <summary>Giá vốn của từng phiếu xuất / điều chỉnh (Id của StockMovement)</summary>
    public Dictionary<int, decimal> MovementCost { get; } = new();
    public decimal TotalValue => Items.Values.Sum(v => v.Value);
}

/// <summary>
/// Giá trị tồn kho theo phương pháp bình quân gia quyền di động, tính theo mặt hàng trong từng pháp nhân (không tách theo kho:
/// chuyển kho không đổi giá trị). Nhập theo đơn giá lúc nhận (đơn giá PO trước VAT, VND); tồn đầu kỳ theo đơn giá đầu kỳ, thiếu thì lấy giá tham khảo;
/// xuất, trả NCC và điều chỉnh kiểm kê tính theo đơn giá bình quân tại thời điểm phát sinh. Trong cùng ngày: nhập trước, xuất sau.
/// </summary>
public static class StockValuation
{
    public static ValuationResult Compute(IEnumerable<ValFlow> flows)
    {
        var res = new ValuationResult();
        foreach (var g in flows.GroupBy(f => (f.CompanyId, f.ItemId)))
        {
            decimal qty = 0, value = 0, avg = 0;
            foreach (var f in g.OrderBy(f => f.Date.Date).ThenBy(f => f.Kind).ThenBy(f => f.MovementId ?? 0))
            {
                if (f.Kind is ValKind.Opening or ValKind.Receipt || (f.Kind == ValKind.Adjust && f.Qty > 0 && qty <= 0))
                {
                    var cost = f.Kind == ValKind.Adjust ? avg : f.UnitCost;
                    if (qty < 0) { qty = 0; value = 0; }   // tồn âm trước đó (thiếu chứng từ): bắt đầu lại từ lần nhập này
                    qty += f.Qty; value += f.Qty * cost;
                    if (f.MovementId is int m0) res.MovementCost[m0] = Math.Round(f.Qty * cost, 0);
                }
                else
                {
                    // ra (xuất, trả, điều chỉnh âm) hoặc điều chỉnh dương khi còn tồn: theo bình quân hiện tại
                    var delta = f.Kind == ValKind.Adjust ? f.Qty : -f.Qty;
                    var cost = Math.Round(Math.Abs(delta) * avg, 0);
                    qty += delta; value += Math.Sign(delta) * cost;
                    if (f.MovementId is int m) res.MovementCost[m] = cost;
                }
                if (qty <= 0) value = 0;
                else avg = value / qty;
            }
            res.Items[g.Key] = new ItemValue(qty, Math.Round(Math.Max(0, value), 0), Math.Round(avg, 2));
        }
        return res;
    }

    /// <summary>Giá trị tồn của các mặt hàng đang theo dõi (pháp nhân đang xem)</summary>
    /// <param name="asOf">Tính đến hết ngày này (khóa sổ); null = đến hiện tại</param>
    public static async Task<ValuationResult> LoadAsync(EProcDbContext db, DateTime? asOf = null)
    {
        var pols = await db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive)
            .Select(p => new { p.CompanyId, p.ItemId, p.TrackFrom, p.Opening, p.OpeningUnitCost, Ref = p.Item!.ReferencePrice }).ToListAsync();
        var ids = pols.Select(p => p.ItemId).Distinct().ToList();
        var flows = new List<ValFlow>();
        flows.AddRange(pols.Where(p => p.Opening > 0).Select(p => new ValFlow(p.CompanyId, p.ItemId, p.TrackFrom, ValKind.Opening, p.Opening, p.OpeningUnitCost ?? p.Ref)));
        var receipts = await db.GoodsReceiptLines.AsNoTracking().Where(l => l.QuantityAccepted > 0 && l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
            .Select(l => new { l.GoodsReceipt!.CompanyId, Item = l.PurchaseOrderLine!.ItemId!.Value, l.GoodsReceipt.ReceiptDate, l.QuantityAccepted, Price = l.UnitCost ?? l.PurchaseOrderLine.UnitPrice }).ToListAsync();
        flows.AddRange(receipts.Select(r => new ValFlow(r.CompanyId, r.Item, r.ReceiptDate, ValKind.Receipt, r.QuantityAccepted, r.Price)));
        var returns = await db.VendorReturnLines.AsNoTracking().Where(l => l.VendorReturn!.Status == ReturnStatus.Confirmed && l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
            .Select(l => new { l.VendorReturn!.CompanyId, Item = l.PurchaseOrderLine!.ItemId!.Value, At = l.VendorReturn.ConfirmedAt ?? l.VendorReturn.ReturnDate, l.Quantity }).ToListAsync();
        flows.AddRange(returns.Select(r => new ValFlow(r.CompanyId, r.Item, r.At, ValKind.Return, r.Quantity)));
        var moves = await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ItemId) && (m.Type == StockMovementType.Issue || m.Type == StockMovementType.Adjust))
            .Select(m => new { m.Id, m.CompanyId, m.ItemId, m.Date, m.Type, m.Quantity }).ToListAsync();
        flows.AddRange(moves.Select(m => new ValFlow(m.CompanyId, m.ItemId, m.Date, m.Type == StockMovementType.Issue ? ValKind.Issue : ValKind.Adjust, m.Quantity, 0, m.Id)));
        // chỉ tính từ ngày bắt đầu theo dõi của mặt hàng (giống số lượng tồn)
        var from = pols.GroupBy(p => (p.CompanyId, p.ItemId)).ToDictionary(g => g.Key, g => g.First().TrackFrom.Date);
        return Compute(flows.Where(f => from.TryGetValue((f.CompanyId, f.ItemId), out var d) && f.Date.Date >= d && (asOf == null || f.Date.Date <= asOf.Value.Date)));
    }
}
