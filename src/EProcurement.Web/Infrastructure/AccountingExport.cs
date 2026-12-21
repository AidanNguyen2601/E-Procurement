using System.Globalization;
using System.Text;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Tài khoản kế toán dùng khi xuất bút toán (mặc định theo hệ thống tài khoản Thông tư 200); sửa tại Tài chính › Xuất bút toán kế toán</summary>
public class AccountingSettings
{
    public string Payable { get; set; } = "331";
    public string VatInput { get; set; } = "1331";
    /// <summary>Tài khoản ghi nhận hàng / chi phí khi không có ánh xạ theo nhóm hàng</summary>
    public string Expense { get; set; } = "156";
    public string Bank { get; set; } = "112";
    public string FinIncome { get; set; } = "515";
    public string OtherIncome { get; set; } = "711";
    public string FctVat { get; set; } = "3331";
    public string FctCit { get; set; } = "3334";
    public string Pit { get; set; } = "3335";
    /// <summary>Mỗi dòng "MÃ NHÓM HÀNG=TÀI KHOẢN", ví dụ VPP=6422</summary>
    public string CategoryAccounts { get; set; } = "";
    /// <summary>Chi phí khi xuất kho cho phòng ban (mặc định chi phí quản lý doanh nghiệp)</summary>
    public string IssueExpense { get; set; } = "642";
    /// <summary>Mỗi dòng "TÊN PHÒNG BAN=TÀI KHOẢN", ví dụ Phân xưởng 1=6272</summary>
    public string DepartmentAccounts { get; set; } = "";
    /// <summary>Kiểm kê thiếu chờ xử lý / thừa chờ giải quyết</summary>
    public string StockShortage { get; set; } = "1381";
    public string StockSurplus { get; set; } = "3381";

