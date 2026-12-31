using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Nội dung ghi lịch sử của các bước gói thầu – dùng chung cho nơi ghi và nơi đọc mốc hoàn thành</summary>
public static class TenderLogActions
{
    public const string SubmitPlan = "Trình duyệt kế hoạch & HSMT";
    public const string ProposeResult = "Trình duyệt kết quả";
    public const string ApproveResult = "Giám đốc phê duyệt kết quả lựa chọn nhà thầu – công khai kết quả";
}

/// <summary>Nội dung ghi lịch sử của các bước chào giá cạnh tranh (RFQ)</summary>
public static class RfqLogActions
{
    public const string Publish = "Phát hành RFQ", BafoInvite = "Mời chào giá cuối", BafoOpen = "Mở giá chào cuối";
    /// <summary>Đề xuất kết quả (một NCC / chia nhiều NCC / chuyển phần còn lại)</summary>
    public static readonly string[] Propose = { "Đề xuất NCC trúng", "Đề xuất chia kết quả", "Đề xuất chuyển phần còn lại" };
    /// <summary>Kết quả được duyệt (tự duyệt khi đủ điều kiện / Quản trị / Giám đốc)</summary>
    public static readonly string[] Approve = { "Duyệt kết quả", "Quản trị duyệt kết quả", "Giám đốc duyệt kết quả" };
}

/// <summary>Một bước của quy trình. Bước hệ thống có khóa cố định (mốc hoàn thành lấy từ dữ liệu); bước bổ sung do quản trị thêm, người phụ trách đánh dấu hoàn thành.</summary>
public class StepDef
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Số ngày kể từ khi bước trước hoàn thành (hoặc hạn của bước trước nếu chưa xong)</summary>
    public int Days { get; set; }
    public bool Enabled { get; set; } = true;
    public bool Custom { get; set; }
    /// <summary>Bước bổ sung: đứng sau bước hệ thống này</summary>
    public string? After { get; set; }
}

/// <param name="FixedDue">Hạn do dữ liệu chứng từ quyết định (thời điểm đóng thầu, hạn nộp báo giá, hạn kiến nghị) – không cấu hình số ngày</param>
public record SystemStep(string Key, string Name, int Days, bool Optional = false, bool FixedDue = false);

/// <summary>Một quy trình được theo dõi theo bước: gói thầu, chào giá cạnh tranh</summary>
public sealed class StepProcess
{
    public string Kind { get; init; } = "";
    public string Title { get; init; } = "";
    public DocType DocType { get; init; }
    public string SettingsKey { get; init; } = "";
    /// <summary>Controller của chứng từ (trang chi tiết, trang tổng hợp, cập nhật bước)</summary>
    public string Controller { get; init; } = "";
    public SystemStep[] System { get; init; } = Array.Empty<SystemStep>();
    /// <summary>Bước bổ sung mặc định đứng sau bước này</summary>
    public string DefaultAfter { get; init; } = "";
    public string LastKey => System[^1].Key;

    public const string Prepare = "prepare", Approve = "approve", Bidding = "bidding", Open = "open", Evaluate = "evaluate", Negotiate = "negotiate",
        Appraise = "appraise", Award = "award", Complaint = "complaint", Contract = "contract", Quotes = "quotes", Bafo = "bafo", Order = "order";

    public static readonly StepProcess Tender = new()
    {
        Kind = "tender", Title = "Gói thầu", DocType = DocType.Tender, SettingsKey = "tender.steps", Controller = "Tenders", DefaultAfter = Evaluate,
        System = new SystemStep[]
        {
            new(Prepare, "Lập kế hoạch & HSMT", 7), new(Approve, "Phê duyệt KH & HSMT, phát hành", 3), new(Bidding, "Chuẩn bị HSDT – đóng thầu", 0, FixedDue: true),
            new(Open, "Mở thầu", 0), new(Evaluate, "Đánh giá HSDT", 10), new(Negotiate, "Thương thảo, đàm phán", 5, Optional: true),
            new(Appraise, "Thẩm định kết quả", 5, Optional: true), new(Award, "Phê duyệt kết quả", 3),
            new(Complaint, "Công khai kết quả – hết hạn kiến nghị", 0, Optional: true, FixedDue: true), new(Contract, "Ký hợp đồng", 7)
        }
    };

