using System.Text.RegularExpressions;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public record SlaEvent(DocType Type, int DocId, string Action, DateTime At);
public record SlaStep(DocType Type, string From, string To, int Count, double AvgHours, double MedianHours, double P90Hours, double MaxHours);
public record SlaWaiting(DocType Type, int DocId, string Label, string Step, DateTime Since, double Hours, bool Over);

/// <summary>Phân tích thời gian xử lý các bước duyệt từ nhật ký phê duyệt và danh sách chứng từ đang chờ quá SLA</summary>
public static partial class SlaRules
{
    [GeneratedRegex(@"\S*\d\S*")] private static partial Regex NumberTokens();

    /// <summary>Tên bước: bỏ số chứng từ / số tiền / ngày trong chuỗi thao tác để gộp các thao tác cùng loại</summary>
    public static string Step(string action)
    {
        var s = NumberTokens().Replace(action ?? "", " ").Replace("–", " ").Replace("-", " ");
        s = string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return s.Length == 0 ? "(thao tác)" : s.Length > 60 ? s[..60] : s;
    }

    public static double Percentile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0) return 0;
        var idx = (int)Math.Ceiling(p * sorted.Count) - 1;
        return sorted[Math.Clamp(idx, 0, sorted.Count - 1)];
    }

    /// <summary>Thời gian giữa hai thao tác liên tiếp trên cùng chứng từ, gộp theo (loại chứng từ, bước trước → bước sau); sắp theo thời gian chờ trung bình giảm dần</summary>
    public static List<SlaStep> Steps(IEnumerable<SlaEvent> events, int minCount = 1)
    {
        var d = new Dictionary<(DocType, string, string), List<double>>();
        foreach (var g in events.GroupBy(e => (e.Type, e.DocId)))
        {
            var o = g.OrderBy(e => e.At).ToList();
            for (var i = 1; i < o.Count; i++)
            {
                var key = (g.Key.Type, Step(o[i - 1].Action), Step(o[i].Action));
                if (!d.TryGetValue(key, out var l)) d[key] = l = new();
                l.Add(Math.Max(0, (o[i].At - o[i - 1].At).TotalHours));
            }
        }
        return d.Where(x => x.Value.Count >= minCount).Select(x =>
        {
            var s = x.Value.OrderBy(v => v).ToList();
            return new SlaStep(x.Key.Item1, x.Key.Item2, x.Key.Item3, s.Count, Math.Round(s.Average(), 1), Math.Round(Percentile(s, 0.5), 1), Math.Round(Percentile(s, 0.9), 1), Math.Round(s[^1], 1));
        }).OrderByDescending(s => s.AvgHours).ToList();
    }

    public static List<SlaWaiting> Waiting(IEnumerable<(DocType Type, int Id, string Label, string Step, DateTime Since)> items, DateTime now, int slaHours) =>
        items.Select(i => new SlaWaiting(i.Type, i.Id, i.Label, i.Step, i.Since, Math.Round(Math.Max(0, (now - i.Since).TotalHours), 1), (now - i.Since).TotalHours > slaHours))
            .OrderByDescending(w => w.Hours).ToList();
}

public class SlaService
{
    private readonly EProcDbContext _db;
    public SlaService(EProcDbContext db) => _db = db;

