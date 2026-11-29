using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class SpendAnalyticsTests
{
    private static SpendRow R(int po, string vendor, decimal amount, string cat = "IT", bool contract = false, string dept = "A", int month = 1) =>
        new(po, "PO" + po, new DateTime(2026, month, 5), 1, vendor, dept, cat, "", ProcurementMethod.OpenTender, contract, amount);

    [Fact]
    public void Pivot_orders_by_spend_with_share_and_cumulative_and_counts_distinct_orders()
    {
        var rows = new[] { R(1, "X", 600), R(1, "X", 100), R(2, "Y", 200), R(3, "Z", 100) };   // PO1 có 2 dòng
        var p = SpendAnalytics.Pivot(rows, r => r.Vendor);
        Assert.Equal(new[] { "X", "Y", "Z" }, p.Select(x => x.Key).ToArray());
        Assert.Equal(1, p[0].Orders); Assert.Equal(700, p[0].Spend); Assert.Equal(70m, p[0].Share); Assert.Equal(90m, p[1].Cumulative); Assert.Equal(100m, p[2].Cumulative);
        var m = SpendAnalytics.Pivot(new[] { R(1, "X", 1, month: 3), R(2, "X", 1, month: 1) }, r => r.Date.ToString("yyyy-MM"), byKey: true);
        Assert.Equal(new[] { "2026-01", "2026-03" }, m.Select(x => x.Key).ToArray());
        Assert.Empty(SpendAnalytics.Pivot(Array.Empty<SpendRow>(), r => r.Vendor));
    }

    [Fact]
    public void Abc_classifies_by_cumulative_share_before_each_item()
    {
        // 50, 30, 10, 5, 3, 2 → lũy kế 50, 80, 90, 95, 98, 100
        var rows = new[] { 50, 30, 10, 5, 3, 2 }.Select((a, i) => R(i, "V" + i, a)).ToList();
        var abc = SpendAnalytics.Abc(rows, r => r.Vendor);
        Assert.Equal("AABBCC", string.Concat(abc.Select(a => a.Class)));
        // một nhà cung cấp chiếm 100% vẫn là A
        Assert.Equal("A", SpendAnalytics.Abc(new[] { R(1, "Chỉ một", 1000) }, r => r.Vendor)[0].Class);
    }

    [Fact]
    public void Hhi_measures_concentration()
    {
        Assert.Equal(10_000m, SpendAnalytics.ConcentrationOf(new[] { R(1, "A", 100) }).Hhi);                     // độc quyền
        var even = SpendAnalytics.ConcentrationOf(Enumerable.Range(0, 10).Select(i => R(i, "V" + i, 100)));       // 10 NCC đều nhau = 1.000
        Assert.Equal(1_000m, even.Hhi); Assert.Equal("Thấp", even.Level); Assert.Equal(10, even.Suppliers); Assert.Equal(30m, even.Top3);
        var mid = SpendAnalytics.ConcentrationOf(new[] { R(1, "A", 50), R(2, "B", 30), R(3, "C", 20) });          // 2500+900+400 = 3.800
        Assert.Equal(3_800m, mid.Hhi); Assert.Equal("Cao", mid.Level); Assert.Equal(50m, mid.Top1);
        Assert.Equal(0m, SpendAnalytics.ConcentrationOf(Array.Empty<SpendRow>()).Hhi);
    }

    [Fact]
    public void Coverage_and_opportunities_flag_spot_spend()
    {
        var rows = new List<SpendRow> { R(1, "A", 400_000_000, "VPP", contract: true), R(2, "A", 100_000_000, "VPP") };
        // IT: 6 đơn nhỏ ngoài hợp đồng của 4 NCC khác nhau
        for (var i = 0; i < 6; i++) rows.Add(R(10 + i, "N" + (i % 4), 15_000_000, "IT"));
        var cov = SpendAnalytics.Coverage(rows).Single(c => c.Category == "VPP");
        Assert.Equal(500_000_000, cov.Spend); Assert.Equal(400_000_000, cov.OnContract); Assert.Equal(100_000_000, cov.Spot); Assert.Equal(1, cov.Vendors); Assert.Equal(100m, cov.TopVendorShare);
        var opp = SpendAnalytics.Opportunities(rows);
        Assert.Equal(new[] { "VPP", "IT" }.OrderBy(x => x), opp.Select(o => o.Category).OrderBy(x => x));       // cả hai vượt ngưỡng 50 triệu ngoài hợp đồng
        var it = opp.Single(o => o.Category == "IT");
        Assert.Equal(4, it.Vendors); Assert.Equal(6, it.SmallOrders); Assert.Equal(Math.Round(90_000_000m * 0.03m), it.Estimated);
        Assert.Empty(SpendAnalytics.Opportunities(new[] { R(1, "A", 10_000_000) }));                              // dưới ngưỡng
    }

    [Fact]
    public void Tail_counts_small_vendors_and_orders()
    {
        var rows = new[] { R(1, "Lớn", 900_000_000), R(2, "Nhỏ1", 30_000_000), R(3, "Nhỏ2", 20_000_000), R(4, "Nhỏ3", 10_000_000) };
        var (vendors, total, spend, small, orders) = SpendAnalytics.Tail(rows);
        Assert.Equal(4, total); Assert.Equal(3, vendors); Assert.Equal(60_000_000, spend); Assert.Equal(1, small); Assert.Equal(4, orders);   // 20% của 960 tr = 192 tr: 3 NCC nhỏ (60 tr) lọt đuôi; chỉ đơn 10 tr < 20 tr
    }
}
