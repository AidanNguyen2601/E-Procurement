using System.Text.Json;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using Microsoft.AspNetCore.Mvc;

namespace EProcurement.Web.Controllers;

/// <summary>Xuất Excel cho mọi bảng trên màn hình: trình duyệt gửi chữ đang hiển thị (đã lọc / ẩn cột / sắp thứ tự), máy chủ dựng file .xlsx có kiểu số / ngày</summary>
public class ExportController : Controller
{
    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(40 * 1024 * 1024), RequestFormLimits(ValueLengthLimit = 40 * 1024 * 1024)]
    public IActionResult Table(string? payload)
    {
        TableExportRequest? req;
        try { req = string.IsNullOrWhiteSpace(payload) ? null : JsonSerializer.Deserialize<TableExportRequest>(payload, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
        catch (JsonException) { return BadRequest(I18n.T("Dữ liệu xuất không hợp lệ.")); }
        var err = TableExport.Validate(req);
        if (err != null) return BadRequest(I18n.T(err));
        var table = TableExport.Build(req!);
        var sub = $"{DateTime.Now:dd/MM/yyyy HH:mm} · {table.Rows.Count} {I18n.T("dòng")} · {User.Identity?.Name}";
        var bytes = XlsxWriter.Write(table.Title, sub, new[] { table });
        var file = new string(table.Title.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' ? c : '_').ToArray()).Trim().Replace(' ', '-');
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{(file.Length == 0 ? "du-lieu" : file)}-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    }
}
