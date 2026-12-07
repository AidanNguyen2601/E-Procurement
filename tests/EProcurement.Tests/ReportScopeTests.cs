using System.Text.RegularExpressions;
using EProcurement.Web.Infrastructure.Reporting;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Báo cáo động chạy SQL thô nên không đi qua query filter của EF: phải tự lọc theo pháp nhân.</summary>
public class ReportScopeTests
{
    private static ReportDesign All(DatasetDef ds) => new() { Dataset = ds.Key, Columns = ds.Fields.Select(f => new DesignColumn { Field = f.Key, Agg = "none" }).Take(30).ToList() };

    public static IEnumerable<object[]> Keys => DynamicReports.Datasets.Select(d => new object[] { d.Key });

    [Theory, MemberData(nameof(Keys))]
    public void Limits_rows_to_the_working_entity(string key)
    {
        var ds = DynamicReports.Dataset(key)!;
        var b = DynamicReports.Build(All(ds), companyId: 7);
        if (key == "vendors") Assert.Matches(@"p\.CompanyId = @p\d", b.Sql);// danh mục NCC dùng chung, số liệu mua hàng thì lọc
        else Assert.Matches(@"\b" + Regex.Escape(ds.EntityColumn!) + @" = @p\d", b.Sql);
        Assert.Contains(b.Parameters, p => p.Value is 7);
        Assert.DoesNotContain("/*entity", b.Sql);
    }

    [Theory, MemberData(nameof(Keys))]
    public void Group_view_has_no_entity_condition(string key)
    {
        var b = DynamicReports.Build(All(DynamicReports.Dataset(key)!));
        Assert.DoesNotContain("CompanyId", b.Sql);
        Assert.DoesNotContain("/*entity", b.Sql);
    }
}

public class ReportAggregateTests
{
    [Fact]
    public void Calculated_columns_can_be_aggregated()
    {
        // SQL Server không cho SUM / AVG trên truy vấn con – cột tính phải đi qua OUTER APPLY
        foreach (var f in DynamicReports.Datasets.SelectMany(d => d.Fields)) Assert.DoesNotContain("SELECT", f.Sql);
    }
}