    public static readonly StepProcess Rfq = new()
    {
        Kind = "rfq", Title = "Chào giá cạnh tranh", DocType = DocType.RFQ, SettingsKey = "rfq.steps", Controller = "Rfqs", DefaultAfter = Evaluate,
        System = new SystemStep[]
        {
            new(Prepare, "Lập & phát hành hồ sơ chào giá", 3), new(Quotes, "Nhận báo giá – hết hạn nộp", 0, FixedDue: true), new(Open, "Mở báo giá", 1),
            new(Bafo, "Chào giá cuối", 5, Optional: true), new(Evaluate, "Đánh giá, đề xuất kết quả", 3), new(Award, "Phê duyệt kết quả", 2), new(Order, "Đặt hàng", 3)
        }
    };

    public static readonly StepProcess[] All = { Tender, Rfq };
    public static StepProcess? Of(string? kind) => All.FirstOrDefault(p => p.Kind == kind);
    public SystemStep? Sys(string key) => System.FirstOrDefault(s => s.Key == key);
    public bool IsOptional(string key) => Sys(key)?.Optional == true;
    public bool FixedDue(string key) => Sys(key)?.FixedDue == true;
}

/// <summary>Cấu hình các bước của một quy trình (lưu trong AppSettings). Rỗng = mặc định.</summary>
public class StepSettings
{
    public List<StepDef> Steps { get; set; } = new();

    /// <summary>Danh sách bước đầy đủ theo thứ tự: bước hệ thống (thiếu thì lấy mặc định), bước bổ sung chèn sau bước hệ thống được chọn</summary>
    public List<StepDef> Ordered(StepProcess p)
    {
        var list = new List<StepDef>();
        foreach (var s in p.System)
        {
            var saved = Steps.FirstOrDefault(x => !x.Custom && x.Key == s.Key);
            var d = new StepDef { Key = s.Key, Name = s.Name, Days = saved?.Days ?? s.Days, Enabled = !s.Optional || (saved?.Enabled ?? true) };
            if (s.FixedDue) d.Days = 0;
            list.Add(d);
            list.AddRange(Steps.Where(x => x.Custom && x.After == s.Key));
        }
        // bước bổ sung trỏ tới bước không còn tồn tại: đặt trước bước cuối
        var orphan = Steps.Where(x => x.Custom && p.Sys(x.After ?? "") == null).ToList();
        if (orphan.Count > 0) list.InsertRange(list.FindIndex(x => x.Key == p.LastKey), orphan);
        return list;
    }

    public static List<string> Validate(StepProcess p, IReadOnlyList<StepDef> steps)
    {
        var e = new List<string>();
        foreach (var s in steps)
        {
            if (s.Days < 0 || s.Days > 365) e.Add(I18n.T("Bước \"{0}\": số ngày từ 0 đến 365.", s.Name));
            if (s.Custom && string.IsNullOrWhiteSpace(s.Name)) e.Add(I18n.T("Nhập tên cho bước bổ sung."));
            if (s.Custom && p.Sys(s.After ?? "") == null) e.Add(I18n.T("Bước \"{0}\": chọn bước đứng trước.", s.Name));
        }
        var dup = steps.GroupBy(s => s.Key).FirstOrDefault(g => g.Count() > 1);
        if (dup != null) e.Add(I18n.T("Trùng mã bước {0}.", dup.Key));
        return e;
    }
}

public enum StepState { Pending, Current, Done, Skipped }

/// <param name="Missed">Bước bổ sung chưa đánh dấu hoàn thành trong khi các bước hệ thống sau nó đã xong</param>
public record StepRow(string Key, string Name, bool Custom, StepState State, DateTime? Planned, DateTime? CompletedAt, bool DoneUndated, int DaysLate, bool PlannedOverridden, string? Note, int Days, bool Missed = false)
{
    public bool Late => DaysLate > 0;
}

/// <summary>Kết quả tính tiến độ một chứng từ</summary>
public class StepResult
{
    public StepProcess Process { get; init; } = StepProcess.Tender;
    public int Id { get; init; }
    public string Number { get; init; } = "";
    public string Title { get; init; } = "";
    public int BuyerId { get; init; }
    public string? Buyer { get; init; }
    public bool Cancelled { get; init; }
    public List<StepRow> Rows { get; } = new();
    public StepRow? Current => Rows.FirstOrDefault(r => r.State == StepState.Current);
    public bool Finished => Rows.All(r => r.State is StepState.Done or StepState.Skipped);
    public bool Overdue => !Cancelled && Current is { Late: true };
    public DateTime? FinalPlanned => Rows.LastOrDefault(r => r.State != StepState.Skipped)?.Planned;
    public int DoneCount => Rows.Count(r => r.State == StepState.Done);
    public int ActiveCount => Rows.Count(r => r.State != StepState.Skipped);
}

