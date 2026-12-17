using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Giá trị tồn kho bình quân gia quyền di động và báo cáo xuất kho / tiêu hao theo phòng ban</summary>
public class StockValuationTests
{
    private static readonly DateTime D = new(2026, 3, 1);

    [Fact]
    public void Moving_average_prices_each_issue_at_the_average_of_the_moment()
    {
        var r = StockValuation.Compute(new[]
        {
            new ValFlow(1, 5, D, ValKind.Opening, 10, 100),             // 10 × 100 = 1.000
            new ValFlow(1, 5, D.AddDays(1), ValKind.Receipt, 10, 200),  // 20 cái, 3.000 → BQ 150
            new ValFlow(1, 5, D.AddDays(2), ValKind.Issue, 4, 0, 1),     // 4 × 150 = 600
            new ValFlow(1, 5, D.AddDays(3), ValKind.Receipt, 4, 300),   // 20 cái, 2.400 + 1.200 = 3.600 → BQ 180
            new ValFlow(1, 5, D.AddDays(4), ValKind.Adjust, -2, 0, 2),   // kiểm kê thiếu 2 × 180 = 360
            new ValFlow(1, 5, D.AddDays(5), ValKind.Return, 2),          // trả NCC 2 × 180 = 360
        });
        Assert.Equal(600, r.MovementCost[1]);
        Assert.Equal(360, r.MovementCost[2]);
        var v = r.Items[(1, 5)];
        Assert.Equal((16m, 2880m, 180m), (v.Qty, v.Value, v.AvgCost));
    }

    [Fact]
    public void Same_day_receipts_come_before_issues_and_companies_are_kept_apart()
    {
        var r = StockValuation.Compute(new[]
        {
            new ValFlow(1, 5, D, ValKind.Issue, 5, 0, 1), new ValFlow(1, 5, D, ValKind.Receipt, 10, 50),
            new ValFlow(2, 5, D, ValKind.Receipt, 1, 999)
        });
        Assert.Equal(250, r.MovementCost[1]);
        Assert.Equal(250, r.Items[(1, 5)].Value);
        Assert.Equal(999, r.Items[(2, 5)].Value);
    }

    [Fact]
    public void Running_out_resets_the_value_and_the_next_receipt_sets_a_new_average()
    {
        var r = StockValuation.Compute(new[]
        {
            new ValFlow(1, 5, D, ValKind.Receipt, 2, 100), new ValFlow(1, 5, D.AddDays(1), ValKind.Issue, 3, 0, 1),   // thiếu chứng từ: tồn âm 1
            new ValFlow(1, 5, D.AddDays(2), ValKind.Receipt, 4, 70)
        });
        Assert.Equal(300, r.MovementCost[1]);
        Assert.Equal((4m, 280m, 70m), (r.Items[(1, 5)].Qty, r.Items[(1, 5)].Value, r.Items[(1, 5)].AvgCost));
    }

    [Fact]
    public async Task Consumption_report_splits_issue_value_by_department_and_uses_the_opening_price()
    {
        var db = TestDb.Create();
        var (user, _, _, _, item, paper) = TestDb.Seed(db);
        db.AddRange(new ItemStockPolicy { CompanyId = 1, ItemId = item.Id, Opening = 10, OpeningUnitCost = 1_000, TrackFrom = D, IsActive = true },
            new ItemStockPolicy { CompanyId = 1, ItemId = paper.Id, Opening = 10, TrackFrom = D, IsActive = true },   // không có đơn giá đầu kỳ: giá tham khảo 80.000
            new StockMovement { CompanyId = 1, ItemId = item.Id, Type = StockMovementType.Issue, Quantity = 3, Date = D.AddDays(1), Department = "Phòng Kỹ thuật", UserId = user.Id },
            new StockMovement { CompanyId = 1, ItemId = paper.Id, Type = StockMovementType.Issue, Quantity = 2, Date = D.AddDays(1), Department = "Phòng Kế toán", UserId = user.Id },
            new StockMovement { CompanyId = 1, ItemId = paper.Id, Type = StockMovementType.Issue, Quantity = 1, Date = D.AddDays(30), Department = "Phòng Kế toán", UserId = user.Id });
        db.SaveChanges();
        var rep = await new StandardReports(db, Options.Create(new ProcurementSettings())).BuildAsync("consumption", new ReportFilter { From = D, To = D.AddDays(10) });
        var byDept = rep.Tables[0].Rows.ToDictionary(x => (string)x[0]!, x => (decimal)x[1]!);
        Assert.Equal(160_000, byDept["Phòng Kế toán"]);   // 2 × 80.000 (lần xuất ngoài kỳ không tính)
        Assert.Equal(3_000, byDept["Phòng Kỹ thuật"]);
        Assert.Equal(163_000m, rep.Tables[0].Totals![1]);
        var only = await new StandardReports(db, Options.Create(new ProcurementSettings())).BuildAsync("consumption", new ReportFilter { From = D, To = D.AddDays(10), Department = "Phòng Kỹ thuật" });
        Assert.Equal("Phòng Kỹ thuật", (string)Assert.Single(only.Tables[0].Rows)[0]!);
        Assert.Equal(7_000m + 7 * 80_000m, (decimal)rep.Tables[3].Totals![1]!);   // tồn hiện tại: 7 × 1.000 + 7 × 80.000 (gồm cả lượt xuất ngoài kỳ)
    }
}
