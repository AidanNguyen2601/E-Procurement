using EProcurement.Web.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace EProcurement.Tests;

public class PageSizesTests
{
    private static DefaultHttpContext Ctx(string? cookie = null) { var c = new DefaultHttpContext(); if (cookie != null) c.Request.Headers.Cookie = "eproc.pagesize=" + cookie; return c; }

    [Fact]
    public void Requested_size_wins_and_is_remembered_in_a_cookie()
    {
        var c = Ctx("15");
        Assert.Equal(50, PageSizes.Resolve(c, 50, 15));
        Assert.Contains("eproc.pagesize=50", c.Response.Headers.SetCookie.ToString());
    }

    [Theory]
    [InlineData(null, null, 15, 15)]     // không chọn, không cookie → mặc định
    [InlineData(null, "100", 15, 100)]   // dùng giá trị đã nhớ
    [InlineData(7, "25", 15, 25)]        // giá trị ngoài danh sách bị bỏ qua → dùng giá trị đã nhớ
    [InlineData(null, "9999", 30, 30)]   // cookie bị sửa bậy → mặc định
    [InlineData(null, "abc", 30, 30)]
    [InlineData(0, null, 15, 15)]
    public void Fallback_order(int? requested, string? cookie, int def, int expected) => Assert.Equal(expected, PageSizes.Resolve(Ctx(cookie), requested, def));

    [Theory]
    [InlineData(1, 100, 15, 1)] [InlineData(0, 100, 15, 1)] [InlineData(-3, 100, 15, 1)] [InlineData(7, 100, 15, 7)] [InlineData(8, 100, 15, 7)] [InlineData(999, 100, 15, 7)] [InlineData(5, 0, 15, 1)]
    public void Page_is_clamped_into_the_valid_range(int page, int total, int size, int expected) => Assert.Equal(expected, PageSizes.ClampPage(page, total, size));

    [Fact]
    public void Options_contain_the_defaults_used_by_the_lists() => Assert.All(new[] { 15, 30 }, d => Assert.Contains(d, PageSizes.Options));
}
