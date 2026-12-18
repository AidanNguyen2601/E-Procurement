using System.Text.RegularExpressions;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một dòng kết quả đối chiếu 3 bên (PO – phiếu nhận – hóa đơn)</summary>
public record MatchLine(PurchaseOrderLine PoLine, decimal Ordered, decimal Received, decimal InvoicedBefore, decimal Invoiced, decimal PoPrice, decimal InvoicePrice, List<string> Issues);

public class MatchResult
{
    public List<MatchLine> Lines { get; } = new();
    public List<string> Issues { get; } = new();
    public bool Ok => Issues.Count == 0 && Lines.All(l => l.Issues.Count == 0);
    public string Summary => Ok ? "Khớp 3 bên: số lượng ≤ đã nhận, đơn giá ≤ PO, thuế GTGT đúng."
        : string.Join("; ", Issues.Concat(Lines.SelectMany(l => l.Issues.Select(i => $"{l.PoLine.Description}: {i}"))));
}

/// <summary>Đề xuất số tiền cho đề nghị thanh toán theo hóa đơn</summary>
public record PaymentProposal(decimal Amount, decimal Penalty, int LateDays, decimal AdvanceDeduction, string Note, decimal Retention = 0, decimal CreditDeduction = 0, IReadOnlyList<int>? CreditNoteIds = null)
{
    public decimal Net => Amount - Penalty - AdvanceDeduction - Retention - CreditDeduction;
}

/// <summary>Nghiệp vụ hóa đơn / thanh toán: đối chiếu 3 bên, hạn thanh toán, phạt chậm giao, khấu trừ tạm ứng</summary>
public class FinanceService
{
    /// <summary>Sai lệch làm tròn cho phép khi so tiền thuế (đ)</summary>
    public const decimal VatTolerance = 1000;
    private readonly EProcDbContext _db;
    private readonly decimal _qtyTol, _priceTol;
    public FinanceService(EProcDbContext db, Microsoft.Extensions.Options.IOptions<ProcurementSettings>? settings = null)
    {
        _db = db; _qtyTol = Math.Max(0, settings?.Value.MatchQtyTolerancePercent ?? 0); _priceTol = Math.Max(0, settings?.Value.MatchPriceTolerancePercent ?? 0);
    }

    /// <summary>Hạn thanh toán: lấy số ngày trong điều khoản thanh toán của PO ("… 30 ngày …"), mặc định 30 ngày</summary>
    public static DateTime DueDate(DateTime invoiceDate, string? paymentTerms)
    {
        var m = paymentTerms == null ? null : Regex.Match(paymentTerms, @"(\d{1,3})\s*ngày");
        var days = m is { Success: true } && int.TryParse(m.Groups[1].Value, out var d) && d is > 0 and <= 365 ? d : 30;
        return invoiceDate.Date.AddDays(days);
    }

