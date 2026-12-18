using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure.Reporting;

public partial class StandardReports
{
    /// <summary>Tài sản & khấu hao: nguyên giá, khấu hao trong kỳ, hao mòn lũy kế và giá trị còn lại đến cuối kỳ, theo phòng ban và loại</summary>
    private async Task<ReportResult> FixedAssetsAsync(ReportFilter f)
    {
        var r = New("fixed-assets");
        var depts = f.Depts;
        var list = await _db.FixedAssets.AsNoTracking().Include(a => a.Holder)
            .Where(a => a.AcquiredDate < f.ToExclusive && (a.DisposedDate == null || a.DisposedDate >= f.From) && (depts.Count == 0 || depts.Contains(a.Department!)))
            .OrderBy(a => a.Code).ToListAsync();
        var rows = list.Select(a => (A: a, Period: AssetDepreciation.ForPeriod(a, f.From, f.To), Acc: AssetDepreciation.Accumulated(a, f.To))).ToList();
        var cost = rows.Sum(x => x.A.Cost); var period = rows.Sum(x => x.Period); var acc = rows.Sum(x => x.Acc);
        r.Kpis.Add(new("Số tài sản", rows.Count.ToString("N0"), rows.Count(x => x.A.Status == AssetStatus.InUse) + " " + I18n.T("đang sử dụng")));
        r.Kpis.Add(new("Nguyên giá", cost.ToMoney() + " đ"));
        r.Kpis.Add(new("Khấu hao trong kỳ", period.ToMoney() + " đ"));
        r.Kpis.Add(new("Giá trị còn lại", (cost - acc).ToMoney() + " đ", "đến cuối kỳ"));
        object?[] Sum(string label, IEnumerable<(FixedAsset A, decimal Period, decimal Acc)> g)
        {
            var x = g.ToList();
            return new object?[] { label, x.Count, x.Sum(y => y.A.Cost), x.Sum(y => y.Period), x.Sum(y => y.Acc), x.Sum(y => y.A.Cost - y.Acc) };
        }
        r.Tables.Add(new ReportTable
        {
            Title = "Khấu hao theo phòng ban", Width = 7, Chart = ChartKind.Bar, ChartLabel = 0, ChartValue = 3,
            Note = "Kế toán hạch toán khấu hao trong kỳ vào chi phí của phòng ban sử dụng (TSCĐ: Có 214; công cụ dụng cụ: Có 242).",
            Columns = { new("Phòng ban"), new("Số tài sản", ColumnKind.Number), new("Nguyên giá", ColumnKind.Money), new("Khấu hao trong kỳ", ColumnKind.Money), new("Hao mòn lũy kế", ColumnKind.Money), new("Giá trị còn lại", ColumnKind.Money) },
            Rows = rows.GroupBy(x => x.A.Department ?? "(chưa giao phòng ban)").OrderByDescending(g => g.Sum(x => x.Period)).Select(g => Sum(g.Key, g)).ToList(),
            Totals = Sum("Tổng", rows)
        });
        r.Tables.Add(new ReportTable
        {
            Title = "Theo loại", Width = 5,
            Columns = { new("Loại"), new("Số tài sản", ColumnKind.Number), new("Nguyên giá", ColumnKind.Money), new("Khấu hao trong kỳ", ColumnKind.Money), new("Hao mòn lũy kế", ColumnKind.Money), new("Giá trị còn lại", ColumnKind.Money) },
            Rows = rows.GroupBy(x => x.A.Kind).OrderBy(g => g.Key).Select(g => Sum(g.Key.GetDisplayName(), g)).ToList()
        });
        r.Tables.Add(new ReportTable
        {
            Title = "Danh sách tài sản", Note = rows.Count > 500 ? $"500/{rows.Count} tài sản đầu tiên theo mã; dòng tổng tính trên toàn bộ." : null,
            Columns = { new("Mã"), new("Tên tài sản"), new("Loại"), new("Phòng ban"), new("Người giữ"), new("Tình trạng"), new("Nguyên giá", ColumnKind.Money), new("Bắt đầu khấu hao", ColumnKind.Date),
                new("Số tháng", ColumnKind.Number), new("Khấu hao trong kỳ", ColumnKind.Money), new("Hao mòn lũy kế", ColumnKind.Money), new("Giá trị còn lại", ColumnKind.Money) },
            Rows = rows.Take(500).Select(x => new object?[] { x.A.Code, x.A.Name, x.A.Kind.GetDisplayName(), x.A.Department, x.A.Holder?.FullName, x.A.Status.GetDisplayName(), x.A.Cost,
                x.A.DepreciationStart, x.A.UsefulLifeMonths, x.Period, x.Acc, x.A.Cost - x.Acc }).ToList(),
            Totals = new object?[] { "Tổng", null, null, null, null, null, cost, null, null, period, acc, cost - acc }
        });
        return r;
    }
}
