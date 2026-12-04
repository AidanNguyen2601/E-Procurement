using System.Linq.Expressions;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Bộ lọc thời gian dùng chung cho các danh sách: theo năm HOẶC từ ngày – đến ngày (nhập khoảng ngày thì bỏ qua năm).
/// Một đầu để trống = không giới hạn phía đó. Đến ngày tính trọn ngày (bao gồm cả ngày đó).
/// </summary>
public record DateRange(int? Year, DateTime? InputFrom, DateTime? InputTo, DateTime? Start, DateTime? EndExclusive, string? Notice)
{
    public bool Active => Start.HasValue || EndExclusive.HasValue;
    /// <summary>Tham số để giữ bộ lọc khi chuyển trang / liên kết</summary>
    public object Route => new { year = Year, from = InputFrom?.ToString("yyyy-MM-dd"), to = InputTo?.ToString("yyyy-MM-dd") };
}

public static class DateFilter
{
    public static DateRange Resolve(int? year, DateTime? from, DateTime? to)
    {
        if (from.HasValue || to.HasValue)
        {
            var f = from?.Date; var t = to?.Date; string? notice = null;
            if (f.HasValue && t.HasValue && f > t) { (f, t) = (t, f); notice = I18n.T("Từ ngày lớn hơn đến ngày – đã tự đổi chỗ hai ngày."); }
            return new DateRange(null, f, t, f, t?.AddDays(1), notice);
        }
        if (year is >= 2000 and <= 2100) return new DateRange(year, null, null, new DateTime(year.Value, 1, 1), new DateTime(year.Value + 1, 1, 1), null);
        return new DateRange(null, null, null, null, null, null);
    }

    /// <summary>Các năm để chọn: từ năm sau đến 7 năm trước (đủ cho dữ liệu mẫu 18 tháng và hồ sơ lưu nhiều năm)</summary>
    public static IEnumerable<int> Years() => Enumerable.Range(DateTime.Today.Year - 6, 8).Reverse();

    public static IQueryable<T> Between<T>(this IQueryable<T> q, Expression<Func<T, DateTime>> date, DateRange r)
    {
        if (!r.Active) return q;
        Expression? cond = null;
        if (r.Start.HasValue) cond = Expression.GreaterThanOrEqual(date.Body, Expression.Constant(r.Start.Value));
        if (r.EndExclusive.HasValue) { var lt = Expression.LessThan(date.Body, Expression.Constant(r.EndExclusive.Value)); cond = cond == null ? lt : Expression.AndAlso(cond, lt); }
        return q.Where(Expression.Lambda<Func<T, bool>>(cond!, date.Parameters));
    }

    public static IQueryable<T> Between<T>(this IQueryable<T> q, Expression<Func<T, DateTime?>> date, DateRange r)
    {
        if (!r.Active) return q;
        Expression? cond = null;
        if (r.Start.HasValue) cond = Expression.GreaterThanOrEqual(date.Body, Expression.Constant(r.Start.Value, typeof(DateTime?)));
        if (r.EndExclusive.HasValue) { var lt = Expression.LessThan(date.Body, Expression.Constant(r.EndExclusive.Value, typeof(DateTime?))); cond = cond == null ? lt : Expression.AndAlso(cond, lt); }
        return q.Where(Expression.Lambda<Func<T, bool>>(cond!, date.Parameters));
    }
}