    /// <summary>Chứng từ đang chờ thao tác của người duyệt / xử lý; thời điểm bắt đầu chờ = thao tác gần nhất (hoặc ngày lập)</summary>
    public async Task<List<SlaWaiting>> WaitingAsync(int slaHours)
    {
        var items = new List<(DocType, int, string, string, DateTime)>();
        var pr = await _db.PurchaseRequests.AsNoTracking().Where(p => p.Status == PrStatus.Submitted || p.Status == PrStatus.PendingDirector).Select(p => new { p.Id, p.Number, p.Status, At = p.SubmittedAt ?? p.CreatedAt }).ToListAsync();
        items.AddRange(pr.Select(p => (DocType.PR, p.Id, p.Number, p.Status == PrStatus.Submitted ? "Chờ trưởng bộ phận duyệt" : "Chờ Giám đốc duyệt", p.At)));
        // luồng cấu hình: tính giờ chờ từ lúc tới lượt từng bước
        var ft = await _db.ApprovalTasks.AsNoTracking().Where(t => t.Status == ApprovalTaskStatus.Pending).Select(t => new { t.DocumentType, t.DocumentId, t.Name, At = t.ActivatedAt ?? DateTime.Now }).ToListAsync();
        var prIds = ft.Where(t => t.DocumentType == DocType.PR).Select(t => t.DocumentId).Distinct().ToList(); var poIds = ft.Where(t => t.DocumentType == DocType.PO).Select(t => t.DocumentId).Distinct().ToList();
        var nums = (await _db.PurchaseRequests.AsNoTracking().Where(p => prIds.Contains(p.Id)).Select(p => new { p.Id, p.Number }).ToListAsync()).ToDictionary(p => (DocType.PR, p.Id), p => p.Number);
        foreach (var p in await _db.PurchaseOrders.AsNoTracking().Where(p => poIds.Contains(p.Id)).Select(p => new { p.Id, p.Number }).ToListAsync()) nums[(DocType.PO, p.Id)] = p.Number;
        items.AddRange(ft.Where(t => nums.ContainsKey((t.DocumentType, t.DocumentId))).Select(t => (t.DocumentType, t.DocumentId, nums[(t.DocumentType, t.DocumentId)], "Chờ duyệt: " + t.Name, t.At)));
        var po = await _db.PurchaseOrders.AsNoTracking().Where(p => p.Status == PoStatus.PendingApproval && !poIds.Contains(p.Id)).Select(p => new { p.Id, p.Number, At = p.CreatedAt }).ToListAsync();
        items.AddRange(po.Select(p => (DocType.PO, p.Id, p.Number, "Chờ Giám đốc duyệt PO", p.At)));
        var pc = await _db.PurchaseOrderChanges.AsNoTracking().Where(c => c.Status == PoChangeStatus.Pending).Select(c => new { Id = c.PurchaseOrderId, c.PurchaseOrder!.Number, At = c.RequestedAt }).ToListAsync();
        items.AddRange(pc.Select(p => (DocType.PO, p.Id, p.Number, "Chờ Giám đốc duyệt điều chỉnh PO", p.At)));
        var pay = await _db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Requested).Select(p => new { p.Id, p.Number, At = p.RequestedAt }).ToListAsync();
        items.AddRange(pay.Select(p => (DocType.Payment, p.Id, p.Number, "Chờ duyệt thanh toán", p.At)));
        var pa = await _db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Approved).Select(p => new { p.Id, p.Number, At = p.ApprovedAt ?? p.RequestedAt }).ToListAsync();
        items.AddRange(pa.Select(p => (DocType.Payment, p.Id, p.Number, "Chờ kế toán chi", p.At)));
        var bt = await _db.BudgetTransfers.AsNoTracking().Where(t => t.Status == BudgetTransferStatus.Requested).Select(t => new { t.Id, t.Number, t.CreatedAt }).ToListAsync();
        items.AddRange(bt.Select(t => (DocType.BudgetTransfer, t.Id, t.Number, "Chờ duyệt chuyển ngân sách", t.CreatedAt)));
        var cn = await _db.VendorCreditNotes.AsNoTracking().Where(c => c.Status == CreditNoteStatus.Received).Select(c => new { c.Id, c.Number, c.CreatedAt }).ToListAsync();
        items.AddRange(cn.Select(c => (DocType.CreditNote, c.Id, c.Number, "Chờ xác nhận hóa đơn ghi có", c.CreatedAt)));
        var se = await _db.ServiceEntries.AsNoTracking().Where(s => s.Status == ServiceEntryStatus.Draft).Select(s => new { s.Id, s.Number, s.CreatedAt }).ToListAsync();
        items.AddRange(se.Select(s => (DocType.ServiceEntry, s.Id, s.Number, "Chờ nghiệm thu dịch vụ", s.CreatedAt)));
        return SlaRules.Waiting(items, DateTime.Now, slaHours);
    }

    public async Task<List<SlaStep>> StepsAsync(int days)
    {
        var since = DateTime.Today.AddDays(-Math.Clamp(days, 7, 730));
        var ev = await _db.ApprovalHistories.AsNoTracking().Where(h => h.CreatedAt >= since).Select(h => new SlaEvent(h.DocumentType, h.DocumentId, h.Action, h.CreatedAt)).ToListAsync();
        return SlaRules.Steps(ev, 2);
    }
}
