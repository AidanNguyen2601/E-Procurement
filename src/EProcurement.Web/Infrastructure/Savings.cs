using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Mục tiêu tiết kiệm theo năm (Thiết lập lưu ở AppSettings)</summary>
public class SavingsSettings
{
    public Dictionary<int, decimal> AnnualTargets { get; set; } = new();
}

public record SavingsTotals(int Count, decimal Baseline, decimal Identified, decimal Validated, decimal Realized, decimal Overrun)
{
    public decimal Pct => Baseline == 0 ? 0 : Math.Round(Identified * 100 / Baseline, 1);
}

public record SavingsSync(int Created, int Updated, int Realized);

/// <summary>
/// Tiết kiệm có căn cứ: đường cơ sở (dự toán của gói) so với giá chọn; Kế toán xác nhận; "thực hiện" khi gói đóng, tính theo
/// chi thực tế trên cùng khối lượng. Tiết kiệm âm (chi vượt cơ sở) được tách riêng thành "vượt cơ sở", không bù vào tiết kiệm.
/// </summary>
public static class Savings
{
    public static bool IsActive(SavingsEntry e) => e.Status != SavingsStatus.Rejected;

    /// <summary>Dựng khoản tiết kiệm từ số liệu gói (null nếu chưa chọn nhà thầu hoặc thiếu cơ sở)</summary>
    public static SavingsEntry? Draft(PackageActualsView v)
    {
        if (!v.HasSelection || v.Result.AwardPrice <= 0) return null;
        var baseline = v.Result.EstTotal > 0 ? v.Result.EstTotal : v.Package.Budget;
        if (baseline <= 0) return null;
        var p = v.Package;
        var date = v.Contract?.SignedDate ?? v.Tender?.OpenedAt ?? v.Orders.Select(o => (DateTime?)o.OrderDate).Min() ?? p.CreatedAt;
        var title = $"{p.Number} – {p.Title}";
        return new SavingsEntry
        {
            PackageId = p.Id, Title = title.Length > 250 ? title[..250] : title,
            Type = p.Method == ProcurementMethod.DirectAward ? SavingsType.Negotiation : SavingsType.Competition,
            Department = p.PurchaseRequests.Select(r => r.Department).FirstOrDefault(), CategoryName = p.Field, Method = p.Method,
            BaselineBasis = v.Result.EstTotal > 0 ? "Dự toán của gói (BOQ / đề nghị mua hàng)" : "Giá gói",
            Baseline = Math.Round(baseline, 0), NewAmount = Math.Round(v.Result.AwardPrice, 0), IsAuto = true, RecognizedAt = date.Date
        };
    }

    public static bool IsClosed(PackageActualsView v) =>
        v.Package.Status == PackageStatus.Completed || v.Contract?.Status is ContractStatus.Completed or ContractStatus.Liquidated;

    /// <summary>Tiết kiệm thực hiện: dự toán trên khối lượng đã thực hiện − chi thực tế; không có thì dùng cơ sở − giá chọn</summary>
    public static decimal RealizedOf(SavingsEntry e, PackageActualsView v) =>
        v.Result.EstForActualTotal > 0 && v.Result.ActualTotal > 0 ? Math.Round(v.Result.EstForActualTotal - v.Result.ActualTotal, 0) : e.Identified;

    public static SavingsTotals Totals(IEnumerable<SavingsEntry> entries)
    {
        var l = entries.Where(IsActive).ToList();
        return new SavingsTotals(l.Count, l.Sum(e => e.Baseline), l.Where(e => e.Identified > 0).Sum(e => e.Identified),
            l.Where(e => e.Status is SavingsStatus.Validated or SavingsStatus.Realized && e.Identified > 0).Sum(e => e.Identified),
            l.Where(e => e.Status == SavingsStatus.Realized).Sum(e => Math.Max(0, e.Realized ?? 0)),
            l.Where(e => e.Identified < 0).Sum(e => -e.Identified));
    }

    public static decimal TargetFor(SavingsSettings s, int year) => s.AnnualTargets.TryGetValue(year, out var t) ? t : 0;

    /// <summary>Đồng bộ từ các gói đã chọn nhà thầu: tạo khoản mới, cập nhật khoản chưa xác nhận, chuyển "đã thực hiện" khi gói đóng</summary>
    public static async Task<SavingsSync> SyncAsync(EProcDbContext db, int? userId)
    {
        var views = await new PackageActualsService(db).SummaryAsync(null, null, 2000);
        var existing = await db.SavingsEntries.Where(e => e.PackageId != null && e.IsAuto).ToListAsync();
        int created = 0, updated = 0, realized = 0;
        foreach (var v in views)
        {
            var d = Draft(v);
            if (d == null) continue;
            var e = existing.FirstOrDefault(x => x.PackageId == d.PackageId);
            if (e == null) { d.CreatedById = userId; db.SavingsEntries.Add(d); created++; e = d; }
            else if (e.Status == SavingsStatus.Identified && (e.Baseline != d.Baseline || e.NewAmount != d.NewAmount))
            { e.Baseline = d.Baseline; e.NewAmount = d.NewAmount; e.BaselineBasis = d.BaselineBasis; updated++; }
            if (e.Status == SavingsStatus.Validated && IsClosed(v))
            { e.Realized = RealizedOf(e, v); e.RealizedAt = DateTime.Now; e.Status = SavingsStatus.Realized; realized++; }
        }
        if (created + updated + realized > 0) await db.SaveChangesAsync();
        return new SavingsSync(created, updated, realized);
    }
}
