using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure.Reporting;

/// <summary>Phân tích chi tiêu lẻ (thuần để kiểm thử)</summary>
public static class TailSpend
{
    /// <summary>NCC thuộc phần đuôi: sau khi xếp giảm dần, tích lũy trước NCC đó đã đạt <paramref name="sharePercent"/>% tổng chi tiêu</summary>
    public static HashSet<int> TailVendors(IEnumerable<(int VendorId, decimal Spend)> vendors, decimal sharePercent = 80)
    {
        var list = vendors.Where(v => v.Spend > 0).OrderByDescending(v => v.Spend).ThenBy(v => v.VendorId).ToList();
        var total = list.Sum(v => v.Spend); decimal before = 0; var tail = new HashSet<int>();
        foreach (var v in list) { if (total > 0 && before / total >= sharePercent / 100m) tail.Add(v.VendorId); before += v.Spend; }
        return tail;
    }

    public static string? Suggest(int pos, int vendors, int smallPos, bool hasFramework, decimal offContractShare, PurchaseCheckSettings? s = null)
    {
        s ??= new PurchaseCheckSettings();
        if (hasFramework && offContractShare > s.OffContractPercent) return "Đã có hợp đồng khung – còn nhiều đơn mua ngoài hợp đồng, chuyển sang đặt theo hợp đồng";
        if (!hasFramework && pos >= s.MinPosToConsolidate && vendors >= s.MinVendorsToConsolidate) return "Gom nhà cung cấp, lập hợp đồng khung cho nhóm hàng";
        if (smallPos >= s.MinSmallPos) return "Gom đơn nhỏ theo kỳ (tuần / tháng) để giảm số đơn";
        return null;
    }
}