    /// <summary>Đối chiếu hóa đơn với PO (đơn giá, VAT) và phiếu nhận (số lượng lũy kế ≤ đã nhận đạt)</summary>
    /// <param name="ignoreInvoiceId">Hóa đơn sắp bị thay thế (chưa lưu trạng thái từ chối): không tính vào số đã xuất hóa đơn</param>
    public async Task<MatchResult> MatchAsync(Invoice inv, PurchaseOrder po, int? ignoreInvoiceId = null)
    {
        var r = new MatchResult();
        if (inv.VendorId != po.VendorId) r.Issues.Add("Hóa đơn không cùng nhà cung cấp với PO");
        if (po.Status is PoStatus.Cancelled or PoStatus.Draft or PoStatus.PendingApproval) r.Issues.Add($"PO đang ở trạng thái {po.Status.GetDisplayName()}");
        if (inv.IsPriceAdjustment)
        {
            // hóa đơn điều chỉnh tăng: không có số lượng, chỉ đối chiếu với chênh lệch giá còn lại của đơn
            var gap = await PriceSettlement.LoadAsync(_db, po.Id, inv.Id);
            if (inv.SubTotal > Math.Max(0, gap.Net)) r.Issues.Add($"Tiền điều chỉnh {inv.SubTotal.ToMoney()} > chênh lệch giá còn phải trả {Math.Max(0, gap.Net).ToMoney()}");
            CheckTax(inv, po, r);
            return r;
        }
        var others = await _db.InvoiceLines.AsNoTracking()
            .Where(l => l.Invoice!.PurchaseOrderId == po.Id && l.InvoiceId != inv.Id && l.InvoiceId != ignoreInvoiceId && l.Invoice.Status != InvoiceStatus.Rejected)
            .GroupBy(l => l.PurchaseOrderLineId).Select(g => new { g.Key, Q = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        foreach (var l in inv.Lines)
        {
            var pl = po.Lines.FirstOrDefault(x => x.Id == l.PurchaseOrderLineId);
            if (pl == null) { r.Issues.Add("Có dòng không thuộc PO"); continue; }
            var before = others.GetValueOrDefault(pl.Id);
            var issues = new List<string>();
            if (before + l.Quantity > pl.ReceivedQuantity * (1 + _qtyTol / 100m)) issues.Add($"SL hóa đơn lũy kế {(before + l.Quantity).ToQty()} > SL đã nhận đạt {pl.ReceivedQuantity.ToQty()}" + (_qtyTol > 0 ? $" (dung sai {_qtyTol:0.##}%)" : ""));
            if (l.UnitPrice > pl.UnitPrice * (1 + _priceTol / 100m)) issues.Add($"đơn giá {l.UnitPrice.ToMoney()} > giá PO {pl.UnitPrice.ToMoney()}" + (_priceTol > 0 ? $" (dung sai {_priceTol:0.##}%)" : ""));
            r.Lines.Add(new MatchLine(pl, pl.Quantity, pl.ReceivedQuantity, before, l.Quantity, pl.UnitPrice, l.UnitPrice, issues));
        }
        if (inv.Lines.Count == 0) r.Issues.Add("Hóa đơn chưa có dòng hàng");
        CheckTax(inv, po, r);
        return r;
    }

    private static void CheckTax(Invoice inv, PurchaseOrder po, MatchResult r)
    {
        var expectedVat = Math.Round(inv.SubTotal * po.VatPercent / 100m, 0);
        if (Math.Abs(inv.VatAmount - expectedVat) > VatTolerance) r.Issues.Add($"Thuế GTGT {inv.VatAmount.ToMoney()} ≠ {po.VatPercent:0.#}% × tiền hàng ({expectedVat.ToMoney()})");
        if (inv.Total != inv.SubTotal + inv.VatAmount) r.Issues.Add("Tổng thanh toán ≠ tiền hàng + thuế");
    }

    /// <summary>
    /// Đơn hàng vừa đổi giá: đối chiếu lại các hóa đơn chưa lên đề nghị thanh toán. Hóa đơn Giám đốc đã chấp nhận sai lệch thì giữ nguyên, trừ khi giá giảm.
    /// Trả về các hóa đơn đổi trạng thái (nơi gọi ghi nhật ký và lưu).
    /// </summary>
    public async Task<List<(Invoice Invoice, bool Ok)>> RematchAsync(PurchaseOrder po, bool priceCut)
    {
        var changed = new List<(Invoice, bool)>();
        var open = await _db.Invoices.Include(i => i.Lines).Where(i => i.PurchaseOrderId == po.Id && (i.Status == InvoiceStatus.Received || i.Status == InvoiceStatus.Matched || i.Status == InvoiceStatus.Exception)).ToListAsync();
        foreach (var inv in open)
        {
            var m = await MatchAsync(inv, po);
            if (!m.Ok && inv.Status == InvoiceStatus.Matched && inv.DecisionNote != null && !priceCut) continue;
            var to = m.Ok ? InvoiceStatus.Matched : InvoiceStatus.Exception;
            inv.MatchNote = m.Summary.Length > 2000 ? m.Summary[..2000] : m.Summary;
            if (inv.Status != to) { inv.Status = to; changed.Add((inv, m.Ok)); }
        }
        return changed;
    }

    /// <summary>
    /// Đề xuất thanh toán hóa đơn: phạt chậm giao theo hợp đồng (số ngày trễ của lần nhận hàng cuối so với hạn giao PO,
    /// % / ngày × tiền hàng, tối đa mức trần) và khấu trừ tạm ứng theo tỷ lệ tạm ứng / giá trị hợp đồng cho đến khi thu hồi hết.
    /// </summary>
    public async Task<PaymentProposal> ProposeAsync(Invoice inv, PurchaseOrder po)
    {
        decimal penalty = 0, advance = 0, retention = 0; var late = 0; var notes = new List<string>();
        var contract = po.ContractId.HasValue ? await _db.Contracts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == po.ContractId) : null;
        if (contract != null)
        {
            var lastReceipt = await _db.GoodsReceipts.Where(g => g.PurchaseOrderId == po.Id).MaxAsync(g => (DateTime?)g.ReceiptDate);
            var promised = po.DeliveryDate.Date;
            if (lastReceipt.HasValue && lastReceipt.Value.Date > promised)
            {
                late = (lastReceipt.Value.Date - promised).Days;
                var pct = Math.Min(contract.LatePenaltyCapPercent, contract.LatePenaltyPercentPerDay * late);
                penalty = Math.Round(inv.SubTotal * pct / 100m, 0);
                if (penalty > 0) notes.Add($"Phạt chậm giao {late} ngày × {contract.LatePenaltyPercentPerDay:0.###}%/ngày (tối đa {contract.LatePenaltyCapPercent:0.#}%) = {pct:0.###}% tiền hàng");
            }
            // thu hồi tạm ứng theo lộ trình và giữ lại bảo hành theo điều khoản hợp đồng (bỏ qua đề nghị cũ của chính hóa đơn này)
            var ledger = ContractClose.Ledger(contract, await _db.Payments.AsNoTracking().Where(p => p.ContractId == contract.Id && p.InvoiceId != inv.Id).ToListAsync());
            var d = ContractClose.Deductions(contract, inv.Total, ledger);
            advance = d.Advance; retention = d.Retention;
            if (!string.IsNullOrEmpty(d.Note)) notes.Add(d.Note);
        }
        // Trừ các hóa đơn ghi có đã xác nhận của NCC (nguyên từng chứng từ, không vượt số phải trả)
        var pending = await _db.VendorCreditNotes.AsNoTracking().Where(c => c.VendorId == inv.VendorId && c.Status == CreditNoteStatus.Confirmed).OrderBy(c => c.Id).Select(c => new { c.Id, c.Total, c.Number }).ToListAsync();
        var alloc = CreditNoteRules.Allocate(pending.Select(c => (c.Id, c.Total)).ToList(), inv.Total - penalty - advance - retention);
        if (alloc.Ids.Count > 0) notes.Add("Trừ ghi có " + string.Join(", ", pending.Where(c => alloc.Ids.Contains(c.Id)).Select(c => c.Number)));
        return new PaymentProposal(inv.Total, penalty, late, advance, string.Join("; ", notes), retention, alloc.Sum, alloc.Ids);
    }

    /// <summary>Đã thanh toán / đã cam kết của một hợp đồng (gồm VAT)</summary>
    public async Task<(decimal Paid, decimal Requested, decimal AdvancePaid, decimal AdvanceRecovered)> ContractPaymentsAsync(int contractId)
    {
        var ps = await _db.Payments.AsNoTracking().Where(p => p.ContractId == contractId && p.Status != PaymentStatus.Rejected).ToListAsync();
        return (ps.Where(p => p.Status == PaymentStatus.Paid).Sum(p => p.NetAmount), ps.Where(p => p.Status != PaymentStatus.Paid).Sum(p => p.NetAmount),
            ps.Where(p => p.Type == PaymentType.Advance && p.Status == PaymentStatus.Paid).Sum(p => p.NetAmount), ps.Sum(p => p.AdvanceDeduction));
    }
}

/// <summary>Quy tắc trừ hóa đơn ghi có vào đề nghị thanh toán</summary>
public static class CreditNoteRules
{
    /// <summary>Chọn các chứng từ ghi có (theo thứ tự) để trừ, mỗi chứng từ trừ nguyên số tiền và tổng không vượt số phải trả</summary>
    public static (List<int> Ids, decimal Sum) Allocate(IReadOnlyList<(int Id, decimal Total)> notes, decimal available)
    {
        var ids = new List<int>(); decimal sum = 0;
        if (available <= 0) return (ids, 0);
        foreach (var (id, total) in notes)
        {
            if (total <= 0 || sum + total > available) continue;
            ids.Add(id); sum += total;
        }
        return (ids, sum);
    }

