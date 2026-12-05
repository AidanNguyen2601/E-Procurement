using System.Text;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Chi theo lô: xuất file chuyển khoản hàng loạt cho ngân hàng và ghi nhận đã chi theo lô</summary>
public partial class PaymentsController
{
    private IQueryable<Payment> ApprovedQuery() => Db.Payments.Include(p => p.Vendor).Include(p => p.Invoice).Where(p => p.Status == PaymentStatus.Approved);

    [Authorize(Roles = AppRoles.Finance)]
    public async Task<IActionResult> Bank()
    {
        var list = await ApprovedQuery().AsNoTracking().OrderBy(p => p.Number).ToListAsync();
        var (rows, problems) = BankFile.Build(list, Settings.BankChangeHoldDays);
        ViewBag.Rows = rows; ViewBag.Problems = problems; ViewBag.Payments = list.ToDictionary(p => p.Id);
        ViewData["Title"] = "Chi theo lô";
        return View();
    }

    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportBank(List<int>? ids, string format = "csv")
    {
        if (ids == null || ids.Count == 0) { TempData["Error"] = I18n.T("Chọn ít nhất một đề nghị."); return RedirectToAction(nameof(Bank)); }
        var list = await ApprovedQuery().Where(p => ids.Contains(p.Id)).ToListAsync();
        var (rows, problems) = BankFile.Build(list, Settings.BankChangeHoldDays);
        if (rows.Count == 0) { TempData["Error"] = I18n.T("Không có đề nghị nào đủ điều kiện xuất file: ") + string.Join("; ", problems.Select(p => $"{p.PaymentNumber} ({p.Reason})")); return RedirectToAction(nameof(Bank)); }
        foreach (var r in rows) Log(DocType.Payment, r.PaymentId, I18n.T("Đưa vào file chi ngân hàng"), $"{r.Amount.ToMoney()} đ → {r.Account}");
        await Db.SaveChangesAsync();
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
        if (format == "xlsx")
        {
            var t = new ReportTable
            {
                Title = "Danh sách chi", Columns = { new("STT"), new("Số tài khoản"), new("Tên người thụ hưởng"), new("Ngân hàng"), new("Số tiền (VND)", ColumnKind.Money), new("Nội dung"), new("Mã đề nghị") },
                Rows = rows.Select((r, i) => new object?[] { i + 1, r.Account, r.BeneficiaryName, r.Bank, r.Amount, r.Content, r.PaymentNumber }).ToList(),
                Totals = new object?[] { null, null, "Tổng cộng", null, rows.Sum(r => r.Amount), null, null }
            };
            return File(XlsxWriter.Write("Danh sách chi " + stamp, null, new[] { t }), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"chi-ngan-hang-{stamp}.xlsx");
        }
        return File(Encoding.UTF8.GetBytes(BankFile.Csv(rows)), "text/csv", $"chi-ngan-hang-{stamp}.csv");
    }

    /// <summary>Ghi nhận đã chi cho nhiều đề nghị một lần (cùng số chứng từ chi / số lô ngân hàng)</summary>
    [Authorize(Roles = AppRoles.Finance)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkPaidBatch(List<int>? ids, DateTime paidAt, string? batchRef)
    {
        IActionResult Back(string? err = null, string? ok = null) { if (err != null) TempData["Error"] = err; if (ok != null) TempData["Success"] = ok; return RedirectToAction(nameof(Bank)); }
        if (ids == null || ids.Count == 0) return Back(I18n.T("Chọn ít nhất một đề nghị."));
        if (string.IsNullOrWhiteSpace(batchRef)) return Back(I18n.T("Nhập số chứng từ chi / số lô ngân hàng."));
        if (paidAt.Date > DateTime.Today) return Back(I18n.T("Ngày chi không được ở tương lai."));
        var list = await ApprovedQuery().Where(p => ids.Contains(p.Id)).ToListAsync();
        if (list.Count == 0) return Back(I18n.T("Không có đề nghị đã duyệt trong danh sách chọn."));
        foreach (var x in list) if (await SodGuardAsync(Sod.PayApproveRelease, new int?[] { x.ApprovedById }, I18n.T("người duyệt thanh toán không được trực tiếp ghi nhận chi") + " (" + x.Number + ")") is string sod) return Back(sod);
        foreach (var x in list) if (BankHoldBlock(x.Vendor) is string hold) return Back(hold + " (" + x.Number + ")");
        foreach (var x in list) if (EarlyDiscountRules.CheckPaidDate(x.EarlyDiscountAmount, x.EarlyDiscountDeadline, paidAt) is string late) return Back(I18n.T(late) + " (" + x.Number + ")");
        foreach (var p in list)
        {
            p.Status = PaymentStatus.Paid; p.PaidAt = paidAt.Date; p.PaidById = Me; p.PaymentRef = batchRef.Trim();
            if (p.Invoice != null) p.Invoice.Status = InvoiceStatus.Paid;
            Log(DocType.Payment, p.Id, $"Đã chi {p.NetAmount.ToMoney()} đ", $"UNC {p.PaymentRef} ngày {p.PaidAt:dd/MM/yyyy} (chi theo lô)");
            if (p.InvoiceId.HasValue) Log(DocType.Invoice, p.InvoiceId.Value, $"Đã thanh toán theo {p.Number}");
            if (p.ContractId.HasValue) Log(DocType.Contract, p.ContractId.Value, $"Thanh toán {p.Type.GetDisplayName().ToLower()} {p.Number}: {p.NetAmount.ToMoney()} đ");
        }
        await Db.SaveChangesAsync();
        return Back(ok: I18n.T("Đã ghi nhận chi {0} đề nghị, tổng {1} đ.", list.Count, list.Sum(p => p.NetAmount).ToMoney()));
    }
}
