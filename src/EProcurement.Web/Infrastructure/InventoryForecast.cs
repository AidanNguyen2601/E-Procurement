using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public enum StockState { [System.ComponentModel.DataAnnotations.Display(Name = "Đủ hàng")] Ok = 1, [System.ComponentModel.DataAnnotations.Display(Name = "Cần đặt hàng")] Reorder = 2, [System.ComponentModel.DataAnnotations.Display(Name = "Dưới tồn an toàn")] Critical = 3 }

public record StockRow(Item Item, ItemStockPolicy Policy, decimal OnHand, decimal OnOrder, StockState State, decimal Suggested, decimal? DaysCover, decimal AvgMonthlyUse)
{
    public decimal Position => OnHand + OnOrder;
}

/// <summary>Quy tắc tồn kho thuần: phân loại trạng thái, số lượng đề xuất đặt thêm</summary>
public static class Stock
{
    /// <summary>Dưới tồn an toàn → nghiêm trọng; (tồn + đang về) ≤ điểm đặt hàng lại → cần đặt; còn lại đủ hàng</summary>
    public static StockState Classify(decimal onHand, decimal onOrder, ItemStockPolicy p)
    {
        if (p.SafetyStock > 0 && onHand <= p.SafetyStock) return StockState.Critical;
        if (p.ReorderPoint > 0 && onHand + onOrder <= p.ReorderPoint) return StockState.Reorder;
        return StockState.Ok;
    }

    /// <summary>Số lượng đề xuất: theo lô đặt cố định; nếu chưa đặt lô thì bổ sung để đạt 2 lần điểm đặt hàng lại</summary>
    public static decimal Suggest(decimal onHand, decimal onOrder, ItemStockPolicy p)
    {
        if (Classify(onHand, onOrder, p) == StockState.Ok) return 0;
        var need = p.ReorderQty > 0 ? p.ReorderQty : Math.Max(0, p.ReorderPoint * 2 - (onHand + onOrder));
        // một lô chưa đủ đưa vị thế vượt điểm đặt hàng lại thì lấy số bội của lô
        if (p.ReorderQty > 0) while (onHand + onOrder + need <= p.ReorderPoint) need += p.ReorderQty;
        return Math.Round(need, 2);
    }

    public static decimal? DaysOfCover(decimal onHand, decimal avgMonthlyUse) => avgMonthlyUse <= 0 ? null : Math.Round(onHand / (avgMonthlyUse / 30m), 0);

    /// <summary>Tồn thực tế = đầu kỳ + nhập (đạt) − xuất ± điều chỉnh</summary>
    public static decimal OnHand(ItemStockPolicy p, decimal received, IEnumerable<StockMovement> moves) =>
        p.Opening + received - moves.Where(m => m.Type == StockMovementType.Issue).Sum(m => m.Quantity) + moves.Where(m => m.Type == StockMovementType.Adjust).Sum(m => m.Quantity);