    /// <summary>Tổng ghi có không được vượt giá trị hóa đơn gốc (hoặc giá trị đã nhận của PO nếu không chọn hóa đơn)</summary>
    public static string? Validate(decimal subTotal, decimal vat, decimal total, decimal ceiling, decimal alreadyCredited)
    {
        if (subTotal <= 0) return "Nhập tiền hàng giảm lớn hơn 0.";
        if (vat < 0) return "Thuế GTGT giảm không được âm.";
        if (total != subTotal + vat) return "Tổng giảm trừ ≠ tiền hàng + thuế.";
        if (alreadyCredited + total > ceiling) return $"Tổng ghi có ({(alreadyCredited + total):N0}) vượt giá trị chứng từ gốc ({ceiling:N0}).";
        return null;
    }
}

public static class CreditNoteApply
{
    /// <summary>Có thể trừ ghi có vào đề nghị thanh toán đang chờ duyệt không (cùng NCC, đề nghị theo hóa đơn, còn đủ số phải chi)</summary>
    public static string? CanApplyToPending(VendorCreditNote c, Payment p)
    {
        if (c.Status != CreditNoteStatus.Confirmed) return "Chứng từ ghi có chưa được xác nhận hoặc đã trừ.";
        if (p.Status != PaymentStatus.Requested) return "Chỉ trừ vào đề nghị thanh toán đang chờ duyệt.";
        if (p.VendorId != c.VendorId) return "Đề nghị thanh toán không thuộc cùng nhà cung cấp.";
        if (p.Type != PaymentType.Invoice) return "Chỉ trừ vào đề nghị thanh toán theo hóa đơn.";
        if (c.Total > p.NetAmount) return "Số ghi có lớn hơn số thực chi của đề nghị.";
        return null;
    }
}
