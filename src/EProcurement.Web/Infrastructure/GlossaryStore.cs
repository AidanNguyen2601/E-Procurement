using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
namespace EProcurement.Web.Infrastructure;

/// <summary>Chỉnh sửa của quản trị cho một thuật ngữ: trùng mã với thuật ngữ có sẵn = sửa / ẩn; mã mới = thuật ngữ tự thêm</summary>
public class GlossaryTermEdit
{
    public string Abbr { get; set; } = "";
    public string Group { get; set; } = "";
    public string Full { get; set; } = "";
    public string English { get; set; } = "";
    public string Meaning { get; set; } = "";
    /// <summary>Mỗi dòng một bước</summary>
    public string Steps { get; set; } = "";
    public string? Url { get; set; }
    public string? UrlLabel { get; set; }
    public bool Hidden { get; set; }
}

/// <summary>Chỉnh sửa một quy trình: trùng khóa với quy trình có sẵn = sửa / ẩn; khóa mới = quy trình tự thêm</summary>
public class GlossaryProcessEdit
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string When { get; set; } = "";
    /// <summary>Mỗi dòng một bước, dạng "Nội dung | MÃ THUẬT NGỮ" (mã tùy chọn)</summary>
    public string Steps { get; set; } = "";
    public string? Note { get; set; }
    public bool Hidden { get; set; }
}

public class GlossarySettings
{
    public List<GlossaryTermEdit> Terms { get; set; } = new();
    public List<GlossaryProcessEdit> Processes { get; set; } = new();
}

public enum GlossaryOrigin { BuiltIn, Edited, Custom, Hidden }

public record GlossaryView(IReadOnlyList<GlossaryTerm> Terms, IReadOnlyList<string> Groups, IReadOnlyList<GlossaryProcess> Processes);

/// <summary>Trộn nội dung có sẵn với chỉnh sửa của quản trị và kiểm tra dữ liệu nhập (hàm thuần để kiểm thử)</summary>
public static class GlossaryMerge
{
    public const int MaxSteps = 15;