    public static async Task<List<StockRow>> LoadAsync(EProcDbContext db, DateTime today, int? itemId = null)
    {
        var pols = await db.ItemStockPolicies.AsNoTracking().Include(p => p.Item).Where(p => p.IsActive && (itemId == null || p.ItemId == itemId)).ToListAsync();
        var ids = pols.Select(p => p.ItemId).ToList();
        var recv = (await db.GoodsReceiptLines.AsNoTracking().Where(l => l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
                .Select(l => new { Item = l.PurchaseOrderLine!.ItemId!.Value, l.GoodsReceipt!.ReceiptDate, l.QuantityAccepted }).ToListAsync())
            .GroupBy(x => x.Item).ToDictionary(g => g.Key, g => g.ToList());
        // Hàng đã trả NCC (NCC đã xác nhận nhận lại) làm giảm tồn
        var returned = (await db.VendorReturnLines.AsNoTracking().Where(l => l.VendorReturn!.Status == ReturnStatus.Confirmed && l.PurchaseOrderLine!.ItemId != null && ids.Contains(l.PurchaseOrderLine.ItemId.Value))
                .Select(l => new { Item = l.PurchaseOrderLine!.ItemId!.Value, At = l.VendorReturn!.ConfirmedAt ?? l.VendorReturn.ReturnDate, l.Quantity }).ToListAsync())
            .GroupBy(x => x.Item).ToDictionary(g => g.Key, g => g.ToList());
        var moves = (await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ItemId)).ToListAsync()).GroupBy(m => m.ItemId).ToDictionary(g => g.Key, g => g.ToList());
        var open = (await db.PurchaseOrderLines.AsNoTracking().Where(l => l.ItemId != null && ids.Contains(l.ItemId.Value) && l.PurchaseOrder!.Status >= PoStatus.Approved && l.PurchaseOrder.Status < PoStatus.Received)
                .Select(l => new { Item = l.ItemId!.Value, Left = l.Quantity - l.ReceivedQuantity }).ToListAsync())
            .GroupBy(x => x.Item).ToDictionary(g => g.Key, g => Math.Max(0, g.Sum(x => x.Left)));
        var rows = new List<StockRow>();
        foreach (var p in pols)
        {
            var r = recv.GetValueOrDefault(p.ItemId)?.Where(x => x.ReceiptDate.Date >= p.TrackFrom.Date).Sum(x => x.QuantityAccepted) ?? 0;
            r -= returned.GetValueOrDefault(p.ItemId)?.Where(x => x.At.Date >= p.TrackFrom.Date).Sum(x => x.Quantity) ?? 0;
            var mv = moves.GetValueOrDefault(p.ItemId) ?? new();
            var onHand = OnHand(p, r, mv.Where(m => m.Date.Date >= p.TrackFrom.Date));
            var onOrder = open.GetValueOrDefault(p.ItemId);
            var since = today.AddMonths(-3);
            var use = mv.Where(m => m.Type == StockMovementType.Issue && m.Date >= since).Sum(m => m.Quantity) / 3m;
            rows.Add(new StockRow(p.Item!, p, onHand, onOrder, Classify(onHand, onOrder, p), Suggest(onHand, onOrder, p), DaysOfCover(onHand, use), Math.Round(use, 2)));
        }
        return rows.OrderByDescending(r => r.State).ThenBy(r => r.Item.Name).ToList();
    }
}

public record ForecastResult(string Method, decimal[] Forecast, decimal Mae, decimal Sigma, decimal AvgMonthly, decimal[] Fitted);

/// <summary>Dự báo nhu cầu theo tháng bằng phương pháp đơn giản, kiểm chứng ngược: bình quân trượt 3 kỳ, san bằng mũ, Holt (xu hướng giảm dần). Chọn phương pháp có sai số tuyệt đối trung bình thấp nhất.</summary>
public static class DemandForecast
{
    public const int MinPoints = 4;

    public static ForecastResult? Run(IReadOnlyList<decimal> y, int horizon = 3)
    {
        if (y.Count < MinPoints) return null;
        ForecastResult? best = null;
        void Consider(string name, Func<IReadOnlyList<decimal>, int, (decimal[] fit, decimal[] fc)> f)
        {
            var (fit, fc) = f(y, horizon);
            var errs = Enumerable.Range(2, y.Count - 2).Select(i => Math.Abs(y[i] - fit[i])).ToList();   // bỏ 2 kỳ đầu (khởi tạo)
            var mae = errs.Count == 0 ? decimal.MaxValue : errs.Average();
            if (best == null || mae < best.Mae)
            {
                var resid = Enumerable.Range(2, y.Count - 2).Select(i => (double)(y[i] - fit[i])).ToList();
                var sigma = resid.Count < 2 ? 0 : Math.Sqrt(resid.Sum(r => r * r) / (resid.Count - 1));
                best = new ForecastResult(name, fc.Select(v => Math.Max(0, Math.Round(v, 2))).ToArray(), Math.Round(mae, 2), Math.Round((decimal)sigma, 2), Math.Round(y.Average(), 2), fit);
            }
        }
        Consider("Bình quân trượt 3 kỳ", MovingAverage);
        foreach (var a in new[] { 0.2m, 0.4m, 0.6m, 0.8m }) Consider($"San bằng mũ (α={a})", (s, h) => Ses(s, h, a));
        foreach (var (a, b) in new[] { (0.4m, 0.2m), (0.6m, 0.3m) }) Consider($"Holt có xu hướng (α={a}, β={b})", (s, h) => HoltDamped(s, h, a, b));
        return best;
    }