/// <summary>Mốc thực tế của một bước hệ thống: hoàn thành lúc (có thể không rõ ngày), đã xong, không áp dụng</summary>
public record StepActual(DateTime? At, bool Done, bool Skip)
{
    public static readonly StepActual No = new(null, false, false);
    public static StepActual DoneAt(DateTime? at) => new(at, true, false);
    public static readonly StepActual Skipped = new(null, false, true);
}

/// <summary>Bộ máy tính tiến độ chung</summary>
public static class ProcessSteps
{
    /// <summary>
    /// Hạn = mốc hoàn thành của bước trước (chưa xong thì hạn của bước trước; đang trễ thì từ hôm nay) + số ngày của bước; bước có hạn cố định lấy theo dữ liệu.
    /// Người phụ trách có thể đặt lại hạn từng bước. Bước hiện tại là bước chưa xong đầu tiên sau bước hệ thống cuối cùng đã xong. Chứng từ đã hủy: không có bước hiện tại.
    /// </summary>
    public static StepResult Compute(StepProcess process, StepResult head, IReadOnlyList<StepDef> ordered, DateTime created, Func<StepDef, StepActual> actual,
        Func<string, DateTime, int, DateTime?> fixedPlanned, IReadOnlyDictionary<string, ProcessStepRecord> recs, DateTime now)
    {
        var res = head;
        var active = ordered.Where(x => x.Enabled).ToList();
        var actuals = active.Select(d => d.Custom ? (recs.TryGetValue(d.Key, out var r) && r.CompletedAt != null ? StepActual.DoneAt(r.CompletedAt) : StepActual.No) : actual(d)).ToList();
        var lastSystemDone = active.Select((d, i) => (d, i)).Where(x => !x.d.Custom && actuals[x.i].Done).Select(x => x.i).DefaultIfEmpty(-1).Max();   // bước "không áp dụng" không đẩy bước hiện tại đi tiếp
        DateTime cursor = created.Date;
        var currentFound = false;
        for (var idx = 0; idx < active.Count; idx++)
        {
            var d = active[idx];
            var (at, done, skip) = actuals[idx];
            recs.TryGetValue(d.Key, out var rec);
            if (skip) { res.Rows.Add(new StepRow(d.Key, d.Name, d.Custom, StepState.Skipped, null, null, false, 0, false, rec?.Note, d.Days)); continue; }
            var planned = (d.Custom ? null : fixedPlanned(d.Key, cursor, d.Days)) ?? cursor.AddDays(d.Days);
            var overridden = rec?.PlannedDate != null && !(process.FixedDue(d.Key) && d.Key != StepProcess.Complaint);
            if (overridden) planned = rec!.PlannedDate!.Value.Date;
            StepState state; int late;
            if (done) { state = StepState.Done; late = at != null ? Math.Max(0, (at.Value.Date - planned).Days) : 0; }
            else if (idx < lastSystemDone) { state = StepState.Pending; late = 0; }
            else if (!currentFound && !res.Cancelled) { state = StepState.Current; currentFound = true; late = Math.Max(0, (now.Date - planned).Days); }
            else { state = StepState.Pending; late = 0; }
            res.Rows.Add(new StepRow(d.Key, d.Name, d.Custom, state, planned, at, done && at == null, late, overridden, rec?.Note, d.Days, !done && idx < lastSystemDone));
            // bước sau tính từ mốc hoàn thành thực tế; chưa xong thì từ hạn (trễ hôm nay thì đẩy theo hôm nay); không lùi
            var next = done ? (at?.Date ?? planned) : (state == StepState.Current && late > 0 ? now.Date : planned);
            cursor = next > cursor ? next : cursor;
        }
        return res;
    }

    public static async Task<Dictionary<int, IReadOnlyDictionary<string, ProcessStepRecord>>> RecordsAsync(EProcDbContext db, DocType type, IReadOnlyCollection<int> ids) =>
        (await db.ProcessStepRecords.AsNoTracking().Where(r => r.DocumentType == type && ids.Contains(r.DocumentId)).ToListAsync())
            .GroupBy(r => r.DocumentId).ToDictionary(g => g.Key, g => (IReadOnlyDictionary<string, ProcessStepRecord>)g.ToDictionary(r => r.StepKey));

