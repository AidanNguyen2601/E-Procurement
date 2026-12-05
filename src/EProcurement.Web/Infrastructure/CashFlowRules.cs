using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public record DiscountTerm(decimal Percent, int Days);
public enum DiscountAdvice { NoTerm, Take, Skip, Expired }
public record CashItem(DateTime Date, decimal Amount, string Kind, string Ref, string Party);
public record CashBucket(string Label, DateTime From, DateTime To, decimal Invoices, decimal Payments, decimal Commitments)
{
    public decimal Total => Invoices + Payments + Commitments;
}
public record DiscountOpp(int InvoiceId, string Number, string Vendor, decimal Total, decimal Percent, int Days, int NetDays, DateTime Deadline, decimal Saving, decimal Annualized, DiscountAdvice Advice);

/// <summary>Quy tắc dòng tiền và chiết khấu thanh toán sớm – thuần logic, kiểm thử được</summary>
public static class CashFlowRules
{
    /// <summary>Điều khoản hiệu lực: hóa đơn ghi đè nếu có, không thì theo NCC; chưa đủ % và số ngày thì không có chiết khấu</summary>
    public static DiscountTerm? EffectiveTerm(decimal? invoicePercent, int? invoiceDays, decimal vendorPercent, int vendorDays)
    {
        var pct = invoicePercent ?? vendorPercent; var days = invoicePercent.HasValue ? invoiceDays ?? 0 : vendorDays;
        return pct > 0 && pct < 100 && days > 0 ? new DiscountTerm(pct, days) : null;
    }

    public static DateTime Deadline(DateTime invoiceDate, int days) => invoiceDate.Date.AddDays(days);
    public static decimal Saving(decimal total, decimal percent) => Math.Round(total * percent / 100m, 0);

    /// <summary>Lợi suất quy năm của việc trả sớm (ví dụ 2/10 net 30 ≈ 37,2%): d/(1−d) × 365/(hạn thường − hạn hưởng chiết khấu)</summary>
    public static decimal AnnualizedReturn(decimal percent, int discountDays, int netDays)
    {
        var d = percent / 100m;
        if (d <= 0 || d >= 1 || netDays <= discountDays) return 0;
        return Math.Round(d / (1 - d) * 365m / (netDays - discountDays) * 100m, 1);
    }

    public static DiscountAdvice Advise(DiscountTerm? t, DateTime invoiceDate, int netDays, DateTime today, decimal costOfFundsPercent)
    {
        if (t == null) return DiscountAdvice.NoTerm;
        if (today.Date > Deadline(invoiceDate, t.Days)) return DiscountAdvice.Expired;
        return AnnualizedReturn(t.Percent, t.Days, netDays) > costOfFundsPercent ? DiscountAdvice.Take : DiscountAdvice.Skip;
    }

    public static string AdviceText(DiscountAdvice a) => a switch
    {
        DiscountAdvice.Take => "Nên trả sớm", DiscountAdvice.Skip => "Giữ hạn thường (lợi suất thấp hơn chi phí vốn)", DiscountAdvice.Expired => "Đã quá hạn hưởng", _ => "Không có chiết khấu"
    };

    /// <summary>Gom các khoản chi theo tuần: quá hạn (trước hôm nay), từng tuần tiếp theo, phần còn lại</summary>
    public static List<CashBucket> Forecast(IEnumerable<CashItem> items, DateTime today, int weeks)
    {
        var list = items.ToList(); var start = today.Date;
        var res = new List<CashBucket> { Make("Quá hạn", DateTime.MinValue, start, list, true) };
        for (var w = 0; w < weeks; w++) res.Add(Make($"Tuần {w + 1} ({start.AddDays(w * 7):dd/MM})", start.AddDays(w * 7), start.AddDays((w + 1) * 7), list, false));
        res.Add(Make("Sau đó", start.AddDays(weeks * 7), DateTime.MaxValue, list, false));
        return res;

        static CashBucket Make(string label, DateTime from, DateTime to, List<CashItem> all, bool overdue)
        {
            var sel = all.Where(i => i.Date.Date >= from && i.Date.Date < to).ToList();
            return new CashBucket(label, from, to, sel.Where(i => i.Kind == "Hóa đơn").Sum(i => i.Amount), sel.Where(i => i.Kind == "Đề nghị thanh toán").Sum(i => i.Amount), sel.Where(i => i.Kind == "Cam kết hợp đồng").Sum(i => i.Amount));
        }
    }
}