    public static string[] Lines(string? s) => (s ?? "").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => x.Length > 0).ToArray();
    public static string Join(IEnumerable<string> lines) => string.Join("\n", lines);

    public static GlossaryTermEdit ToEdit(GlossaryTerm t) => new() { Abbr = t.Abbr, Group = t.Group, Full = t.Full, English = t.English, Meaning = t.Meaning, Steps = Join(t.Steps), Url = t.Url, UrlLabel = t.UrlLabel };

    private static bool SameContent(GlossaryTermEdit a, GlossaryTermEdit b) =>
        a.Group == b.Group && a.Full == b.Full && a.English == b.English && a.Meaning == b.Meaning && Lines(a.Steps).SequenceEqual(Lines(b.Steps)) && (a.Url ?? "") == (b.Url ?? "") && (a.UrlLabel ?? "") == (b.UrlLabel ?? "");

    /// <summary>Thuật ngữ đang hiển thị = có sẵn (đã sửa, bỏ ẩn) + tự thêm</summary>
    public static GlossaryView Build(GlossarySettings s)
    {
        var terms = new List<GlossaryTerm>();
        var edits = s.Terms.ToDictionary(e => e.Abbr, StringComparer.OrdinalIgnoreCase);
        foreach (var t in Glossary.Terms)
        {
            if (edits.TryGetValue(t.Abbr, out var e)) { if (e.Hidden) continue; terms.Add(FromEdit(e, t.Abbr)); }
            else terms.Add(t);
        }
        var builtIn = Glossary.Terms.Select(t => t.Abbr).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var e in s.Terms.Where(e => !builtIn.Contains(e.Abbr) && !e.Hidden)) terms.Add(FromEdit(e, e.Abbr));
        var groups = Glossary.Groups.Where(g => terms.Any(t => t.Group == g)).Concat(terms.Select(t => t.Group).Where(g => !Glossary.Groups.Contains(g)).Distinct()).ToList();

        var procs = new List<GlossaryProcess>();
        var pe = s.Processes.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var p in Glossary.Processes)
        {
            if (pe.TryGetValue(p.Key, out var e)) { if (!e.Hidden) procs.Add(ProcFromEdit(e, terms)); }
            else procs.Add(p);
        }
        var builtProc = Glossary.Processes.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var e in s.Processes.Where(e => !builtProc.Contains(e.Key) && !e.Hidden)) procs.Add(ProcFromEdit(e, terms));
        return new GlossaryView(terms, groups, procs);
    }

    private static GlossaryTerm FromEdit(GlossaryTermEdit e, string abbr) =>
        new(abbr, e.Group, e.Full, e.English, e.Meaning, Lines(e.Steps), SafeUrl(e.Url), string.IsNullOrWhiteSpace(e.UrlLabel) ? null : e.UrlLabel.Trim());

    public static GlossaryProcess ProcFromEdit(GlossaryProcessEdit e, IReadOnlyList<GlossaryTerm> terms)
    {
        var known = terms.Select(t => t.Abbr).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var steps = Lines(e.Steps).Select(l =>
        {
            var i = l.LastIndexOf('|');
            var text = i < 0 ? l : l[..i].Trim(); var term = i < 0 ? null : l[(i + 1)..].Trim();
            var canon = term == null ? null : terms.FirstOrDefault(t => string.Equals(t.Abbr, term, StringComparison.OrdinalIgnoreCase))?.Abbr;
            return (text, canon);
        }).Where(x => x.text.Length > 0).ToArray();
        return new GlossaryProcess(e.Key, e.Title, e.When, steps, string.IsNullOrWhiteSpace(e.Note) ? null : e.Note);
    }

    /// <summary>Chỉ nhận đường dẫn nội bộ ("/Controller…"), chặn //host, javascript:, http…</summary>
    public static string? SafeUrl(string? u) => !string.IsNullOrWhiteSpace(u) && u.Trim() is var t && t.StartsWith('/') && !t.StartsWith("//") && !t.Contains('\\') && !t.Contains(' ') ? t : null;

    public static List<string> ValidateTerm(GlossaryTermEdit e, bool isNew, IEnumerable<string> existingAbbrs)
    {
        var errs = new List<string>();
        e.Abbr = (e.Abbr ?? "").Trim(); e.Full = (e.Full ?? "").Trim(); e.English = (e.English ?? "").Trim(); e.Meaning = (e.Meaning ?? "").Trim(); e.Group = (e.Group ?? "").Trim();
        e.Url = string.IsNullOrWhiteSpace(e.Url) ? null : e.Url.Trim(); e.UrlLabel = string.IsNullOrWhiteSpace(e.UrlLabel) ? null : e.UrlLabel.Trim();
        if (e.Abbr.Length is 0 or > 40) errs.Add("Từ viết tắt bắt buộc, tối đa 40 ký tự.");
        else if (GlossaryTerm.Slug(e.Abbr).Length == 0) errs.Add("Từ viết tắt phải có ít nhất một chữ hoặc số.");
        else if (isNew && existingAbbrs.Any(a => string.Equals(a, e.Abbr, StringComparison.OrdinalIgnoreCase) || GlossaryTerm.Slug(a) == GlossaryTerm.Slug(e.Abbr))) errs.Add("Từ viết tắt này đã có.");
        if (e.Full.Length is 0 or > 150) errs.Add("Nghĩa đầy đủ bắt buộc, tối đa 150 ký tự.");
        if (e.English.Length > 150) errs.Add("Tên tiếng Anh tối đa 150 ký tự.");
        if (e.Group.Length is 0 or > 60) errs.Add("Nhóm bắt buộc, tối đa 60 ký tự.");
        if (e.Meaning.Length is 0 or > 800) errs.Add("Ý nghĩa bắt buộc, tối đa 800 ký tự.");
        var steps = Lines(e.Steps);
        if (steps.Length == 0) errs.Add("Nhập ít nhất một bước sử dụng (mỗi dòng một bước).");
        if (steps.Length > MaxSteps) errs.Add($"Tối đa {MaxSteps} bước.");
        if (steps.Any(s => s.Length > 400)) errs.Add("Mỗi bước tối đa 400 ký tự.");
        e.Steps = Join(steps);
        if (e.Url != null && SafeUrl(e.Url) == null) errs.Add("Liên kết phải là đường dẫn nội bộ bắt đầu bằng / (ví dụ /PurchaseOrders), không chứa khoảng trắng.");
        if (e.UrlLabel?.Length > 80) errs.Add("Nhãn nút tối đa 80 ký tự.");
        return errs;
    }

    public static List<string> ValidateProcess(GlossaryProcessEdit e, bool isNew, IEnumerable<string> existingKeys, IReadOnlyList<GlossaryTerm> terms)
    {
        var errs = new List<string>();
        e.Title = (e.Title ?? "").Trim(); e.When = (e.When ?? "").Trim(); e.Note = string.IsNullOrWhiteSpace(e.Note) ? null : e.Note.Trim();
        if (e.Title.Length is 0 or > 150) errs.Add("Tên quy trình bắt buộc, tối đa 150 ký tự.");
        if (e.When.Length > 300) errs.Add("Mô tả «khi nào dùng» tối đa 300 ký tự.");
        if (e.Note?.Length > 300) errs.Add("Ghi chú tối đa 300 ký tự.");
        if (isNew)
        {
            var key = GlossaryTerm.Slug(e.Title);
            if (key.Length == 0) errs.Add("Tên quy trình phải có chữ hoặc số.");
            else { var k = key; var n = 2; var all = existingKeys.ToHashSet(StringComparer.OrdinalIgnoreCase); while (all.Contains(k)) k = key + "-" + n++; e.Key = k; }
        }
        var lines = Lines(e.Steps);
        if (lines.Length == 0) errs.Add("Nhập ít nhất một bước (mỗi dòng một bước).");
        if (lines.Length > MaxSteps) errs.Add($"Tối đa {MaxSteps} bước.");
        var known = terms.Select(t => t.Abbr).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var l in lines)
        {
            var i = l.LastIndexOf('|');
            if (i >= 0 && l[(i + 1)..].Trim() is { Length: > 0 } code && !known.Contains(code)) errs.Add($"Bước «{(l.Length > 40 ? l[..40] + "…" : l)}»: mã thuật ngữ «{code}» không có trong danh sách.");
            if ((i < 0 ? l : l[..i]).Trim().Length is 0 or > 300) errs.Add("Nội dung mỗi bước bắt buộc, tối đa 300 ký tự.");
        }
        e.Steps = Join(lines);
        return errs;
    }

    /// <summary>Gỡ các chỉnh sửa vô nghĩa: bản sửa giống hệt bản có sẵn và không ẩn</summary>
    public static void Normalize(GlossarySettings s)
    {
        var byAbbr = Glossary.Terms.ToDictionary(t => t.Abbr, StringComparer.OrdinalIgnoreCase);
        s.Terms.RemoveAll(e => byAbbr.TryGetValue(e.Abbr, out var t) && !e.Hidden && SameContent(e, ToEdit(t)));
        var byKey = Glossary.Processes.ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);
        s.Processes.RemoveAll(e => byKey.TryGetValue(e.Key, out var p) && !e.Hidden && ProcSame(e, p));
    }

    public static GlossaryProcessEdit ProcToEdit(GlossaryProcess p) => new() { Key = p.Key, Title = p.Title, When = p.When, Note = p.Note, Steps = Join(p.Steps.Select(s => s.Term == null ? s.Step : s.Step + " | " + s.Term)) };
    private static bool ProcSame(GlossaryProcessEdit e, GlossaryProcess p) { var o = ProcToEdit(p); return e.Title == o.Title && e.When == o.When && (e.Note ?? "") == (o.Note ?? "") && Lines(e.Steps).SequenceEqual(Lines(o.Steps)); }
}