public partial class StandardReports
{
    /// <summary>Chi tiêu lẻ: NCC ngoài nhóm chiếm 80% chi tiêu, đơn nhỏ, NCC chỉ mua một lần; nhóm hàng nên gom thành hợp đồng khung</summary>
    private async Task<ReportResult> TailSpendAsync(ReportFilter f)
    {
        var r = New("tail-spend");
        var s = _store == null ? new PurchaseCheckSettings() : await _store.PurchaseChecksAsync();
        var rows = await SpendAnalytics.LoadAsync(_db, f.From, f.To, f.Department);
        if (f.CategoryId is int cid && await _db.Categories.Where(c => c.Id == cid).Select(c => c.Name).FirstOrDefaultAsync() is string cname) rows = rows.Where(x => x.Category == cname).ToList();
        if (f.VendorId is int vid) rows = rows.Where(x => x.VendorId == vid).ToList();
        var total = rows.Sum(x => x.Amount);
        var poTotals = rows.GroupBy(x => x.PoId).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        var byVendor = rows.Where(x => x.VendorId != null).GroupBy(x => x.VendorId!.Value).Select(g => (VendorId: g.Key, Spend: g.Sum(x => x.Amount), Pos: g.Select(x => x.PoId).Distinct().Count(),
            Name: g.First().Vendor, Category: g.GroupBy(x => x.Category).OrderByDescending(c => c.Sum(x => x.Amount)).First().Key, Last: g.Max(x => x.Date))).ToList();
        var tail = TailSpend.TailVendors(byVendor.Select(v => (v.VendorId, v.Spend)), s.TailSharePercent);
        var oneTime = byVendor.Where(v => v.Pos == 1).Select(v => v.VendorId).ToHashSet();
        var small = poTotals.Where(p => p.Value < s.SmallPoAmount).Select(p => p.Key).ToHashSet();
        var today = DateTime.Today;
        var frameCats = (await _db.ContractLines.AsNoTracking().Where(l => l.Contract!.IsFramework && l.Contract.Status == ContractStatus.Active && l.Contract.EndDate >= today && l.Item != null && l.Item.Category != null)
            .Select(l => l.Item!.Category!.Name).Distinct().ToListAsync()).ToHashSet();
        var tailSpend = byVendor.Where(v => tail.Contains(v.VendorId)).Sum(v => v.Spend);
        decimal Pct(decimal a, decimal b) => b == 0 ? 0 : Math.Round(a / b * 100m, 1);
        r.Kpis.Add(new("Tổng chi tiêu", total.ToMoney() + " đ", poTotals.Count + " PO"));
        r.Kpis.Add(new(I18n.T("Chi tiêu lẻ (NCC ngoài nhóm {0}%)", s.TailSharePercent.ToString("0.#")), tailSpend.ToMoney() + " đ", I18n.T("{0}% chi tiêu · {1}/{2} NCC", Pct(tailSpend, total), tail.Count, byVendor.Count), tail.Count > 0));
        r.Kpis.Add(new(I18n.T("Đơn hàng nhỏ (dưới {0} đ)", s.SmallPoAmount.ToMoney()), small.Count.ToString("N0"), I18n.T("{0}% số PO · {1} đ", Pct(small.Count, poTotals.Count), poTotals.Where(p => small.Contains(p.Key)).Sum(p => p.Value).ToMoney())));
        r.Kpis.Add(new("NCC chỉ mua một lần", oneTime.Count.ToString("N0")));
        r.Kpis.Add(new("Có thể tiết kiệm (ước tính)", Math.Round(tailSpend * s.SavingRatePercent / 100m, 0).ToMoney() + " đ", I18n.T("giả định giảm {0}% chi tiêu lẻ khi gom về hợp đồng khung", s.SavingRatePercent.ToString("0.#"))));

        var cats = rows.GroupBy(x => x.Category).Select(g =>
        {
            var pos = g.Select(x => x.PoId).Distinct().ToList(); var vendors = g.Where(x => x.VendorId != null).Select(x => x.VendorId!.Value).Distinct().ToList();
            var spend = g.Sum(x => x.Amount); var off = g.Where(x => !x.HasContract).Sum(x => x.Amount); var hasFrame = frameCats.Contains(g.Key);
            var smallPos = pos.Count(small.Contains);
            return new object?[] { g.Key, spend, pos.Count, smallPos, vendors.Count, vendors.Count(oneTime.Contains), Pct(off, spend), hasFrame ? "Có" : "Không",
                TailSpend.Suggest(pos.Count, vendors.Count, smallPos, hasFrame, Pct(off, spend), s) };
        }).OrderByDescending(x => x[8] != null).ThenByDescending(x => (decimal)x[1]!).ToList();
        r.Tables.Add(new ReportTable
        {
            Title = "Nhóm hàng nên gom",
            Note = I18n.T("Gợi ý: nhóm có từ {0} PO và {1} NCC trở lên mà chưa có hợp đồng khung → gom NCC, lập hợp đồng khung; đã có hợp đồng khung mà hơn {2}% mua ngoài hợp đồng → chuyển sang đặt theo hợp đồng; từ {3} đơn nhỏ → gom đơn theo kỳ.",
                s.MinPosToConsolidate, s.MinVendorsToConsolidate, s.OffContractPercent.ToString("0.#"), s.MinSmallPos),
            Columns = { new("Nhóm hàng"), new("Chi tiêu", ColumnKind.Money), new("Số PO", ColumnKind.Number), new("PO nhỏ", ColumnKind.Number), new("Số NCC", ColumnKind.Number),
                new("NCC mua một lần", ColumnKind.Number), new("Mua ngoài hợp đồng", ColumnKind.Percent), new("Hợp đồng khung"), new("Gợi ý") },
            Rows = cats
        });
        r.Tables.Add(new ReportTable
        {
            Title = "Nhà cung cấp chi tiêu lẻ", Note = byVendor.Count(v => tail.Contains(v.VendorId)) > 200 ? "200 NCC có chi tiêu lớn nhất trong phần lẻ." : null,
            Columns = { new("Nhà cung cấp"), new("Chi tiêu", ColumnKind.Money), new("Số PO", ColumnKind.Number), new("Nhóm hàng chính"), new("Lần mua gần nhất", ColumnKind.Date) },
            Rows = byVendor.Where(v => tail.Contains(v.VendorId)).OrderByDescending(v => v.Spend).Take(200).Select(v => new object?[] { v.Name, v.Spend, v.Pos, v.Category, v.Last }).ToList(),
            Totals = new object?[] { "Tổng", tailSpend, byVendor.Where(v => tail.Contains(v.VendorId)).Sum(v => v.Pos), null, null }
        });
        return r;
    }
}