    public static readonly IReadOnlyDictionary<string, ProcessStepRecord> NoRecords = new Dictionary<string, ProcessStepRecord>();

    /// <summary>Tiến độ của các chứng từ thuộc quy trình (gói thầu / RFQ) theo truy vấn đã lọc</summary>
    public static async Task<List<StepResult>> ComputeAsync(EProcDbContext db, StepProcess p, StepSettings settings, double complaintDays, IQueryable<int> ids, DateTime now) =>
        p.Kind == StepProcess.Rfq.Kind
            ? await RfqSteps.ComputeAsync(db, settings, db.Rfqs.Where(r => ids.Contains(r.Id)), now)
            : await TenderSteps.ComputeAsync(db, settings, complaintDays, db.Tenders.Where(t => ids.Contains(t.Id)), now);

    /// <summary>
    /// Người phụ trách cập nhật một bước: đặt / bỏ hạn riêng, đánh dấu / bỏ hoàn thành bước bổ sung, ghi chú.
    /// Trả về (lỗi, tên bước, các thay đổi); không có thay đổi thì danh sách rỗng.
    /// </summary>
    public static async Task<(string? Error, string Name, List<string> Changes, string? Note)> UpdateAsync(EProcDbContext db, StepProcess p, StepSettings settings, int docId, DateTime created,
        bool cancelled, string key, DateTime? plannedDate, bool clearPlanned, DateTime? completedOn, bool undo, string? note, int userId)
    {
        var def = settings.Ordered(p).FirstOrDefault(d => d.Key == key && d.Enabled);
        if (def == null) return (I18n.T("Không có bước này trong quy trình."), "", new(), null);
        if (cancelled) return (I18n.T("Chứng từ đã hủy."), def.Name, new(), null);
        var rec = await db.ProcessStepRecords.FirstOrDefaultAsync(r => r.DocumentType == p.DocType && r.DocumentId == docId && r.StepKey == key);
        var isNew = rec == null;
        rec ??= new ProcessStepRecord { DocumentType = p.DocType, DocumentId = docId, StepKey = key };
        var changes = new List<string>();
        if (clearPlanned && rec.PlannedDate != null) { rec.PlannedDate = null; changes.Add(I18n.T("bỏ hạn đặt riêng")); }
        else if (plannedDate.HasValue)
        {
            if (p.FixedDue(key) && key != StepProcess.Complaint) return (I18n.T("Hạn của bước này theo dữ liệu chứng từ (thời điểm đóng thầu / hạn nộp báo giá) – sửa chứng từ / gia hạn để đổi."), def.Name, new(), null);
            if (plannedDate.Value.Date < created.Date) return (I18n.T("Hạn không được trước ngày lập chứng từ."), def.Name, new(), null);
            if (rec.PlannedDate?.Date != plannedDate.Value.Date) { rec.PlannedDate = plannedDate.Value.Date; changes.Add(I18n.T("hạn {0}", plannedDate.Value.ToString("dd/MM/yyyy"))); }
        }
        if (def.Custom)
        {
            if (undo && rec.CompletedAt != null) { rec.CompletedAt = null; changes.Add(I18n.T("bỏ đánh dấu hoàn thành")); }
            else if (completedOn.HasValue)
            {
                if (completedOn.Value.Date > DateTime.Today) return (I18n.T("Ngày hoàn thành không được ở tương lai."), def.Name, new(), null);
                rec.CompletedAt = completedOn.Value.Date; changes.Add(I18n.T("hoàn thành {0}", completedOn.Value.ToString("dd/MM/yyyy")));
            }
        }
        else if (completedOn.HasValue || undo) return (I18n.T("Bước hệ thống tự ghi nhận hoàn thành theo dữ liệu chứng từ."), def.Name, new(), null);
        var n = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(500, note.Trim().Length)];
        if (note != null && n != rec.Note) { rec.Note = n; changes.Add(I18n.T("ghi chú")); }
        if (changes.Count == 0) return (null, def.Name, changes, n);
        rec.UpdatedById = userId; rec.UpdatedAt = DateTime.Now;
        if (isNew) db.ProcessStepRecords.Add(rec);
        return (null, def.Name, changes, n);
    }
}