/// <summary>Một thay đổi chi tiết của một trường (cho màn hình lịch sử)</summary>
public record GlossaryFieldChange(string Label, string? Old, string? New);

/// <summary>Bản nháp một dòng lịch sử, sinh ra bằng cách so sánh trạng thái trước và sau của từng thuật ngữ / quy trình</summary>
public record GlossaryChangeDraft(GlossaryKind Kind, string Key, string Label, GlossaryAction Action, string Summary, string? OldJson, string? NewJson);

/// <summary>So sánh trạng thái trước / sau để lập lịch sử; mọi hàm thuần để kiểm thử</summary>
public static class GlossaryHistory
{
    private static readonly System.Text.Json.JsonSerializerOptions Opt = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static string ToJson(object o) => System.Text.Json.JsonSerializer.Serialize(o, o.GetType(), Opt);

    private static GlossaryTermEdit NormT(GlossaryTermEdit e) => new()
    {
        Abbr = e.Abbr, Group = e.Group, Full = e.Full, English = e.English ?? "", Meaning = e.Meaning, Steps = GlossaryMerge.Join(GlossaryMerge.Lines(e.Steps)),
        Url = string.IsNullOrWhiteSpace(e.Url) ? null : e.Url, UrlLabel = string.IsNullOrWhiteSpace(e.UrlLabel) ? null : e.UrlLabel, Hidden = e.Hidden
    };
    private static GlossaryProcessEdit NormP(GlossaryProcessEdit e) => new()
    { Key = e.Key, Title = e.Title, When = e.When ?? "", Steps = GlossaryMerge.Join(GlossaryMerge.Lines(e.Steps)), Note = string.IsNullOrWhiteSpace(e.Note) ? null : e.Note, Hidden = e.Hidden };

