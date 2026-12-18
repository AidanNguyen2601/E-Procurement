using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Phân bổ chi phí mua hàng vào các dòng phiếu nhận (thuần tính toán để kiểm thử)</summary>
public static class LandedCostRules
{
    public record Basis(int LineId, decimal Qty, decimal Value);

    /// <summary>Chia số tiền theo giá trị (hoặc số lượng) của dòng; phần lẻ làm tròn dồn vào dòng lớn nhất để tổng đúng bằng số tiền.
    /// Theo giá trị mà mọi dòng đều 0 đồng thì chia theo số lượng.</summary>
    public static List<(int LineId, decimal Amount)> Allocate(decimal amount, IReadOnlyList<Basis> lines, AllocationMethod method)
    {
        var use = lines.Where(l => l.Qty > 0).ToList();
        if (amount <= 0 || use.Count == 0) return new();
        var byQty = method == AllocationMethod.ByQuantity || use.Sum(l => l.Value) <= 0;
        var w = use.Select(l => byQty ? l.Qty : l.Value).ToList();
        var total = w.Sum();
        var res = use.Select((l, i) => (l.LineId, Amount: Math.Round(amount * w[i] / total, 0, MidpointRounding.AwayFromZero))).ToList();
        var diff = amount - res.Sum(x => x.Amount);
        if (diff != 0) { var k = w.IndexOf(w.Max()); res[k] = (res[k].LineId, res[k].Amount + diff); }
        return res.Where(x => x.Amount != 0).ToList();
    }

    public static string? Validate(decimal amount, decimal vat, DateTime date, DateTime receiptDate)
    {
        if (amount <= 0) return "Nhập số tiền chi phí lớn hơn 0.";
        if (vat < 0) return "Thuế GTGT không được âm.";
        if (vat > amount) return "Thuế GTGT lớn hơn số tiền chi phí – kiểm tra lại.";
        if (date.Date > DateTime.Today) return "Ngày chứng từ không được ở tương lai.";
        if (date.Date < receiptDate.Date) return "Ngày chứng từ chi phí không được trước ngày nhận hàng.";
        return null;
    }
}

/// <summary>Khấu hao / phân bổ đường thẳng theo tháng: tháng bắt đầu khấu hao tính đủ tháng; dừng ở tháng thanh lý (không tính tháng thanh lý)</summary>
public static class AssetDepreciation
{
    public static decimal Monthly(FixedAsset a) => a.UsefulLifeMonths <= 0 ? a.Cost : Math.Round(a.Cost / a.UsefulLifeMonths, 0);

    /// <summary>Số tháng đã khấu hao tính đến hết tháng của ngày asOf</summary>
    public static int Months(FixedAsset a, DateTime asOf)
    {
        var end = a.Status == AssetStatus.Disposed && a.DisposedDate is DateTime d && d < asOf ? d.AddMonths(-1) : asOf;
        var n = (end.Year - a.DepreciationStart.Year) * 12 + end.Month - a.DepreciationStart.Month + 1;
        return Math.Clamp(n, 0, Math.Max(1, a.UsefulLifeMonths));
    }

    /// <summary>Hao mòn lũy kế đến hết tháng của asOf; tháng cuối cùng lấy phần còn lại để tổng đúng bằng nguyên giá</summary>
    public static decimal Accumulated(FixedAsset a, DateTime asOf)
    {
        var n = Months(a, asOf);
        return n >= a.UsefulLifeMonths ? a.Cost : Math.Min(a.Cost, n * Monthly(a));
    }

    public static decimal Remaining(FixedAsset a, DateTime asOf) => a.Cost - Accumulated(a, asOf);

    /// <summary>Khấu hao phát sinh trong khoảng [from, to] (theo tháng)</summary>
    public static decimal ForPeriod(FixedAsset a, DateTime from, DateTime to) =>
        Accumulated(a, to) - (from.Date <= a.DepreciationStart.Date ? 0 : Accumulated(a, new DateTime(from.Year, from.Month, 1).AddDays(-1)));
}
