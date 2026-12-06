using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Kết quả xuất toàn bộ danh sách đã lọc: tổng số dòng khớp và số dòng thực sự đưa vào file (tối đa <see cref="Paging.MaxExport"/>)</summary>
public record ExportAllInfo(int Total, int Taken, string BackUrl);

/// <summary>Phân trang phía máy chủ dùng chung cho các màn hình danh sách: đọc ?page= và ?pageSize= từ địa chỉ (giữ nguyên các điều kiện lọc),
/// đếm tổng, lấy đúng một trang và đặt <c>ViewData["Pager"]</c> cho partial <c>_PagerQs</c>. Truy vấn phải đã có thứ tự sắp xếp.
/// Với <c>?exportAll=1</c> trả toàn bộ kết quả lọc (tối đa <see cref="MaxExport"/> dòng) để trình duyệt xuất Excel đủ dòng.</summary>
public static class Paging
{
    public const int DefaultSize = 25;
    public const int MaxExport = 5000;

    public static async Task<List<T>> PageAsync<T>(this IOrderedQueryable<T> ordered, Controller c, int fallbackSize = DefaultSize)
    {
        var http = c.HttpContext; var qs = http.Request.Query;
        var path = http.Request.Path.Value ?? "";
        var total = await ordered.CountAsync();
        if (qs["exportAll"] == "1")
        {
            var all = await ordered.Take(MaxExport).ToListAsync();
            int.TryParse(qs["page"], out var backPage); int? backReq = int.TryParse(qs["pageSize"], out var bps) ? bps : null;
            c.ViewData["ExportAll"] = new ExportAllInfo(total, all.Count, Url(path, qs, Math.Max(1, backPage), PageSizes.Resolve(http, backReq, fallbackSize)));
            return all;
        }
        int.TryParse(qs["page"], out var page);
        int? requested = int.TryParse(qs["pageSize"], out var ps) ? ps : null;
        var size = PageSizes.Resolve(http, requested, fallbackSize);
        page = PageSizes.ClampPage(Math.Max(1, page), total, size);
        var items = await ordered.Skip((page - 1) * size).Take(size).ToListAsync();
        c.ViewData["Pager"] = new PagerModel(page, (int)Math.Ceiling(total / (double)size), total, size, (p, s) => Url(path, qs, p, s));
        return items;
    }

    /// <summary>Địa chỉ trang p với s dòng / trang, giữ mọi tham số khác của địa chỉ hiện tại</summary>
    public static string Url(string path, IQueryCollection query, int page, int size)
    {
        var dict = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in query)
        {
            if (kv.Key.Equals("page", StringComparison.OrdinalIgnoreCase) || kv.Key.Equals("pageSize", StringComparison.OrdinalIgnoreCase) || kv.Key.Equals("exportAll", StringComparison.OrdinalIgnoreCase)) continue;
            dict[kv.Key] = kv.Value.ToString();
        }
        dict["page"] = page.ToString(); dict["pageSize"] = size.ToString();
        return QueryHelpers.AddQueryString(path, dict);
    }

    /// <summary>Địa chỉ của chính danh sách này nhưng ở chế độ xuất toàn bộ kết quả lọc</summary>
    public static string ExportUrl(string pagedUrl) => pagedUrl + (pagedUrl.Contains('?') ? "&" : "?") + "exportAll=1";
}