    private static (decimal[] fit, decimal[] fc) MovingAverage(IReadOnlyList<decimal> y, int h)
    {
        var fit = new decimal[y.Count];
        for (var i = 0; i < y.Count; i++) fit[i] = i == 0 ? y[0] : y.Skip(Math.Max(0, i - 3)).Take(Math.Min(3, i)).Average();
        var ext = y.ToList(); var fc = new decimal[h];
        for (var k = 0; k < h; k++) { fc[k] = ext.Skip(ext.Count - 3).Average(); ext.Add(fc[k]); }
        return (fit, fc);
    }

    private static (decimal[] fit, decimal[] fc) Ses(IReadOnlyList<decimal> y, int h, decimal a)
    {
        var fit = new decimal[y.Count]; var level = y[0]; fit[0] = y[0];
        for (var i = 1; i < y.Count; i++) { fit[i] = level; level = a * y[i] + (1 - a) * level; }
        return (fit, Enumerable.Repeat(level, h).ToArray());
    }

    private static (decimal[] fit, decimal[] fc) HoltDamped(IReadOnlyList<decimal> y, int h, decimal a, decimal b)
    {
        const decimal phi = 0.9m;
        var fit = new decimal[y.Count]; var level = y[0]; var trend = y[1] - y[0]; fit[0] = y[0];
        for (var i = 1; i < y.Count; i++)
        {
            fit[i] = level + phi * trend;
            var prev = level; level = a * y[i] + (1 - a) * (level + phi * trend); trend = b * (level - prev) + (1 - b) * phi * trend;
        }
        var fc = new decimal[h]; decimal damp = 0;
        for (var k = 0; k < h; k++) { damp += (decimal)Math.Pow((double)phi, k + 1); fc[k] = level + damp * trend; }
        return (fit, fc);
    }

    /// <summary>Điểm đặt hàng lại đề xuất = nhu cầu trong thời gian giao hàng + tồn an toàn (mức phục vụ ~95%, z = 1,65)</summary>
    public static (decimal ReorderPoint, decimal Safety) SuggestPolicy(ForecastResult f, int leadTimeDays)
    {
        var monthly = f.Forecast.Length > 0 ? f.Forecast.Average() : f.AvgMonthly;
        var daily = monthly / 30m;
        var lt = Math.Max(1, leadTimeDays);
        var safety = Math.Round(1.65m * f.Sigma / (decimal)Math.Sqrt(30) * (decimal)Math.Sqrt(lt), 0, MidpointRounding.AwayFromZero);
        return (Math.Round(daily * lt + safety, 0, MidpointRounding.AwayFromZero), safety);
    }

    /// <summary>Chuỗi nhu cầu theo tháng (cũ → mới) cho <paramref name="months"/> tháng gần nhất, tháng hiện tại chưa đủ nên không tính</summary>
    public static decimal[] MonthlySeries(IEnumerable<(DateTime Date, decimal Qty)> events, DateTime today, int months = 12)
    {
        var start = new DateTime(today.Year, today.Month, 1).AddMonths(-months);
        var arr = new decimal[months];
        foreach (var (d, q) in events)
        {
            var idx = (d.Year - start.Year) * 12 + d.Month - start.Month;
            if (idx >= 0 && idx < months) arr[idx] += q;
        }
        return arr;
    }
}
