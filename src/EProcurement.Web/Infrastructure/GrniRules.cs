namespace EProcurement.Web.Infrastructure;

/// <summary>Một dòng PO: số nhận, số trả, số đã có hóa đơn và các lần nhận (để tính tuổi nợ)</summary>
public record GrniInput(int PoLineId, decimal UnitPrice, decimal VatPercent, List<(DateTime Date, decimal Qty)> Receipts, decimal Returned, decimal Invoiced);

public record GrniRow(int PoLineId, decimal Received, decimal Returned, decimal Invoiced, decimal UncoveredQty, decimal Amount, decimal Vat, int AgeDays, decimal Bucket0, decimal Bucket31, decimal Bucket61, decimal Bucket91);

/// <summary>
/// Dự phòng chi phí hàng đã nhận chưa có hóa đơn (GRNI): số lượng đã nhận đạt, trừ hàng trả đã xác nhận, trừ số đã có hóa đơn (không tính hóa đơn bị từ chối).
/// Phần còn lại được coi là của các lần nhận mới nhất (hóa đơn thanh toán các lần nhận cũ trước – FIFO) để tính tuổi nợ.
/// </summary>
public static class GrniRules
{
    public static GrniRow Compute(GrniInput i, DateTime asOf)
    {
        var received = i.Receipts.Where(r => r.Date.Date <= asOf.Date).Sum(r => r.Qty);
        var open = Math.Max(0, received - i.Returned - i.Invoiced);
        decimal b0 = 0, b31 = 0, b61 = 0, b91 = 0; var left = open; var oldest = asOf.Date;
        foreach (var r in i.Receipts.Where(r => r.Date.Date <= asOf.Date).OrderByDescending(r => r.Date))
        {
            if (left <= 0) break;
            var take = Math.Min(left, r.Qty); left -= take; oldest = r.Date.Date;
            var amt = take * i.UnitPrice; var age = (asOf.Date - r.Date.Date).Days;
            if (age <= 30) b0 += amt; else if (age <= 60) b31 += amt; else if (age <= 90) b61 += amt; else b91 += amt;
        }
        var amount = Math.Round(open * i.UnitPrice, 0);
        return new GrniRow(i.PoLineId, received, i.Returned, i.Invoiced, open, amount, Math.Round(amount * i.VatPercent / 100m, 0), open > 0 ? (asOf.Date - oldest).Days : 0,
            Math.Round(b0, 0), Math.Round(b31, 0), Math.Round(b61, 0), Math.Round(b91, 0));
    }
}