/// <summary>Dữ liệu một gói thầu để tính mốc hoàn thành từng bước</summary>
public record TenderStepFacts(DateTime? SubmittedAt, DateTime? ProposedAt, DateTime? AwardedAt, DateTime? FirstNegotiationAt, DateTime? AppraisedAt, bool HasAppraisal,
    bool PendingComplaint, DateTime? ContractSignedAt, IReadOnlyDictionary<string, ProcessStepRecord> Records);

public static class TenderSteps
{
    private static int Rank(TenderStatus s) => s == TenderStatus.Cancelled ? 0 : (int)s;

    public static StepResult Compute(Tender t, StepSettings settings, TenderStepFacts f, double complaintDays, DateTime now)
    {
        var p = StepProcess.Tender;
        var cancelled = t.Status == TenderStatus.Cancelled;
        bool Reached(TenderStatus min) => cancelled || Rank(t.Status) >= (int)min;
        var defs = settings.Ordered(p);
        var negotiateOn = defs.Any(d => d.Key == StepProcess.Negotiate && d.Enabled);
        StepActual Actual(StepDef d)
        {
            switch (d.Key)
            {
                case StepProcess.Prepare: return Reached(TenderStatus.PendingPlanApproval) && (f.SubmittedAt != null || !cancelled) ? StepActual.DoneAt(f.SubmittedAt) : StepActual.No;
                case StepProcess.Approve: return t.PublishedAt != null && Reached(TenderStatus.Published) ? StepActual.DoneAt(t.PublishedAt) : StepActual.No;
                case StepProcess.Bidding: return t.PublishedAt != null && (Rank(t.Status) >= (int)TenderStatus.Opened || now >= t.ClosingAt) ? StepActual.DoneAt(t.ClosingAt) : StepActual.No;
                case StepProcess.Open: return t.OpenedAt != null ? StepActual.DoneAt(t.OpenedAt) : StepActual.No;
                case StepProcess.Evaluate:
                    if (negotiateOn && f.FirstNegotiationAt != null) return StepActual.DoneAt(f.FirstNegotiationAt);
                    return Reached(TenderStatus.PendingResultApproval) && (f.ProposedAt != null || !cancelled) ? StepActual.DoneAt(f.ProposedAt) : StepActual.No;
                case StepProcess.Negotiate: return Reached(TenderStatus.PendingResultApproval) && (f.ProposedAt != null || !cancelled) ? StepActual.DoneAt(f.ProposedAt) : StepActual.No;
                case StepProcess.Appraise:
                    if (f.AppraisedAt != null) return StepActual.DoneAt(f.AppraisedAt);
                    return !f.HasAppraisal && Rank(t.Status) >= (int)TenderStatus.Awarded ? StepActual.Skipped : StepActual.No;
                case StepProcess.Award: return Reached(TenderStatus.Awarded) && (f.AwardedAt != null || !cancelled) ? StepActual.DoneAt(f.AwardedAt) : StepActual.No;
                case StepProcess.Complaint:
                    if (Rank(t.Status) >= (int)TenderStatus.Contracted) return StepActual.DoneAt(t.ComplaintDeadline ?? f.ContractSignedAt);
                    return t.ComplaintDeadline != null && Rank(t.Status) >= (int)TenderStatus.Awarded && now > t.ComplaintDeadline && !f.PendingComplaint ? StepActual.DoneAt(t.ComplaintDeadline) : StepActual.No;
                case StepProcess.Contract: return f.ContractSignedAt != null || Rank(t.Status) >= (int)TenderStatus.Contracted ? StepActual.DoneAt(f.ContractSignedAt) : StepActual.No;
            }
            return StepActual.No;
        }
        DateTime? Fixed(string key, DateTime cursor, int days) => key switch
        {
            StepProcess.Bidding => t.ClosingAt.Date,
            StepProcess.Open => t.ClosingAt.Date.AddDays(days),
            StepProcess.Complaint => (t.ComplaintDeadline ?? cursor.AddDays(complaintDays)).Date,
            _ => null
        };
        var head = new StepResult { Process = p, Id = t.Id, Number = t.Number, Title = t.Title, BuyerId = t.BuyerId, Buyer = t.Buyer?.FullName, Cancelled = cancelled };
        return ProcessSteps.Compute(p, head, defs, t.CreatedAt, Actual, Fixed, f.Records, now);
    }

