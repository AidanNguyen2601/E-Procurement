using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một lần đổi đơn giá của dòng đơn hàng đã có hiệu lực</summary>
public record PriceStep(int LineId, decimal OldPrice, decimal NewPrice, DateTime AppliedAt);

/// <summary>Một dòng hóa đơn thường (không phải hóa đơn điều chỉnh) đã ghi nhận</summary>
public record BilledLine(int InvoiceId, int LineId, decimal Quantity, decimal Price, DateTime At);

/// <summary>
/// Chênh lệch tiền hàng (trước VAT) do đổi giá sau khi đã có hóa đơn. Net &gt; 0: bên mua còn phải trả thêm (NCC xuất hóa đơn điều chỉnh tăng);
/// Net &lt; 0: NCC phải giảm trừ (hóa đơn ghi có loại Điều chỉnh giá).
/// </summary>
public record PriceGap(decimal Difference, decimal Credited, decimal Supplemented, IReadOnlyDictionary<int, decimal> ByLine, IReadOnlyList<int> InvoiceIds)
{
    public static readonly PriceGap None = new(0, 0, 0, new Dictionary<int, decimal>(), Array.Empty<int>());
    public decimal Net => Difference + Credited - Supplemented;
}

public static class PriceSettlement
{
    /// <summary>
    /// Chênh lệch của một dòng hóa đơn: so giá PO lúc lập hóa đơn với giá PO hiện tại. Phần NCC đã tính theo giá mới thì không tính lại,
    /// phần Giám đốc đã chấp nhận cao hơn giá PO cũ cũng giữ nguyên.
    /// </summary>
    public static decimal LineDifference(BilledLine b, IEnumerable<PriceStep> steps)
    {
        var after = steps.Where(s => s.LineId == b.LineId && s.AppliedAt > b.At).OrderBy(s => s.AppliedAt).ToList();
        if (after.Count == 0) return 0;
        var was = after[0].OldPrice; var now = after[^1].NewPrice;
        var per = now > was ? Math.Max(0, now - Math.Max(was, b.Price)) : now < was ? -Math.Max(0, Math.Min(was, b.Price) - now) : 0;
        return Math.Round(per * b.Quantity, 0);
    }

    public static PriceGap Compute(IReadOnlyList<PriceStep> steps, IReadOnlyList<BilledLine> billed, decimal credited, decimal supplemented)
    {
        if (steps.Count == 0) return PriceGap.None;
        var diffs = billed.Select(b => (b.InvoiceId, b.LineId, Value: LineDifference(b, steps))).Where(x => x.Value != 0).ToList();
        return new PriceGap(diffs.Sum(d => d.Value), credited, supplemented, diffs.GroupBy(d => d.LineId).ToDictionary(g => g.Key, g => g.Sum(d => d.Value)), diffs.Select(d => d.InvoiceId).Distinct().ToList());
    }

    /// <param name="excludeInvoiceId">Bỏ qua hóa đơn điều chỉnh đang được đối chiếu</param>
    public static async Task<PriceGap> LoadAsync(EProcDbContext db, int poId, int excludeInvoiceId = 0)
    {
        var steps = (await db.PurchaseOrderChangeLines.AsNoTracking()
                .Where(l => l.PurchaseOrderChange!.PurchaseOrderId == poId && l.PurchaseOrderChange.Status == PoChangeStatus.Applied && !l.IsNew && l.PurchaseOrderLineId != null && l.OldPrice != l.NewPrice)
                .Select(l => new { Line = l.PurchaseOrderLineId!.Value, l.OldPrice, l.NewPrice, At = l.PurchaseOrderChange!.AppliedAt ?? l.PurchaseOrderChange.DecidedAt ?? l.PurchaseOrderChange.RequestedAt }).ToListAsync())
            .Select(x => new PriceStep(x.Line, x.OldPrice, x.NewPrice, x.At)).ToList();
        if (steps.Count == 0) return PriceGap.None;
        var billed = (await db.InvoiceLines.AsNoTracking().Where(l => l.Invoice!.PurchaseOrderId == poId && l.Invoice.Status != InvoiceStatus.Rejected && !l.Invoice.IsPriceAdjustment)
                .Select(l => new { l.InvoiceId, l.PurchaseOrderLineId, l.Quantity, l.UnitPrice, l.Invoice!.CreatedAt }).ToListAsync())
            .Select(x => new BilledLine(x.InvoiceId, x.PurchaseOrderLineId, x.Quantity, x.UnitPrice, x.CreatedAt)).ToList();
        var first = steps.Min(s => s.AppliedAt);
        var credited = await db.VendorCreditNotes.AsNoTracking().Where(c => c.PurchaseOrderId == poId && c.Kind == CreditNoteKind.PriceAdjustment && c.Status != CreditNoteStatus.Rejected && c.CreatedAt > first).SumAsync(c => (decimal?)c.SubTotal) ?? 0;
        var supplemented = await db.Invoices.AsNoTracking().Where(i => i.PurchaseOrderId == poId && i.IsPriceAdjustment && i.Status != InvoiceStatus.Rejected && i.Id != excludeInvoiceId).SumAsync(i => (decimal?)i.SubTotal) ?? 0;
        return Compute(steps, billed, credited, supplemented);
    }

    /// <summary>Chia số tiền điều chỉnh về các dòng tăng giá theo tỷ lệ (dòng cuối nhận phần lẻ) để hạch toán đúng nhóm hàng</summary>
    public static List<(int LineId, decimal Amount)> Allocate(PriceGap gap, decimal amount)
    {
        var up = gap.ByLine.Where(x => x.Value > 0).OrderBy(x => x.Key).ToList();
        var total = up.Sum(x => x.Value); var left = amount; var r = new List<(int, decimal)>();
        for (var i = 0; i < up.Count; i++)
        {
            var a = i == up.Count - 1 ? left : Math.Round(amount * up[i].Value / total, 0);
            left -= a; r.Add((up[i].Key, a));
        }
        return r;
    }
}
