using EProcurement.Web.Infrastructure;

namespace EProcurement.Tests;

public class GrniRulesTests
{
    private static readonly DateTime D = new(2026, 6, 30);
    private static GrniInput In(decimal returned, decimal invoiced, params (int daysAgo, decimal qty)[] r) =>
        new(1, 1000m, 10m, r.Select(x => (D.AddDays(-x.daysAgo), x.qty)).ToList(), returned, invoiced);

    [Fact]
    public void Nothing_invoiced_accrues_full_value_with_vat()
    {
        var r = GrniRules.Compute(In(0, 0, (5, 10)), D);
        Assert.Equal(10, r.UncoveredQty); Assert.Equal(10_000, r.Amount); Assert.Equal(1_000, r.Vat); Assert.Equal(5, r.AgeDays); Assert.Equal(10_000, r.Bucket0);
    }

    [Fact]
    public void Invoiced_and_returned_quantities_reduce_accrual_and_never_go_negative()
    {
        Assert.Equal(5, GrniRules.Compute(In(2, 3, (5, 10)), D).UncoveredQty);
        Assert.Equal(0, GrniRules.Compute(In(0, 12, (5, 10)), D).UncoveredQty); // hóa đơn vượt số nhận
        Assert.Equal(0, GrniRules.Compute(In(0, 0), D).Amount);
    }

    [Fact]
    public void Invoices_consume_oldest_receipts_first_so_ageing_uses_newest()
    {
        var r = GrniRules.Compute(In(0, 10, (100, 10), (10, 5)), D); // lần nhận cũ 10 đã có hóa đơn, còn 5 của lần mới
        Assert.Equal(5, r.UncoveredQty); Assert.Equal(10, r.AgeDays); Assert.Equal(5_000, r.Bucket0); Assert.Equal(0, r.Bucket91);
    }

    [Fact]
    public void Ageing_buckets_and_asof_date_filter()
    {
        var r = GrniRules.Compute(In(0, 0, (100, 1), (70, 1), (40, 1), (10, 1)), D);
        Assert.Equal(1_000, r.Bucket0); Assert.Equal(1_000, r.Bucket31); Assert.Equal(1_000, r.Bucket61); Assert.Equal(1_000, r.Bucket91); Assert.Equal(100, r.AgeDays);
        Assert.Equal(2, GrniRules.Compute(In(0, 0, (100, 1), (70, 1), (40, 1), (10, 1)), D.AddDays(-60)).UncoveredQty); // chỉ các lần nhận trước ngày chốt
    }
}