    private static Dictionary<string, string> Map(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split('=', 2, StringSplitOptions.TrimEntries)).Where(p => p.Length == 2 && p[0].Length > 0 && p[1].Length > 0)
            .GroupBy(p => p[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[1], StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> DepartmentMap() => Map(DepartmentAccounts);
    public string IssueExpenseFor(string? department) => department != null && DepartmentMap().TryGetValue(department, out var a) ? a : IssueExpense;

    public Dictionary<string, string> CategoryMap() =>
        (CategoryAccounts ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split('=', 2, StringSplitOptions.TrimEntries)).Where(p => p.Length == 2 && p[0].Length > 0 && p[1].Length > 0)
            .GroupBy(p => p[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First()[1], StringComparer.OrdinalIgnoreCase);

    public string ExpenseFor(string? categoryCode) => categoryCode != null && CategoryMap().TryGetValue(categoryCode, out var a) ? a : Expense;

    /// <summary>Lỗi cấu hình (rỗng = dùng được): tài khoản chỉ gồm chữ số, tối đa 12 ký tự</summary>
    public List<string> Validate()
    {
        var errs = new List<string>();
        foreach (var (name, v) in new[] { ("Phải trả NCC", Payable), ("Thuế GTGT đầu vào", VatInput), ("Hàng / chi phí mặc định", Expense), ("Tiền gửi ngân hàng", Bank),
                     ("Thu nhập tài chính (chiết khấu)", FinIncome), ("Thu nhập khác (phạt)", OtherIncome), ("Thuế GTGT nhà thầu", FctVat), ("Thuế TNDN nhà thầu", FctCit), ("Thuế TNCN", Pit),
                     ("Chi phí xuất kho cho phòng ban", IssueExpense), ("Kiểm kê thiếu", StockShortage), ("Kiểm kê thừa", StockSurplus) })
            if (!ValidAccount(v)) errs.Add($"Tài khoản «{name}» không hợp lệ (chỉ chữ số, tối đa 12 ký tự).");
        foreach (var kv in CategoryMap()) if (!ValidAccount(kv.Value)) errs.Add($"Tài khoản của nhóm {kv.Key} không hợp lệ.");
        foreach (var kv in DepartmentMap()) if (!ValidAccount(kv.Value)) errs.Add($"Tài khoản của phòng ban {kv.Key} không hợp lệ.");
        return errs;
    }
    public static bool ValidAccount(string? a) => !string.IsNullOrWhiteSpace(a) && a.Trim().Length <= 12 && a.Trim().All(char.IsDigit);
}

/// <summary>Một dòng bút toán dạng cặp Nợ / Có (một vế Nợ ↔ một vế Có) – dạng phổ biến để nhập vào phần mềm kế toán</summary>
public record JournalLine(DateTime Date, string DocType, string DocNumber, string Description, string Debit, string Credit, decimal Amount,
    string VendorCode, string VendorName, string TaxCode, string? Reference);

/// <summary>Lập bút toán từ hóa đơn, thanh toán, hóa đơn ghi có, xuất kho và kiểm kê. Các hàm thuần (không đọc dữ liệu) để kiểm thử.</summary>
public static class AccountingRules
{
    public static readonly InvoiceStatus[] ExportableInvoice = { InvoiceStatus.Matched, InvoiceStatus.PaymentRequested, InvoiceStatus.Paid };
    public static readonly CreditNoteStatus[] ExportableCredit = { CreditNoteStatus.Confirmed, CreditNoteStatus.Applied };

    public record Result(List<JournalLine> Lines, string? Problem)
    {
        public bool Ok => Problem == null;
        public decimal Debit => Lines.Sum(l => l.Amount);
    }

    /// <summary>Hóa đơn mua vào: Nợ hàng / chi phí (theo nhóm hàng) + Nợ GTGT đầu vào / Có phải trả NCC</summary>
    public static Result ForInvoice(Invoice inv, Vendor v, IReadOnlyList<(string? Category, decimal Amount)> lines, AccountingSettings s)
    {
        if (inv.SubTotal < 0 || inv.VatAmount < 0) return Fail("Số tiền âm");
        if (inv.SubTotal + inv.VatAmount != inv.Total) return Fail($"Tổng {inv.Total:N0} ≠ tiền hàng {inv.SubTotal:N0} + thuế {inv.VatAmount:N0}");
        // Chia tiền hàng theo tài khoản của từng nhóm hàng; phần chênh làm tròn dồn vào nhóm lớn nhất để tổng đúng bằng tiền hàng
        var groups = lines.GroupBy(l => s.ExpenseFor(l.Category)).Select(g => (Account: g.Key, Amount: g.Sum(x => x.Amount))).Where(g => g.Amount != 0).ToList();
        if (groups.Count == 0) groups.Add((s.Expense, inv.SubTotal));
        else
        {
            var diff = inv.SubTotal - groups.Sum(g => g.Amount);
            if (diff != 0)
            {
                if (Math.Abs(diff) > Math.Max(1000m, inv.SubTotal * 0.01m)) return Fail($"Dòng hóa đơn ({groups.Sum(g => g.Amount):N0}) lệch tiền hàng ({inv.SubTotal:N0})");
                var i = groups.IndexOf(groups.OrderByDescending(g => g.Amount).First());
                groups[i] = (groups[i].Account, groups[i].Amount + diff);
            }
        }
        var desc = $"Mua hàng theo HĐ {inv.Series} {inv.InvoiceNo} – {v.Name}".Replace("  ", " ");
        var res = new List<JournalLine>();
        foreach (var g in groups.Where(g => g.Amount > 0)) res.Add(Line(inv.InvoiceDate, "Hóa đơn", inv.Number, desc, g.Account, s.Payable, g.Amount, v, inv.InvoiceNo));
        if (inv.VatAmount > 0) res.Add(Line(inv.InvoiceDate, "Hóa đơn", inv.Number, desc + " (GTGT)", s.VatInput, s.Payable, inv.VatAmount, v, inv.InvoiceNo));
        return res.Count == 0 ? Fail("Hóa đơn không có giá trị") : new Result(res, null);
    }

    /// <summary>Chi tiền: Nợ phải trả NCC = tiền chi + phạt + chiết khấu + thuế khấu trừ; Có tiền gửi (thực chi), thu nhập khác (phạt), thu nhập tài chính (chiết khấu), thuế phải nộp.
    /// Khoản trừ tạm ứng / hóa đơn ghi có / giữ lại bảo hành không có bút toán riêng vì đã nằm sẵn trên TK phải trả NCC.</summary>
    public static Result ForPayment(Payment p, Vendor v, AccountingSettings s)
    {
        if (p.NetAmount < 0 || p.PenaltyAmount < 0 || p.EarlyDiscountAmount < 0 || p.FctVatAmount < 0 || p.FctCitAmount < 0 || p.PitAmount < 0) return Fail("Có khoản âm");
        var date = (p.PaidAt ?? p.RequestedAt).Date;
        var desc = $"Chi trả NCC {v.Name} – {p.Number}" + (string.IsNullOrWhiteSpace(p.PaymentRef) ? "" : $" (UNC {p.PaymentRef})");
        var res = new List<JournalLine>();
        void Add(string credit, decimal amount, string suffix = "") { if (amount > 0) res.Add(Line(date, "Chi tiền", p.Number, desc + suffix, s.Payable, credit, amount, v, p.PaymentRef)); }
        Add(s.Bank, p.NetAmount); Add(s.OtherIncome, p.PenaltyAmount, " (phạt)"); Add(s.FinIncome, p.EarlyDiscountAmount, " (chiết khấu thanh toán)");
        Add(s.FctVat, p.FctVatAmount, " (GTGT nhà thầu)"); Add(s.FctCit, p.FctCitAmount, " (TNDN nhà thầu)"); Add(s.Pit, p.PitAmount, " (TNCN)");
        return res.Count == 0 ? Fail("Đề nghị không có số tiền") : new Result(res, null);
    }

    /// <summary>Hóa đơn ghi có / trả hàng: Nợ phải trả NCC / Có hàng (hoặc chi phí) và Có GTGT đầu vào</summary>
    public static Result ForCreditNote(VendorCreditNote c, Vendor v, AccountingSettings s)
    {
        if (c.SubTotal < 0 || c.VatAmount < 0) return Fail("Số tiền âm");
        if (c.SubTotal + c.VatAmount != c.Total) return Fail($"Tổng {c.Total:N0} ≠ tiền hàng {c.SubTotal:N0} + thuế {c.VatAmount:N0}");
        var desc = $"Giảm trừ công nợ NCC {v.Name} – HĐ điều chỉnh {c.CreditNoteNo}";
        var res = new List<JournalLine>();
        if (c.SubTotal > 0) res.Add(Line(c.NoteDate, "Ghi có", c.Number, desc, s.Payable, s.Expense, c.SubTotal, v, c.CreditNoteNo));
        if (c.VatAmount > 0) res.Add(Line(c.NoteDate, "Ghi có", c.Number, desc + " (GTGT)", s.Payable, s.VatInput, c.VatAmount, v, c.CreditNoteNo));
        return res.Count == 0 ? Fail("Chứng từ không có giá trị") : new Result(res, null);
    }

    /// <summary>Một lần hàng ra / vào kho đã tính giá vốn (xuất kho, điều chỉnh kiểm kê)</summary>
    public record StockMove(int Id, DateTime Date, StockMovementType Type, decimal Quantity, decimal Cost, string? Department, string? Category, string Document, string Warehouse);

    /// <summary>
    /// Kho: xuất cho phòng ban Nợ chi phí (theo phòng ban) / Có tài khoản hàng (theo nhóm hàng); kiểm kê thiếu Nợ 1381 / Có hàng; kiểm kê thừa Nợ hàng / Có 3381.
    /// Hàng vào kho đã ghi qua hóa đơn (Nợ hàng / Có 331) nên không lập lại từ phiếu nhận; chuyển kho không đổi tài khoản nên không có bút toán.
    /// Gộp theo ngày, chứng từ, phòng ban và cặp tài khoản.
    /// </summary>
    public static Result ForStock(IReadOnlyList<StockMove> moves, AccountingSettings s)
    {
        if (moves.Any(m => m.Cost < 0)) return Fail("Giá vốn âm");
        var res = new List<JournalLine>();
        foreach (var g in moves.Where(m => m.Cost > 0).GroupBy(m =>
                 {
                     var stock = s.ExpenseFor(m.Category);
                     return m.Type == StockMovementType.Issue ? (m.Date.Date, m.Document, Dept: m.Department ?? "", Dr: s.IssueExpenseFor(m.Department), Cr: stock, Kind: "Xuất kho")
                         : m.Quantity < 0 ? (m.Date.Date, m.Document, Dept: "", Dr: s.StockShortage, Cr: stock, Kind: "Kiểm kê thiếu")
                         : (m.Date.Date, m.Document, Dept: "", Dr: stock, Cr: s.StockSurplus, Kind: "Kiểm kê thừa");
                 }))
        {
            var k = g.Key;
            var desc = k.Kind == "Xuất kho" ? $"Xuất kho cho {(k.Dept == "" ? "(không ghi phòng ban)" : k.Dept)} – {g.First().Warehouse}" : $"{k.Kind} – {g.First().Warehouse}";
            res.Add(new JournalLine(k.Date, k.Kind, k.Document, desc, k.Dr, k.Cr, g.Sum(m => m.Cost), "", k.Dept, "", null));
        }
        return new Result(res, null);
    }

    /// <summary>Chi phí mua hàng: Nợ tài khoản hàng (theo nhóm hàng của dòng) / Có phải trả người bán dịch vụ; VAT Nợ 1331 / Có 331</summary>
    public static Result ForLandedCost(LandedCost c, Vendor provider, IReadOnlyList<(string? Category, decimal Amount)> lines, AccountingSettings s)
    {
        if (c.Amount <= 0 || c.VatAmount < 0) return Fail("Số tiền không hợp lệ");
        if (lines.Sum(l => l.Amount) != c.Amount) return Fail($"Phân bổ ({lines.Sum(l => l.Amount):N0}) lệch số tiền ({c.Amount:N0})");
        var desc = $"Chi phí mua hàng {c.Number} – {provider.Name}".Replace("  ", " ");
        var res = lines.GroupBy(l => s.ExpenseFor(l.Category)).Select(g => (Account: g.Key, Amount: g.Sum(x => x.Amount))).Where(g => g.Amount > 0)
            .Select(g => Line(c.Date, "Chi phí mua hàng", c.Number, desc, g.Account, s.Payable, g.Amount, provider, c.InvoiceRef)).ToList();
        if (c.VatAmount > 0) res.Add(Line(c.Date, "Chi phí mua hàng", c.Number, desc + " (GTGT)", s.VatInput, s.Payable, c.VatAmount, provider, c.InvoiceRef));
        return new Result(res, null);
    }

    private static Result Fail(string why) => new(new List<JournalLine>(), why);
    private static JournalLine Line(DateTime d, string type, string no, string desc, string dr, string cr, decimal amount, Vendor v, string? reference) =>
        new(d.Date, type, no, desc, dr, cr, amount, v.Code, v.Name, v.TaxCode, reference);

    // ---------------------------------------------------------------- xuất file
    private static readonly string[] Headers = { "Ngày hạch toán", "Loại chứng từ", "Số chứng từ", "Diễn giải", "TK Nợ", "TK Có", "Số tiền", "Mã NCC", "Tên NCC", "Mã số thuế", "Số hóa đơn / UNC" };

    public static ReportTable Table(IEnumerable<JournalLine> lines, string title)
    {
        var rows = lines.OrderBy(l => l.Date).ThenBy(l => l.DocNumber).ToList();
        return new ReportTable
        {
            Title = title,
            Columns = Headers.Select((h, i) => new ReportColumn(h, i switch { 0 => ColumnKind.Date, 6 => ColumnKind.Money, _ => ColumnKind.Text })).ToList(),
            Rows = rows.Select(l => new object?[] { l.Date, l.DocType, l.DocNumber, l.Description, l.Debit, l.Credit, l.Amount, l.VendorCode, l.VendorName, l.TaxCode, l.Reference }).ToList(),
            Totals = new object?[] { "Tổng cộng", null, null, null, null, null, rows.Sum(l => l.Amount), null, null, null, null }
        };
    }

    public static byte[] Xlsx(IEnumerable<JournalLine> lines, string title) => XlsxWriter.Write(title, $"{DateTime.Now:dd/MM/yyyy HH:mm}", new[] { Table(lines, title) });

    /// <summary>CSV UTF-8 có BOM (Excel mở đúng tiếng Việt), dấu phẩy, ngày dd/MM/yyyy, số không có dấu phân cách nghìn</summary>
    public static byte[] Csv(IEnumerable<JournalLine> lines)
    {
        static string Q(string? s) { s ??= ""; return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s; }
        var sb = new StringBuilder(string.Join(",", Headers.Select(Q))).Append("\r\n");
        foreach (var l in lines.OrderBy(l => l.Date).ThenBy(l => l.DocNumber))
            sb.Append(string.Join(",", new[] { l.Date.ToString("dd/MM/yyyy"), l.DocType, l.DocNumber, l.Description, l.Debit, l.Credit, l.Amount.ToString("0", CultureInfo.InvariantCulture), l.VendorCode, l.VendorName, l.TaxCode, l.Reference ?? "" }.Select(Q))).Append("\r\n");
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }
}

/// <summary>Gom chứng từ chưa xuất trong kỳ, lập bút toán, đánh dấu đợt xuất</summary>
public class AccountingExportService
{
    private readonly EProcDbContext _db;
    private readonly SettingsStore _store;
    public AccountingExportService(EProcDbContext db, SettingsStore store) { _db = db; _store = store; }

    public const string SettingsKey = "accounting";
    public Task<AccountingSettings> SettingsAsync() => _store.GetAsync(SettingsKey, () => new AccountingSettings());

    public class Preview
    {
        public List<JournalLine> Lines { get; } = new();
        public List<(string Type, string Number, string Problem)> Problems { get; } = new();
        public List<int> InvoiceIds { get; } = new();
        public List<int> PaymentIds { get; } = new();
        public List<int> CreditIds { get; } = new();
        public List<int> MovementIds { get; } = new();
        public List<int> LandedCostIds { get; } = new();
        /// <summary>Phát sinh kho trong kỳ nhưng chưa khóa sổ (giá vốn chưa chốt) – chưa xuất</summary>
        public int MovementsNotClosed { get; set; }
        public DateTime? LockedThrough { get; set; }
        public int Documents => InvoiceIds.Count + PaymentIds.Count + CreditIds.Count + MovementIds.Count + LandedCostIds.Count;
        public decimal Total => Lines.Sum(l => l.Amount);
    }

    /// <summary>Chứng từ chưa xuất trong kỳ (hóa đơn theo ngày hóa đơn, chi tiền theo ngày chi, ghi có theo ngày chứng từ); onlyBatch ≠ null: lấy đúng các chứng từ của đợt đó</summary>
    public async Task<Preview> BuildAsync(DateTime from, DateTime to, int? onlyBatch = null)
    {
        var s = await SettingsAsync(); var p = new Preview();
        var f = from.Date; var t = to.Date.AddDays(1);
        bool Pick(int? batch) => onlyBatch.HasValue ? batch == onlyBatch : batch == null;

        var invs = await _db.Invoices.AsNoTracking().Include(i => i.Vendor)
            .Where(i => (onlyBatch != null ? i.AccountingBatchId == onlyBatch : i.AccountingBatchId == null && i.InvoiceDate >= f && i.InvoiceDate < t) && AccountingRules.ExportableInvoice.Contains(i.Status)).OrderBy(i => i.InvoiceDate).ToListAsync();
        var ids = invs.Select(i => i.Id).ToList();
        var lineRows = await _db.InvoiceLines.AsNoTracking().Where(l => ids.Contains(l.InvoiceId))
            .Select(l => new { l.InvoiceId, l.Amount, Cat = l.PurchaseOrderLine!.Item!.Category!.Code }).ToListAsync();
        foreach (var i in invs)
        {
            var r = AccountingRules.ForInvoice(i, i.Vendor!, lineRows.Where(x => x.InvoiceId == i.Id).Select(x => (x.Cat, x.Amount)).ToList(), s);
            if (r.Ok) { p.Lines.AddRange(r.Lines); p.InvoiceIds.Add(i.Id); } else p.Problems.Add(("Hóa đơn", i.Number, r.Problem!));
        }
        var pays = await _db.Payments.AsNoTracking().Include(x => x.Vendor)
            .Where(x => x.Status == PaymentStatus.Paid && (onlyBatch != null ? x.AccountingBatchId == onlyBatch : x.AccountingBatchId == null && x.PaidAt >= f && x.PaidAt < t)).OrderBy(x => x.PaidAt).ToListAsync();
        foreach (var x in pays)
        {
            var r = AccountingRules.ForPayment(x, x.Vendor!, s);
            if (r.Ok) { p.Lines.AddRange(r.Lines); p.PaymentIds.Add(x.Id); } else p.Problems.Add(("Chi tiền", x.Number, r.Problem!));
        }
        var cns = await _db.VendorCreditNotes.AsNoTracking().Include(x => x.Vendor)
            .Where(x => AccountingRules.ExportableCredit.Contains(x.Status) && (onlyBatch != null ? x.AccountingBatchId == onlyBatch : x.AccountingBatchId == null && x.NoteDate >= f && x.NoteDate < t)).OrderBy(x => x.NoteDate).ToListAsync();
        foreach (var x in cns)
        {
            var r = AccountingRules.ForCreditNote(x, x.Vendor!, s);
            if (r.Ok) { p.Lines.AddRange(r.Lines); p.CreditIds.Add(x.Id); } else p.Problems.Add(("Ghi có", x.Number, r.Problem!));
        }
        var lcs = await _db.LandedCosts.AsNoTracking().Include(x => x.Vendor)
            .Where(x => x.CancelledAt == null && (onlyBatch != null ? x.AccountingBatchId == onlyBatch : x.AccountingBatchId == null && x.Date >= f && x.Date < t)).OrderBy(x => x.Date).ToListAsync();
        var lcIds = lcs.Select(x => x.Id).ToList();
        var lcLines = await _db.LandedCostLines.AsNoTracking().Where(l => lcIds.Contains(l.LandedCostId))
            .Select(l => new { l.LandedCostId, l.Amount, Cat = l.GoodsReceiptLine!.PurchaseOrderLine!.Item!.Category!.Code }).ToListAsync();
        foreach (var x in lcs)
        {
            var provider = x.Vendor ?? new Vendor { Code = "", Name = x.ProviderName ?? "" };
            var r = AccountingRules.ForLandedCost(x, provider, lcLines.Where(l => l.LandedCostId == x.Id).Select(l => (l.Cat, l.Amount)).ToList(), s);
            if (r.Ok) { p.Lines.AddRange(r.Lines); p.LandedCostIds.Add(x.Id); } else p.Problems.Add(("Chi phí mua hàng", x.Number, r.Problem!));
        }
        await AddStockAsync(p, s, f, t, onlyBatch);
        return p;
    }

    /// <summary>Xuất kho và điều chỉnh kiểm kê đã nằm trong kỳ khóa sổ (giá vốn đã chốt)</summary>
    private async Task AddStockAsync(Preview p, AccountingSettings s, DateTime f, DateTime t, int? onlyBatch)
    {
        var locks = InventoryLock.Active(await _db.InventoryCloses.AsNoTracking().Where(c => c.ReopenedAt == null).ToListAsync());
        p.LockedThrough = locks.Count == 0 ? null : locks.Values.Min();
        var q = _db.StockMovements.AsNoTracking().Where(m => m.Type == StockMovementType.Issue || m.Type == StockMovementType.Adjust);
        q = onlyBatch != null ? q.Where(m => m.AccountingBatchId == onlyBatch) : q.Where(m => m.AccountingBatchId == null && m.Date >= f && m.Date < t);
        var rows = await q.Select(m => new { m.Id, m.CompanyId, m.Date, m.Type, m.Quantity, m.Department, Cat = m.Item!.Category!.Code, Req = _db.StockRequests.Where(r => r.Id == m.StockRequestId).Select(r => r.Number).FirstOrDefault(),
                Kk = _db.Stocktakes.Where(k => k.Id == m.StocktakeId).Select(k => k.Number).FirstOrDefault(), Wh = _db.Warehouses.Where(w => w.Id == m.WarehouseId).Select(w => w.Name).FirstOrDefault() })
            .OrderBy(m => m.Date).ThenBy(m => m.Id).ToListAsync();
        if (rows.Count == 0) return;
        var closed = rows.Where(m => onlyBatch != null || (locks.TryGetValue(m.CompanyId, out var l) && m.Date.Date <= l)).ToList();
        p.MovementsNotClosed = rows.Count - closed.Count;
        if (closed.Count == 0) return;
        var cost = (await StockValuation.LoadAsync(_db)).MovementCost;
        var moves = closed.Select(m => new AccountingRules.StockMove(m.Id, m.Date, m.Type, m.Quantity, cost.GetValueOrDefault(m.Id), m.Department, m.Cat,
            m.Req ?? m.Kk ?? $"XK-{m.Id}", m.Wh ?? "")).ToList();
        var r = AccountingRules.ForStock(moves, s);
        if (!r.Ok) { p.Problems.Add(("Kho", "", r.Problem!)); return; }
        p.Lines.AddRange(r.Lines); p.MovementIds.AddRange(moves.Select(m => m.Id));
    }

    /// <summary>Chốt đợt: ghi đợt xuất và đánh dấu từng chứng từ (không xuất trùng lần sau)</summary>
    public async Task<AccountingBatch> CommitAsync(Preview p, DateTime from, DateTime to, int userId, string? note)
    {
        var b = new AccountingBatch
        {
            Number = await DocNumbers.NextAsync(_db.AccountingBatches.Select(x => x.Number), "KT"), CreatedById = userId, FromDate = from.Date, ToDate = to.Date,
            InvoiceCount = p.InvoiceIds.Count, PaymentCount = p.PaymentIds.Count, CreditNoteCount = p.CreditIds.Count, StockMovementCount = p.MovementIds.Count, LandedCostCount = p.LandedCostIds.Count, LineCount = p.Lines.Count, TotalAmount = p.Total, Note = note
        };
        _db.AccountingBatches.Add(b);
        await _db.SaveChangesAsync();
        foreach (var i in await _db.Invoices.Where(x => p.InvoiceIds.Contains(x.Id)).ToListAsync()) i.AccountingBatchId = b.Id;
        foreach (var x in await _db.Payments.Where(x => p.PaymentIds.Contains(x.Id)).ToListAsync()) x.AccountingBatchId = b.Id;
        foreach (var x in await _db.VendorCreditNotes.Where(x => p.CreditIds.Contains(x.Id)).ToListAsync()) x.AccountingBatchId = b.Id;
        foreach (var x in await _db.StockMovements.Where(x => p.MovementIds.Contains(x.Id)).ToListAsync()) x.AccountingBatchId = b.Id;
        foreach (var x in await _db.LandedCosts.Where(x => p.LandedCostIds.Contains(x.Id)).ToListAsync()) x.AccountingBatchId = b.Id;
        await _db.SaveChangesAsync();
        return b;
    }
}