    public static async Task<List<StepResult>> ComputeAsync(EProcDbContext db, StepSettings settings, double complaintDays, IQueryable<Tender> tenders, DateTime now)
    {
        var list = await tenders.AsNoTracking().Include(t => t.Buyer).ToListAsync();
        if (list.Count == 0) return new();
        var ids = list.Select(t => t.Id).ToList();
        var logs = await db.ApprovalHistories.AsNoTracking().Where(h => h.DocumentType == DocType.Tender && ids.Contains(h.DocumentId)
                && (h.Action == TenderLogActions.SubmitPlan || h.Action.StartsWith(TenderLogActions.ProposeResult) || h.Action == TenderLogActions.ApproveResult))
            .Select(h => new { h.DocumentId, h.Action, h.CreatedAt }).ToListAsync();
        DateTime? Last(int id, Func<string, bool> match) => logs.Where(l => l.DocumentId == id && match(l.Action)).Select(l => (DateTime?)l.CreatedAt).Max();
        var negs = (await db.TenderNegotiations.AsNoTracking().Where(n => ids.Contains(n.TenderId) && !n.IsVoid).Select(n => new { n.TenderId, n.CreatedAt }).ToListAsync())
            .GroupBy(n => n.TenderId).ToDictionary(g => g.Key, g => g.Min(x => x.CreatedAt));
        var apps = (await db.TenderAppraisals.AsNoTracking().Where(a => ids.Contains(a.TenderId) && !a.IsVoid).Select(a => new { a.TenderId, a.CompletedAt }).ToListAsync())
            .GroupBy(a => a.TenderId).ToDictionary(g => g.Key, g => g.Max(x => x.CompletedAt));
        var pending = (await db.TenderComplaints.AsNoTracking().Where(c => ids.Contains(c.TenderId) && c.ResolvedAt == null).Select(c => c.TenderId).ToListAsync()).ToHashSet();
        var signed = (await db.Contracts.AsNoTracking().Where(c => c.TenderId != null && ids.Contains(c.TenderId.Value)).Select(c => new { TenderId = c.TenderId!.Value, c.SignedDate }).ToListAsync())
            .GroupBy(c => c.TenderId).ToDictionary(g => g.Key, g => g.Min(x => x.SignedDate));
        var recs = await ProcessSteps.RecordsAsync(db, DocType.Tender, ids);
        return list.Select(t => Compute(t, settings, new TenderStepFacts(
                Last(t.Id, a => a == TenderLogActions.SubmitPlan), Last(t.Id, a => a.StartsWith(TenderLogActions.ProposeResult)), Last(t.Id, a => a == TenderLogActions.ApproveResult),
                negs.TryGetValue(t.Id, out var n) ? n : null, apps.TryGetValue(t.Id, out var ap) ? ap : null, apps.ContainsKey(t.Id), pending.Contains(t.Id),
                signed.TryGetValue(t.Id, out var sg) ? sg : null, recs.TryGetValue(t.Id, out var rc) ? rc : ProcessSteps.NoRecords), complaintDays, now)).ToList();
    }
}

/// <summary>Dữ liệu một hồ sơ chào giá để tính mốc hoàn thành từng bước</summary>
public record RfqStepFacts(DateTime? PublishedAt, bool BafoInvited, DateTime? BafoOpenedAt, DateTime? ProposedAt, DateTime? AwardedAt, DateTime? OrderedAt,
    IReadOnlyDictionary<string, ProcessStepRecord> Records);

public static class RfqSteps
{
    /// <summary>Thứ tự trạng thái RFQ (giá trị enum không theo thứ tự quy trình)</summary>
    public static int Rank(RfqStatus s) => s switch
    {
        RfqStatus.Draft => 1, RfqStatus.Open => 2, RfqStatus.Opened => 3, RfqStatus.PendingApproval => 4, RfqStatus.Awarded => 5, _ => 0
    };

