using System.Globalization;
using System.Text;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

public record BankRow(int PaymentId, string PaymentNumber, string Account, string BeneficiaryName, string Bank, decimal Amount, string Content);
public record BankProblem(int PaymentId, string PaymentNumber, string Vendor, string Reason);

/// <summary>File chi hàng loạt cho ngân hàng: danh sách thụ hưởng (tài khoản, tên, ngân hàng, số tiền, nội dung không dấu ≤ 140 ký tự)</summary>
public static class BankFile
{
    /// <summary>Bỏ dấu tiếng Việt, ký tự đặc biệt – ngân hàng thường chỉ nhận ASCII trong nội dung chuyển khoản</summary>
    public static string Ascii(string? s, int max = 140)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var n = s.Normalize(NormalizationForm.FormD); var sb = new StringBuilder();
        foreach (var c in n)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c < 128 && (char.IsLetterOrDigit(c) || " .,-/()".Contains(c)) ? c : ' ');
        }
        var t = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return t.Length > max ? t[..max].TrimEnd() : t;
    }

    public static string AccountOk(string? acc)
    {
        var d = new string((acc ?? "").Where(char.IsLetterOrDigit).ToArray());
        return d.Length is >= 6 and <= 20 ? d : "";
    }

    /// <summary>Tách các đề nghị đủ điều kiện chi và các đề nghị phải xử lý trước (thiếu tài khoản, số tiền ≤ 0, chưa duyệt)</summary>
    public static (List<BankRow> Rows, List<BankProblem> Problems) Build(IEnumerable<Payment> payments, int holdDays = 0, DateTime? now = null)
    {
        var rows = new List<BankRow>(); var problems = new List<BankProblem>();
        foreach (var p in payments.OrderBy(p => p.Number))
        {
            var v = p.Vendor?.Name ?? "";
            if (p.Status != PaymentStatus.Approved) { problems.Add(new(p.Id, p.Number, v, I18n.T("Chưa ở trạng thái đã duyệt"))); continue; }
            if (p.NetAmount <= 0) { problems.Add(new(p.Id, p.Number, v, I18n.T("Số tiền thực chi ≤ 0"))); continue; }
            if (BankChangeRules.HoldUntil(p.Vendor?.BankChangedAt, holdDays) is DateTime hold && hold > (now ?? DateTime.Now)) { problems.Add(new(p.Id, p.Number, v, I18n.T("Tài khoản NCC vừa đổi – tạm giữ chi đến {0:dd/MM/yyyy HH:mm}", hold))); continue; }
            var acc = AccountOk(p.Vendor?.BankAccount);
            if (acc == "") { problems.Add(new(p.Id, p.Number, v, I18n.T("NCC chưa có số tài khoản hợp lệ"))); continue; }
            if (string.IsNullOrWhiteSpace(p.Vendor?.BankName)) { problems.Add(new(p.Id, p.Number, v, I18n.T("NCC chưa có tên ngân hàng"))); continue; }
            var content = Ascii($"TT {p.Number} {(p.Invoice != null ? "HD " + p.Invoice.InvoiceNo : p.Type.ToString())} {p.Vendor!.Name}");
            rows.Add(new(p.Id, p.Number, acc, Ascii(p.Vendor!.Name, 100).ToUpperInvariant(), Ascii(p.Vendor.BankName, 100), p.NetAmount, content));
        }
        return (rows, problems);
    }

    public static string Csv(IEnumerable<BankRow> rows)
    {
        static string C(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder("﻿" + "STT,So tai khoan,Ten nguoi thu huong,Ngan hang,So tien (VND),Noi dung,Ma de nghi\r\n");
        var i = 0;
        foreach (var r in rows) sb.Append($"{++i},{C(r.Account)},{C(r.BeneficiaryName)},{C(r.Bank)},{r.Amount.ToString("0", CultureInfo.InvariantCulture)},{C(r.Content)},{C(r.PaymentNumber)}\r\n");
        return sb.ToString();
    }
}
