using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Phân tích chi tiêu và quản trị nhóm hàng: pivot, ABC, tập trung nhà cung cấp, bao phủ hợp đồng, cơ hội gom nhu cầu</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class SpendAnalyticsController : Controller
{
    private readonly EProcDbContext _db;
    public SpendAnalyticsController(EProcDbContext db) => _db = db;

    public static List<ReportTable> Build(List<SpendRow> rows, string dim, int top)
    {
        var (label, key) = SpendAnalytics.Dimensions.GetValueOrDefault(dim, SpendAnalytics.Dimensions["category"]);
        var isMonth = dim == "month";
        var pivot = SpendAnalytics.Pivot(rows, key, byKey: isMonth);
        var total = rows.Sum(r => r.Amount);
        var tables = new List<ReportTable>
        {
            new()
            {
                Title = "Chi tiêu theo " + label.ToLowerInvariant(), Width = 12, Chart = isMonth ? ChartKind.Column : ChartKind.Bar, ChartLabel = 0, ChartValue = 2,
                Columns = { new(label), new("Số đơn hàng", ColumnKind.Number), new("Chi tiêu", ColumnKind.Money), new("Tỷ trọng", ColumnKind.Percent), new("Lũy kế", ColumnKind.Percent) },
                Rows = pivot.Take(top).Select(p => new object?[] { p.Key, p.Orders, p.Spend, p.Share, p.Cumulative }).ToList(),
                Totals = new object?[] { "Tổng cộng", rows.Select(r => r.PoId).Distinct().Count(), total, 100m, null },
                Note = pivot.Count > top ? $"Hiển thị {top}/{pivot.Count} dòng đầu; dòng tổng tính trên toàn bộ." : null
            }
        };
        foreach (var (title, k, name) in new[] { ("Phân loại ABC nhà cung cấp (Pareto)", (Func<SpendRow, string>)(r => r.Vendor), "Nhà cung cấp"), ("Phân loại ABC nhóm hàng (Pareto)", r => r.Category, "Nhóm hàng") })
        {
            var abc = SpendAnalytics.Abc(rows, k);
            tables.Add(new ReportTable
            {
                Title = title, Width = 6, Note = $"A: {abc.Count(a => a.Class == "A")} · B: {abc.Count(a => a.Class == "B")} · C: {abc.Count(a => a.Class == "C")}. A = nhóm đầu tạo 80% chi tiêu, B đến 95%, C là phần đuôi.",
                Columns = { new(name), new("Chi tiêu", ColumnKind.Money), new("Tỷ trọng", ColumnKind.Percent), new("Lũy kế", ColumnKind.Percent), new("Lớp") },
                Rows = abc.Take(top).Select(a => new object?[] { a.Key, a.Spend, a.Share, a.Cumulative, a.Class }).ToList()
            });
        }
        var cov = SpendAnalytics.Coverage(rows);
        tables.Add(new ReportTable
        {
            Title = "Bao phủ hợp đồng theo nhóm hàng", Width = 12, Note = "Mua ngoài hợp đồng = đơn hàng không thuộc hợp đồng nào (thường giá lẻ, khó kiểm soát). Tỷ trọng NCC lớn nhất cao = rủi ro phụ thuộc.",
            Columns = { new("Nhóm hàng"), new("Chi tiêu", ColumnKind.Money), new("Theo hợp đồng", ColumnKind.Money), new("Ngoài hợp đồng", ColumnKind.Money), new("% theo hợp đồng", ColumnKind.Percent), new("Số NCC", ColumnKind.Number), new("NCC lớn nhất", ColumnKind.Percent) },
            Rows = cov.Take(top).Select(c => new object?[] { c.Category, c.Spend, c.OnContract, c.Spot, c.Spend == 0 ? 0m : Math.Round(c.OnContract * 100 / c.Spend, 1), c.Vendors, c.TopVendorShare }).ToList(),
            Totals = new object?[] { "Tổng cộng", cov.Sum(c => c.Spend), cov.Sum(c => c.OnContract), cov.Sum(c => c.Spot), total == 0 ? 0m : Math.Round(cov.Sum(c => c.OnContract) * 100 / total, 1), null, null }
        });
        var opp = SpendAnalytics.Opportunities(rows);
        tables.Add(new ReportTable
        {
            Title = "Cơ hội gom nhu cầu / hợp đồng khung", Width = 12,
            Note = "Ước tính = chi tiêu ngoài hợp đồng × 3% (giả định để xếp ưu tiên, không phải cam kết tiết kiệm).",
            Columns = { new("Nhóm hàng"), new("Chi tiêu ngoài hợp đồng", ColumnKind.Money), new("Số NCC", ColumnKind.Number), new("Đơn nhỏ", ColumnKind.Number), new("Lý do"), new("Ước tính tiết kiệm", ColumnKind.Money) },
            Rows = opp.Select(o => new object?[] { o.Category, o.SpotSpend, o.Vendors, o.SmallOrders, o.Reason, o.Estimated }).ToList()
        });
        return tables;
    }

    public async Task<IActionResult> Index(DateTime? from, DateTime? to, string? department, ProcurementMethod? method, string dim = "category", int top = 15, bool csv = false)
    {
        var f = from ?? DateTime.Today.AddMonths(-12).AddDays(1); var t = to ?? DateTime.Today;
        var rows = await SpendAnalytics.LoadAsync(_db, f, t, department, method);
        var tables = Build(rows, dim, Math.Clamp(top, 5, 500));
        if (csv) return File(XlsxWriter.Write(I18n.T("Phân tích chi tiêu"), $"{f:dd/MM/yyyy} – {t:dd/MM/yyyy}", tables), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "phan-tich-chi-tieu.xlsx");
        var conc = SpendAnalytics.ConcentrationOf(rows); var tail = SpendAnalytics.Tail(rows);
        ViewBag.From = f; ViewBag.To = t; ViewBag.Department = department; ViewBag.Method = method; ViewBag.Dim = dim; ViewBag.Top = top;
        ViewBag.Total = rows.Sum(r => r.Amount); ViewBag.Orders = rows.Select(r => r.PoId).Distinct().Count();
        ViewBag.OnContract = rows.Where(r => r.HasContract).Sum(r => r.Amount);
        ViewBag.Conc = conc; ViewBag.Tail = tail; ViewBag.Tables = tables;
        ViewBag.Departments = await _db.PurchaseRequests.Select(p => p.Department).Distinct().OrderBy(x => x).ToListAsync();
        ViewData["Title"] = "Phân tích chi tiêu";
        return View();
    }

    /// <summary>Thẻ nhóm hàng: chi tiêu theo tháng, nhà cung cấp, bao phủ hợp đồng và tiết kiệm của một nhóm hàng</summary>
    public async Task<IActionResult> Category(string name, DateTime? from, DateTime? to)
    {
        var f = from ?? DateTime.Today.AddMonths(-12).AddDays(1); var t = to ?? DateTime.Today;
        var rows = (await SpendAnalytics.LoadAsync(_db, f, t)).Where(r => r.Category == name).ToList();
        if (rows.Count == 0) { TempData["Error"] = I18n.T("Không có chi tiêu của nhóm hàng này trong kỳ."); return RedirectToAction(nameof(Index)); }
        var total = rows.Sum(r => r.Amount); var on = rows.Where(r => r.HasContract).Sum(r => r.Amount);
        var conc = SpendAnalytics.ConcentrationOf(rows);
        var sav = await _db.SavingsEntries.AsNoTracking().Where(e => e.CategoryName == name && e.Status != SavingsStatus.Rejected).ToListAsync();
        ViewBag.Name = name; ViewBag.From = f; ViewBag.To = t; ViewBag.Total = total; ViewBag.OnContract = on; ViewBag.Conc = conc; ViewBag.Savings = Savings.Totals(sav);
        ViewBag.Tables = new List<ReportTable>
        {
            new() { Title = "Chi tiêu theo tháng", Width = 12, Chart = ChartKind.Column, ChartLabel = 0, ChartValue = 2, Columns = { new("Tháng"), new("Số đơn hàng", ColumnKind.Number), new("Chi tiêu", ColumnKind.Money) },
                Rows = SpendAnalytics.Pivot(rows, r => r.Date.ToString("yyyy-MM"), true).Select(p => new object?[] { p.Key, p.Orders, p.Spend }).ToList() },
            new() { Title = "Nhà cung cấp trong nhóm", Width = 6, Chart = ChartKind.Bar, ChartLabel = 0, ChartValue = 2, Columns = { new("Nhà cung cấp"), new("Số đơn hàng", ColumnKind.Number), new("Chi tiêu", ColumnKind.Money), new("Tỷ trọng", ColumnKind.Percent) },
                Rows = SpendAnalytics.Pivot(rows, r => r.Vendor).Select(p => new object?[] { p.Key, p.Orders, p.Spend, p.Share }).ToList() },
            new() { Title = "Theo phòng ban", Width = 6, Columns = { new("Phòng ban"), new("Số đơn hàng", ColumnKind.Number), new("Chi tiêu", ColumnKind.Money), new("Tỷ trọng", ColumnKind.Percent) },
                Rows = SpendAnalytics.Pivot(rows, r => r.Department).Select(p => new object?[] { p.Key, p.Orders, p.Spend, p.Share }).ToList() },
        };
        ViewData["Title"] = "Nhóm hàng: " + name;
        return View();
    }
}