    /// <summary>Trạng thái hiện hành của một thuật ngữ: bản sửa nếu có, không thì bản có sẵn; null nếu không tồn tại</summary>
    public static GlossaryTermEdit? EffectiveTerm(GlossarySettings s, string abbr)
    {
        var e = s.Terms.FirstOrDefault(x => string.Equals(x.Abbr, abbr, StringComparison.OrdinalIgnoreCase));
        if (e != null) return NormT(e);
        var b = Glossary.Terms.FirstOrDefault(t => string.Equals(t.Abbr, abbr, StringComparison.OrdinalIgnoreCase));
        return b == null ? null : NormT(GlossaryMerge.ToEdit(b));
    }

    public static GlossaryProcessEdit? EffectiveProcess(GlossarySettings s, string key)
    {
        var e = s.Processes.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        if (e != null) return NormP(e);
        var b = Glossary.Processes.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
        return b == null ? null : NormP(GlossaryMerge.ProcToEdit(b));
    }

    private static readonly (string Label, Func<GlossaryTermEdit, string?> Get)[] TermFields =
    {
        ("Nghĩa đầy đủ", e => e.Full), ("Tên tiếng Anh", e => e.English), ("Nhóm", e => e.Group), ("Ý nghĩa", e => e.Meaning), ("Các bước sử dụng", e => e.Steps), ("Liên kết", e => e.Url), ("Nhãn nút", e => e.UrlLabel)
    };
    private static readonly (string Label, Func<GlossaryProcessEdit, string?> Get)[] ProcFields =
    {
        ("Tên quy trình", e => e.Title), ("Khi nào dùng", e => e.When), ("Các bước", e => e.Steps), ("Ghi chú", e => e.Note)
    };

    public static List<GlossaryFieldChange> Fields(GlossaryKind kind, string? oldJson, string? newJson)
    {
        var res = new List<GlossaryFieldChange>();
        if (kind == GlossaryKind.Term)
        {
            var o = Parse<GlossaryTermEdit>(oldJson); var n = Parse<GlossaryTermEdit>(newJson);
            foreach (var (label, get) in TermFields) { var a = o == null ? null : get(o); var b = n == null ? null : get(n); if ((a ?? "") != (b ?? "")) res.Add(new(label, a, b)); }
            if (o != null && n != null && o.Hidden != n.Hidden) res.Add(new("Hiển thị", o.Hidden ? "Ẩn" : "Hiện", n.Hidden ? "Ẩn" : "Hiện"));
        }
        else
        {
            var o = Parse<GlossaryProcessEdit>(oldJson); var n = Parse<GlossaryProcessEdit>(newJson);
            foreach (var (label, get) in ProcFields) { var a = o == null ? null : get(o); var b = n == null ? null : get(n); if ((a ?? "") != (b ?? "")) res.Add(new(label, a, b)); }
            if (o != null && n != null && o.Hidden != n.Hidden) res.Add(new("Hiển thị", o.Hidden ? "Ẩn" : "Hiện", n.Hidden ? "Ẩn" : "Hiện"));
        }
        return res;
    }