    public static StepResult Compute(Rfq r, StepSettings settings, RfqStepFacts f, DateTime now)
    {
        var p = StepProcess.Rfq;
        var cancelled = r.Status == RfqStatus.Cancelled;
        bool Reached(RfqStatus min) => cancelled || Rank(r.Status) >= Rank(min);
        StepActual Actual(StepDef d)
        {
            switch (d.Key)
            {
                case StepProcess.Prepare: return Reached(RfqStatus.Open) && (f.PublishedAt != null || !cancelled) ? StepActual.DoneAt(f.PublishedAt ?? r.IssueDate) : StepActual.No;
                case StepProcess.Quotes:
                    var published = f.PublishedAt != null || Rank(r.Status) >= Rank(RfqStatus.Open);
                    return published && (Rank(r.Status) >= Rank(RfqStatus.Opened) || now >= r.Deadline) ? StepActual.DoneAt(r.Deadline) : StepActual.No;
                case StepProcess.Open: return r.OpenedAt != null ? StepActual.DoneAt(r.OpenedAt) : StepActual.No;
                case StepProcess.Bafo:
                    if (!f.BafoInvited) return StepActual.Skipped;
                    return f.BafoOpenedAt != null ? StepActual.DoneAt(f.BafoOpenedAt) : StepActual.No;
                case StepProcess.Evaluate: return Reached(RfqStatus.PendingApproval) && (f.ProposedAt != null || !cancelled) ? StepActual.DoneAt(f.ProposedAt) : StepActual.No;
                case StepProcess.Award: return Reached(RfqStatus.Awarded) && (f.AwardedAt != null || !cancelled) ? StepActual.DoneAt(f.AwardedAt) : StepActual.No;
                case StepProcess.Order: return f.OrderedAt != null ? StepActual.DoneAt(f.OrderedAt) : StepActual.No;
            }
            return StepActual.No;
        }
        DateTime? Fixed(string key, DateTime cursor, int days) => key switch
        {
            StepProcess.Quotes => r.Deadline.Date,
            StepProcess.Open => r.Deadline.Date.AddDays(days),
            _ => null
        };
        var head = new StepResult { Process = p, Id = r.Id, Number = r.Number, Title = r.Title, BuyerId = r.BuyerId, Buyer = r.Buyer?.FullName, Cancelled = cancelled };
        return ProcessSteps.Compute(p, head, settings.Ordered(p), r.CreatedAt, Actual, Fixed, f.Records, now);
    }

    public static async Task<List<StepResult>> ComputeAsync(EProcDbContext db, StepSettings settings, IQueryable<Rfq> rfqs, DateTime now)
    {
        var list = await rfqs.AsNoTracking().Include(r => r.Buyer).ToListAsync();
        if (list.Count == 0) return new();
        var ids = list.Select(r => r.Id).ToList();
        var logs = await db.ApprovalHistories.AsNoTracking().Where(h => h.DocumentType == DocType.RFQ && ids.Contains(h.DocumentId)
                && (h.Action == RfqLogActions.Publish || h.Action == RfqLogActions.BafoInvite || h.Action == RfqLogActions.BafoOpen
                    || h.Action.StartsWith("Đề xuất") || h.Action.StartsWith("Duyệt kết quả") || h.Action.StartsWith("Quản trị duyệt kết quả") || h.Action.StartsWith("Giám đốc duyệt kết quả")))
            .Select(h => new { h.DocumentId, h.Action, h.CreatedAt }).ToListAsync();
        var orders = (await db.PurchaseOrders.AsNoTracking().Where(o => o.RfqId != null && ids.Contains(o.RfqId.Value) && o.Status != PoStatus.Cancelled).Select(o => new { RfqId = o.RfqId!.Value, o.CreatedAt }).ToListAsync())
            .GroupBy(o => o.RfqId).ToDictionary(g => g.Key, g => g.Min(x => x.CreatedAt));
        var recs = await ProcessSteps.RecordsAsync(db, DocType.RFQ, ids);
        return list.Select(r =>
        {
            var mine = logs.Where(l => l.DocumentId == r.Id).ToList();
            DateTime? First(Func<string, bool> m) => mine.Where(l => m(l.Action)).Select(l => (DateTime?)l.CreatedAt).Min();
            DateTime? Last(Func<string, bool> m, DateTime? until = null) => mine.Where(l => m(l.Action) && (until == null || l.CreatedAt <= until)).Select(l => (DateTime?)l.CreatedAt).Max();
            var awarded = Last(a => RfqLogActions.Approve.Any(a.StartsWith));
            return Compute(r, settings, new RfqStepFacts(First(a => a == RfqLogActions.Publish), mine.Any(l => l.Action == RfqLogActions.BafoInvite), Last(a => a == RfqLogActions.BafoOpen),
                Last(a => RfqLogActions.Propose.Any(a.StartsWith), awarded), awarded, orders.TryGetValue(r.Id, out var o) ? o : null,
                recs.TryGetValue(r.Id, out var rc) ? rc : ProcessSteps.NoRecords), now);
        }).ToList();
    }
}