public class CashFlowService
{
    private readonly EProcDbContext _db;
    public CashFlowService(EProcDbContext db) { _db = db; }

    public async Task<List<CashItem>> ItemsAsync(DateTime today)
    {
        var items = new List<CashItem>();
        var inv = await _db.Invoices.AsNoTracking().Include(i => i.Vendor).Where(i => i.Status != InvoiceStatus.Paid && i.Status != InvoiceStatus.Rejected).ToListAsync();
        items.AddRange(inv.Select(i => new CashItem(i.DueDate, i.Total, "Hóa đơn", i.Number, i.Vendor?.Name ?? "")));
        var pay = await _db.Payments.AsNoTracking().Include(p => p.Vendor).Where(p => p.InvoiceId == null && (p.Status == PaymentStatus.Requested || p.Status == PaymentStatus.Approved)).ToListAsync();
        items.AddRange(pay.Select(p => new CashItem(p.Status == PaymentStatus.Approved ? today : p.RequestedAt.AddDays(7), p.NetAmount > 0 ? p.NetAmount : p.Amount, "Đề nghị thanh toán", p.Number, p.Vendor?.Name ?? "")));
        var ms = await _db.ContractMilestones.AsNoTracking().Include(m => m.Contract).ThenInclude(c => c!.Vendor)
            .Where(m => m.DueDate != null && m.Contract!.Status == ContractStatus.Active && !_db.Payments.Any(p => p.MilestoneId == m.Id && p.Status != PaymentStatus.Rejected)).ToListAsync();
        items.AddRange(ms.Select(m => new CashItem(m.DueDate!.Value, m.Amount, "Cam kết hợp đồng", m.Contract!.Number + " – " + m.Name, m.Contract.Vendor?.Name ?? "")));
        return items;
    }

    public async Task<(List<DiscountOpp> Open, List<DiscountOpp> Missed)> DiscountsAsync(DateTime today, decimal costOfFunds)
    {
        var inv = await _db.Invoices.AsNoTracking().Include(i => i.Vendor).Where(i => i.Status != InvoiceStatus.Rejected).ToListAsync();
        var paid = (await _db.Payments.AsNoTracking().Where(p => p.InvoiceId != null && p.Status == PaymentStatus.Paid && p.PaidAt != null).Select(p => new { p.InvoiceId, p.PaidAt }).ToListAsync())
            .GroupBy(p => p.InvoiceId!.Value).ToDictionary(g => g.Key, g => g.Max(x => x.PaidAt!.Value));
        var open = new List<DiscountOpp>(); var missed = new List<DiscountOpp>();
        foreach (var i in inv)
        {
            var t = CashFlowRules.EffectiveTerm(i.EarlyDiscountPercent, i.EarlyDiscountDays, i.Vendor?.EarlyDiscountPercent ?? 0, i.Vendor?.EarlyDiscountDays ?? 0);
            if (t == null) continue;
            var net = Math.Max(1, (int)(i.DueDate.Date - i.InvoiceDate.Date).TotalDays);
            var deadline = CashFlowRules.Deadline(i.InvoiceDate, t.Days);
            var opp = new DiscountOpp(i.Id, i.Number, i.Vendor?.Name ?? "", i.Total, t.Percent, t.Days, net, deadline, CashFlowRules.Saving(i.Total, t.Percent), CashFlowRules.AnnualizedReturn(t.Percent, t.Days, net), CashFlowRules.Advise(t, i.InvoiceDate, net, today, costOfFunds));
            if (i.Status == InvoiceStatus.Paid)
            {
                if (paid.TryGetValue(i.Id, out var at) && at.Date > deadline && at >= today.AddDays(-180)) missed.Add(opp with { Advice = DiscountAdvice.Expired });
            }
            else open.Add(opp);
        }
        return (open.OrderByDescending(o => o.Advice == DiscountAdvice.Take).ThenByDescending(o => o.Saving).ToList(), missed.OrderByDescending(o => o.Saving).ToList());
    }
}