    public static T? Parse<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return System.Text.Json.JsonSerializer.Deserialize<T>(json); } catch (System.Text.Json.JsonException) { return null; }
    }

    private static bool SameTerm(GlossaryTermEdit a, GlossaryTermEdit b) => ToJson(a) == ToJson(b);

    /// <summary>Các dòng lịch sử cần ghi khi chuyển từ <paramref name="before"/> sang <paramref name="after"/></summary>
    public static List<GlossaryChangeDraft> Diff(GlossarySettings before, GlossarySettings after)
    {
        var drafts = new List<GlossaryChangeDraft>();
        var termKeys = Glossary.Terms.Select(t => t.Abbr).Concat(before.Terms.Select(t => t.Abbr)).Concat(after.Terms.Select(t => t.Abbr)).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var k in termKeys)
        {
            var o = EffectiveTerm(before, k); var n = EffectiveTerm(after, k);
            if (o == null && n == null) continue;
            if (o != null && n != null && SameTerm(o, n)) continue;
            var builtIn = Glossary.Terms.FirstOrDefault(t => string.Equals(t.Abbr, k, StringComparison.OrdinalIgnoreCase));
            var label = (n ?? o)!.Full;
            GlossaryAction act; string sum;
            if (o == null) { act = GlossaryAction.Add; sum = $"Thêm thuật ngữ {n!.Abbr} – {n.Full}"; }
            else if (n == null) { act = GlossaryAction.Delete; sum = $"Xóa thuật ngữ {o.Abbr} – {o.Full}"; }
            else
            {
                var fields = Fields(GlossaryKind.Term, ToJson(o), ToJson(n)).Where(f => f.Label != "Hiển thị").Select(f => f.Label).ToList();
                if (fields.Count == 0 && !o.Hidden && n.Hidden) { act = GlossaryAction.Hide; sum = $"Ẩn thuật ngữ {n.Abbr}"; }
                else if (fields.Count == 0 && o.Hidden && !n.Hidden) { act = GlossaryAction.Show; sum = $"Hiện lại thuật ngữ {n.Abbr}"; }
                else if (builtIn != null && !n.Hidden && SameTerm(n, NormT(GlossaryMerge.ToEdit(builtIn)))) { act = GlossaryAction.Restore; sum = $"Khôi phục thuật ngữ {n.Abbr} về nội dung có sẵn"; }
                else { act = GlossaryAction.Edit; sum = $"Sửa thuật ngữ {n.Abbr}: " + string.Join(", ", fields) + (o.Hidden != n.Hidden ? (n.Hidden ? "; ẩn" : "; hiện lại") : ""); }
            }
            drafts.Add(new(GlossaryKind.Term, k, label, act, sum.Length > 500 ? sum[..499] + "…" : sum, o == null ? null : ToJson(o), n == null ? null : ToJson(n)));
        }

        var procKeys = Glossary.Processes.Select(p => p.Key).Concat(before.Processes.Select(p => p.Key)).Concat(after.Processes.Select(p => p.Key)).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var k in procKeys)
        {
            var o = EffectiveProcess(before, k); var n = EffectiveProcess(after, k);
            if (o == null && n == null) continue;
            if (o != null && n != null && ToJson(o) == ToJson(n)) continue;
            var builtIn = Glossary.Processes.FirstOrDefault(p => string.Equals(p.Key, k, StringComparison.OrdinalIgnoreCase));
            var label = (n ?? o)!.Title;
            GlossaryAction act; string sum;
            if (o == null) { act = GlossaryAction.Add; sum = $"Thêm quy trình «{n!.Title}»"; }
            else if (n == null) { act = GlossaryAction.Delete; sum = $"Xóa quy trình «{o.Title}»"; }
            else
            {
                var fields = Fields(GlossaryKind.Process, ToJson(o), ToJson(n)).Where(f => f.Label != "Hiển thị").Select(f => f.Label).ToList();
                if (fields.Count == 0 && !o.Hidden && n.Hidden) { act = GlossaryAction.Hide; sum = $"Ẩn quy trình «{n.Title}»"; }
                else if (fields.Count == 0 && o.Hidden && !n.Hidden) { act = GlossaryAction.Show; sum = $"Hiện lại quy trình «{n.Title}»"; }
                else if (builtIn != null && !n.Hidden && ToJson(n) == ToJson(NormP(GlossaryMerge.ProcToEdit(builtIn)))) { act = GlossaryAction.Restore; sum = $"Khôi phục quy trình «{n.Title}» về nội dung có sẵn"; }
                else { act = GlossaryAction.Edit; sum = $"Sửa quy trình «{n.Title}»: " + string.Join(", ", fields) + (o.Hidden != n.Hidden ? (n.Hidden ? "; ẩn" : "; hiện lại") : ""); }
            }
            drafts.Add(new(GlossaryKind.Process, k, label, act, sum.Length > 500 ? sum[..499] + "…" : sum, o == null ? null : ToJson(o), n == null ? null : ToJson(n)));
        }
        return drafts;
    }
}

