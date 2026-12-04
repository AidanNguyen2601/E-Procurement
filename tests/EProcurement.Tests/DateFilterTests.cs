using EProcurement.Web.Infrastructure;

namespace EProcurement.Tests;

public class DateFilterTests
{
    private record Row(string Name, DateTime Date, DateTime? Opt = null);
    private static readonly Row[] Rows =
    {
        new("a", new DateTime(2025, 12, 31, 23, 59, 0)), new("b", new DateTime(2026, 1, 1)), new("c", new DateTime(2026, 6, 15, 14, 30, 0)),
        new("d", new DateTime(2026, 12, 31, 18, 0, 0)), new("e", new DateTime(2027, 1, 1)), new("f", new DateTime(2026, 3, 10), new DateTime(2026, 3, 10, 9, 0, 0))
    };
    private static string[] Names(IEnumerable<Row> q) => q.OrderBy(r => r.Name).Select(r => r.Name).ToArray();

    [Fact]
    public void Year_covers_the_whole_calendar_year_only()
    {
        var r = DateFilter.Resolve(2026, null, null);
        Assert.Equal(new[] { "b", "c", "d", "f" }, Names(Rows.AsQueryable().Between(x => x.Date, r)));
        Assert.Equal(2026, r.Year); Assert.Null(r.InputFrom);
    }

    [Fact]
    public void Date_range_includes_the_whole_last_day_and_overrides_the_year()
    {
        var r = DateFilter.Resolve(2025, new DateTime(2026, 6, 15), new DateTime(2026, 12, 31));
        Assert.Null(r.Year);                                                   // nhập khoảng ngày thì bỏ qua năm
        Assert.Equal(new[] { "c", "d" }, Names(Rows.AsQueryable().Between(x => x.Date, r)));   // c lúc 14:30 và d lúc 18:00 đều nằm trong ngày
    }

    [Fact]
    public void Open_ended_ranges_and_no_filter()
    {
        Assert.Equal(new[] { "d", "e" }, Names(Rows.AsQueryable().Between(x => x.Date, DateFilter.Resolve(null, new DateTime(2026, 7, 1), null))));
        Assert.Equal(new[] { "a" }, Names(Rows.AsQueryable().Between(x => x.Date, DateFilter.Resolve(null, null, new DateTime(2025, 12, 31)))));
        Assert.Equal(Rows.Length, Rows.AsQueryable().Between(x => x.Date, DateFilter.Resolve(null, null, null)).Count());
        Assert.False(DateFilter.Resolve(null, null, null).Active); Assert.False(DateFilter.Resolve(1500, null, null).Active);   // năm vô lý bị bỏ qua
    }

    [Fact]
    public void Reversed_dates_are_swapped_with_a_notice()
    {
        var r = DateFilter.Resolve(null, new DateTime(2026, 9, 1), new DateTime(2026, 3, 1));
        Assert.Equal(new DateTime(2026, 3, 1), r.InputFrom); Assert.Equal(new DateTime(2026, 9, 1), r.InputTo); Assert.NotNull(r.Notice);
        Assert.Equal(new[] { "c", "f" }, Names(Rows.AsQueryable().Between(x => x.Date, r)));
    }

    [Fact]
    public void Nullable_date_selector_skips_rows_without_a_date()
    {
        var r = DateFilter.Resolve(2026, null, null);
        Assert.Equal(new[] { "f" }, Names(Rows.AsQueryable().Between(x => x.Opt, r)));
        Assert.Contains("year", DateFilter.Resolve(2026, null, null).Route.ToString()!);
        Assert.Equal(8, DateFilter.Years().Count());
    }
}
