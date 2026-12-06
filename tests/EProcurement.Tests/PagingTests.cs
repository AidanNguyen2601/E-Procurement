using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Xunit;

namespace EProcurement.Tests;

public class PagingTests
{
    private class FakeController : Controller { }

    private static FakeController With(string query)
    {
        var ctx = new DefaultHttpContext(); ctx.Request.Path = "/Contracts"; ctx.Request.QueryString = new QueryString(query);
        return new FakeController { ControllerContext = new ControllerContext { HttpContext = ctx }, ViewData = new ViewDataDictionary(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary()) };
    }

    private static IOrderedQueryable<Vendor> Seed(int n)
    {
        var db = TestDb.Create();
        for (var i = 1; i <= n; i++) db.Vendors.Add(new Vendor { Code = "V" + i.ToString("000"), Name = "NCC " + i, TaxCode = (1000000000L + i).ToString(), PaymentTerms = "x" });
        db.SaveChanges();
        return db.Vendors.OrderBy(v => v.Code);
    }

    [Fact]
    public async Task First_page_uses_default_size_and_reports_totals()
    {
        var c = With("");
        var items = await Seed(60).PageAsync(c);
        Assert.Equal(25, items.Count); Assert.Equal("V001", items[0].Code);
        var p = Assert.IsType<PagerModel>(c.ViewData["Pager"]);
        Assert.Equal((1, 3, 60, 25), (p.Page, p.TotalPages, p.TotalCount, p.PageSize));
    }

    [Fact]
    public async Task Requested_page_and_size_are_honoured_and_clamped()
    {
        var c = With("?page=2&pageSize=50");
        var items = await Seed(60).PageAsync(c);
        Assert.Equal(10, items.Count); Assert.Equal("V051", items[0].Code);
        Assert.Equal(2, ((PagerModel)c.ViewData["Pager"]!).Page);
        var far = With("?page=99&pageSize=10"); var last = await Seed(25).PageAsync(far);
        Assert.Equal(3, ((PagerModel)far.ViewData["Pager"]!).Page); Assert.Equal(5, last.Count);
        var bad = With("?page=-4&pageSize=7"); await Seed(30).PageAsync(bad);                // cỡ trang ngoài danh sách bị bỏ qua
        Assert.Equal(1, ((PagerModel)bad.ViewData["Pager"]!).Page); Assert.Contains(((PagerModel)bad.ViewData["Pager"]!).PageSize, PageSizes.Options);
    }

    [Fact]
    public async Task Empty_list_is_a_single_empty_page()
    {
        var c = With(""); var items = await Seed(0).PageAsync(c);
        Assert.Empty(items); var p = (PagerModel)c.ViewData["Pager"]!; Assert.Equal((1, 0, 0), (p.Page, p.TotalPages, p.TotalCount));
    }

    [Fact]
    public async Task Links_keep_every_other_filter()
    {
        var c = With("?keyword=abc&status=Active&page=2&pageSize=10"); await Seed(50).PageAsync(c);
        var url = ((PagerModel)c.ViewData["Pager"]!).Url(3, 25);
        Assert.StartsWith("/Contracts?", url); Assert.Contains("keyword=abc", url); Assert.Contains("status=Active", url); Assert.Contains("page=3", url); Assert.Contains("pageSize=25", url);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(url, @"[?&]page="));      // mỗi tham số xuất hiện đúng một lần
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(url, @"[?&]pageSize="));
    }

    [Fact]
    public void Url_escapes_values() => Assert.Contains("keyword=a%26b%20c", Paging.Url("/X", new QueryCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["keyword"] = "a&b c" }), 1, 25));
}

public class PagingExportAllTests
{
    private class FakeController : Controller { }
    private static FakeController With(string query)
    {
        var ctx = new DefaultHttpContext(); ctx.Request.Path = "/Vendors"; ctx.Request.QueryString = new QueryString(query);
        return new FakeController { ControllerContext = new ControllerContext { HttpContext = ctx }, ViewData = new ViewDataDictionary(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary()) };
    }
    private static IOrderedQueryable<Vendor> Seed(int n)
    {
        var db = TestDb.Create();
        for (var i = 1; i <= n; i++) db.Vendors.Add(new Vendor { Code = "V" + i.ToString("0000"), Name = "NCC " + i, TaxCode = (1000000000L + i).ToString(), PaymentTerms = "x" });
        db.SaveChanges(); return db.Vendors.OrderBy(v => v.Code);
    }

    [Fact]
    public async Task Export_all_returns_every_matching_row_and_no_pager()
    {
        var c = With("?keyword=x&page=2&pageSize=10&exportAll=1");
        var items = await Seed(120).PageAsync(c);
        Assert.Equal(120, items.Count);
        var info = Assert.IsType<ExportAllInfo>(c.ViewData["ExportAll"]);
        Assert.Equal((120, 120), (info.Total, info.Taken));
        Assert.Null(c.ViewData["Pager"]);
        Assert.Contains("keyword=x", info.BackUrl); Assert.DoesNotContain("exportAll", info.BackUrl);       // quay về danh sách thường, giữ bộ lọc
        Assert.Contains("page=2", info.BackUrl); Assert.Contains("pageSize=10", info.BackUrl);                // và đúng trang / cỡ trang người dùng đang xem
    }

    [Fact]
    public async Task Normal_request_has_no_export_info_and_export_url_is_built_from_the_paged_url()
    {
        var c = With("?keyword=x"); await Seed(60).PageAsync(c);
        Assert.Null(c.ViewData["ExportAll"]);
        var url = Paging.ExportUrl(((PagerModel)c.ViewData["Pager"]!).Url(1, 25));
        Assert.EndsWith("&exportAll=1", url); Assert.Contains("keyword=x", url);
        Assert.Equal("/X?a=1&exportAll=1", Paging.ExportUrl("/X?a=1")); Assert.Equal("/X?exportAll=1", Paging.ExportUrl("/X"));
    }
}