/// <summary>Đọc / ghi chỉnh sửa từ điển (dùng chung toàn tập đoàn) và ghi lịch sử mỗi lần thay đổi</summary>
public class GlossaryService
{
    private readonly SettingsStore _store;
    private readonly EProcurement.Web.Data.EProcDbContext _db;
    public GlossaryService(SettingsStore store, EProcurement.Web.Data.EProcDbContext db) { _store = store; _db = db; }

    public Task<GlossarySettings> SettingsAsync() => _store.GetAsync(SettingsStore.Glossary, () => new GlossarySettings());
    public async Task<GlossaryView> ViewAsync() => GlossaryMerge.Build(await SettingsAsync());

    /// <summary>Lưu và ghi lịch sử (so với bản đang lưu); trả số dòng lịch sử đã ghi</summary>
    public async Task<int> SaveAsync(GlossarySettings after, int? userId = null, string? userName = null, string? note = null)
    {
        var before = await SettingsAsync();                        // luôn là bản sao mới đọc từ kho
        GlossaryMerge.Normalize(after);
        var drafts = GlossaryHistory.Diff(before, after);
        foreach (var d in drafts)
            _db.GlossaryChanges.Add(new EProcurement.Web.Models.Entities.GlossaryChange
            {
                UserId = userId, UserName = (userName ?? "?").Length > 150 ? userName![..150] : userName ?? "?", Kind = d.Kind, Key = d.Key, Label = d.Label.Length > 200 ? d.Label[..200] : d.Label,
                Action = d.Action, Summary = d.Summary, OldJson = d.OldJson, NewJson = d.NewJson, Note = note
            });
        await _store.SaveAsync(SettingsStore.Glossary, after);   // cùng một lần lưu với các dòng lịch sử
        return drafts.Count;
    }

    /// <summary>Đưa thuật ngữ / quy trình của một dòng lịch sử về trạng thái TRƯỚC thay đổi đó</summary>
    public async Task<(bool Ok, string? Error)> RevertAsync(int changeId, int? userId, string? userName)
    {
        var c = await _db.GlossaryChanges.AsNoTracking().FirstOrDefaultAsync(x => x.Id == changeId);
        if (c == null) return (false, "Không tìm thấy dòng lịch sử.");
        var s = await SettingsAsync();
        if (c.Kind == GlossaryKind.Term)
        {
            var old = GlossaryHistory.Parse<GlossaryTermEdit>(c.OldJson);
            s.Terms.RemoveAll(t => string.Equals(t.Abbr, c.Key, StringComparison.OrdinalIgnoreCase));
            if (old != null) s.Terms.Add(old);
        }
        else
        {
            var old = GlossaryHistory.Parse<GlossaryProcessEdit>(c.OldJson);
            s.Processes.RemoveAll(p => string.Equals(p.Key, c.Key, StringComparison.OrdinalIgnoreCase));
            if (old != null) s.Processes.Add(old);
        }
        var n = await SaveAsync(s, userId, userName, $"Khôi phục về trước thay đổi #{c.Id}");
        return n == 0 ? (false, "Nội dung hiện tại đã giống trạng thái đó, không có gì để khôi phục.") : (true, null);
    }

    public async Task<List<EProcurement.Web.Models.Entities.GlossaryChange>> RecentAsync(GlossaryKind? kind, string? key, string? q, int take = 200)
    {
        var query = _db.GlossaryChanges.AsNoTracking().AsQueryable();
        if (kind.HasValue) query = query.Where(c => c.Kind == kind);
        if (!string.IsNullOrWhiteSpace(key)) query = query.Where(c => c.Key == key);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(c => c.UserName.Contains(q) || (c.Summary != null && c.Summary.Contains(q)) || (c.Label != null && c.Label.Contains(q)) || c.Key.Contains(q));
        return await query.OrderByDescending(c => c.At).ThenByDescending(c => c.Id).Take(take).ToListAsync();
    }
}
