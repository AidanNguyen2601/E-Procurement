using System.Globalization;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Trường tùy biến: form chứng từ có partial "_CustomFields" (gửi kèm ô ẩn cf.__present) → controller đọc, kiểm tra rồi lưu sau khi lưu chứng từ.
/// Form không có partial (nút thao tác khác, API) thì bỏ qua – không kiểm tra bắt buộc, không xóa giá trị.
/// </summary>
public static class CustomFieldStore
{
    public const string Prefix = "cf.", Marker = "cf.__present";

    public static Task<List<CustomField>> DefsAsync(EProcDbContext db, CustomFieldTarget target, bool activeOnly = true) =>
        db.CustomFields.AsNoTracking().Where(f => f.Target == target && (!activeOnly || f.IsActive)).OrderBy(f => f.SortOrder).ThenBy(f => f.Id).ToListAsync();

    public static async Task<Dictionary<int, string>> ValuesAsync(EProcDbContext db, CustomFieldTarget target, int recordId) =>
        await db.CustomFieldValues.AsNoTracking().Where(v => v.Target == target && v.RecordId == recordId).ToDictionaryAsync(v => v.FieldId, v => v.Value);

    /// <summary>Giá trị lưu → chữ hiển thị</summary>
    public static string Display(CustomField f, string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        return f.Type switch
        {
            CustomFieldType.Number => decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d.ToString("#,##0.####", CultureInfo.GetCultureInfo(I18n.IsEn ? "en-US" : "vi-VN")) : raw,
            CustomFieldType.Date => DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt.ToString("dd/MM/yyyy") : raw,
            CustomFieldType.Checkbox => raw == "true" ? I18n.T("Có") : I18n.T("Không"),
            _ => raw
        };
    }

    /// <summary>Chuẩn hóa và kiểm tra một giá trị nhập; trả về (giá trị lưu, lỗi)</summary>
    public static (string? Value, string? Error) Normalize(CustomField f, string? input)
    {
        var s = input?.Trim();
        if (f.Type == CustomFieldType.Checkbox)
        {
            var on = s == "true";
            if (f.IsRequired && !on) return (null, I18n.T("Đánh dấu \"{0}\".", f.Label));
            return (on ? "true" : null, null);   // không đánh dấu = không lưu
        }
        if (string.IsNullOrEmpty(s)) return f.IsRequired ? (null, I18n.T("Nhập \"{0}\".", f.Label)) : (null, null);
        switch (f.Type)
        {
            case CustomFieldType.Text: return s.Length > 300 ? (null, I18n.T("\"{0}\" tối đa {1} ký tự.", f.Label, 300)) : (s, null);
            case CustomFieldType.LongText: return s.Length > 4000 ? (null, I18n.T("\"{0}\" tối đa {1} ký tự.", f.Label, 4000)) : (s, null);
            case CustomFieldType.Number:
                // ô nhập kiểu số gửi dạng chuẩn 1234.5; nhập tay theo kiểu Việt Nam 1.234,5 cũng được
                var t = s.Replace(" ", "");
                return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) || decimal.TryParse(t, NumberStyles.Number, CultureInfo.GetCultureInfo("vi-VN"), out d) ? (d.ToString(CultureInfo.InvariantCulture), null) : (null, I18n.T("\"{0}\" phải là số.", f.Label));
            case CustomFieldType.Date:
                return DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                    ? (dt.ToString("yyyy-MM-dd"), null) : (null, I18n.T("\"{0}\" phải là ngày hợp lệ.", f.Label));
            case CustomFieldType.Select:
                var opt = f.OptionList.FirstOrDefault(o => string.Equals(o, s, StringComparison.OrdinalIgnoreCase));
                return opt != null ? (opt, null) : (null, I18n.T("\"{0}\": chọn một giá trị trong danh sách.", f.Label));
            case CustomFieldType.Checkbox: return (s, null);
        }
        return (s, null);
    }

    /// <summary>Giá trị gửi từ ứng dụng điện thoại (FieldId → giá trị); null = không gửi (bỏ qua, như form web không có trường tùy biến)</summary>
    public static async Task<CustomFieldInput?> FromValuesAsync(EProcDbContext db, CustomFieldTarget target, IReadOnlyDictionary<int, string?>? values, ModelStateDictionary ms)
    {
        if (values == null) return null;
        var input = new CustomFieldInput(target);
        foreach (var f in await DefsAsync(db, target))
        {
            var (v, err) = Normalize(f, values.TryGetValue(f.Id, out var raw) ? raw : null);
            if (err != null) ms.AddModelError(Prefix + f.Id, err);
            else input.Values[f.Id] = v;
        }
        return input;
    }

    /// <summary>Định nghĩa trường cho ứng dụng điện thoại</summary>
    public static object ForMobile(CustomField f) => new
    {
        id = f.Id, label = f.Label, type = f.Type.ToString().ToLowerInvariant(), required = f.IsRequired, help = f.HelpText, options = f.OptionList,
        section = f.Section, full = f.Col == 12 || f.Type == CustomFieldType.LongText
    };

    /// <summary>Đọc giá trị trường tùy biến từ form đang gửi; lỗi ghi vào ModelState. Form không có partial trường tùy biến → null (bỏ qua)</summary>
    public static async Task<CustomFieldInput?> ReadAsync(EProcDbContext db, CustomFieldTarget target, Microsoft.AspNetCore.Http.HttpRequest request, ModelStateDictionary ms)
    {
        if (!request.HasFormContentType || !request.Form.ContainsKey(Marker)) return null;
        var input = new CustomFieldInput(target);
        foreach (var f in await DefsAsync(db, target))
        {
            var (v, err) = Normalize(f, request.Form[Prefix + f.Id].FirstOrDefault());
            if (err != null) ms.AddModelError(Prefix + f.Id, err);
            else input.Values[f.Id] = v;
        }
        return input;
    }
}

public class CustomFieldInput
{
    public CustomFieldTarget Target { get; }
    /// <summary>FieldId → giá trị chuẩn hóa; null = xóa giá trị</summary>
    public Dictionary<int, string?> Values { get; } = new();
    public CustomFieldInput(CustomFieldTarget target) => Target = target;

    /// <summary>Lưu sau khi chứng từ đã có Id (gọi sau SaveChanges của chứng từ)</summary>
    public async Task SaveAsync(EProcDbContext db, int recordId, int userId)
    {
        if (Values.Count == 0) return;
        var ids = Values.Keys.ToList();
        var existing = await db.CustomFieldValues.Where(v => v.Target == Target && v.RecordId == recordId && ids.Contains(v.FieldId)).ToListAsync();
        foreach (var (fid, val) in Values)
        {
            var row = existing.FirstOrDefault(e => e.FieldId == fid);
            if (val == null) { if (row != null) db.CustomFieldValues.Remove(row); continue; }
            if (row == null) db.CustomFieldValues.Add(new CustomFieldValue { FieldId = fid, Target = Target, RecordId = recordId, Value = val, UpdatedById = userId });
            else if (row.Value != val) { row.Value = val; row.UpdatedById = userId; row.UpdatedAt = DateTime.Now; }
        }
        await db.SaveChangesAsync();
    }
}

/// <summary>Trường tùy biến trên trang danh sách: cột (trường "Hiện trong danh sách"), bộ lọc theo một trường, giá trị của các dòng đang hiện</summary>
public class CustomFieldList
{
    public CustomFieldTarget Target { get; init; }
    /// <summary>Trường đang dùng – chọn được trong bộ lọc</summary>
    public List<CustomField> Filterable { get; init; } = new();
    /// <summary>Trường hiện thành cột</summary>
    public List<CustomField> Columns => Filterable.Where(f => f.ShowInList).ToList();
    public CustomField? FilterField { get; init; }
    public string? FilterValue { get; init; }
    public string? FilterTo { get; init; }
    /// <summary>Id chứng từ khớp bộ lọc; null = không lọc</summary>
    public List<int>? MatchIds { get; init; }
    /// <summary>RecordId → FieldId → giá trị</summary>
    public Dictionary<int, Dictionary<int, string>> Values { get; private set; } = new();

    public string Cell(CustomField f, int recordId) => Values.TryGetValue(recordId, out var d) && d.TryGetValue(f.Id, out var v) ? CustomFieldStore.Display(f, v) : "";

    public static async Task<CustomFieldList> LoadAsync(EProcDbContext db, CustomFieldTarget target, string? field, string? value, string? to)
    {
        var fields = await CustomFieldStore.DefsAsync(db, target);
        var f = int.TryParse(field, out var fid) ? fields.FirstOrDefault(x => x.Id == fid) : null;
        value = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); to = string.IsNullOrWhiteSpace(to) ? null : to.Trim();
        List<int>? ids = null;
        if (f != null && (value != null || to != null || f.Type == CustomFieldType.Checkbox))
        {
            var rows = await db.CustomFieldValues.AsNoTracking().Where(v => v.FieldId == f.Id).Select(v => new { v.RecordId, v.Value }).ToListAsync();
            ids = rows.Where(r => Match(f, r.Value, value, to)).Select(r => r.RecordId).Distinct().ToList();
            // có / không: "Không" gồm cả chứng từ chưa nhập
            if (f.Type == CustomFieldType.Checkbox && value == "false") ids = null;
        }
        return new CustomFieldList { Target = target, Filterable = fields, FilterField = f, FilterValue = value, FilterTo = to, MatchIds = ids, NotIds = f?.Type == CustomFieldType.Checkbox && value == "false"
            ? await db.CustomFieldValues.AsNoTracking().Where(v => v.FieldId == f.Id && v.Value == "true").Select(v => v.RecordId).ToListAsync() : null };
    }

    /// <summary>Id chứng từ bị loại (lọc "Không" của trường có / không)</summary>
    public List<int>? NotIds { get; init; }

    /// <summary>So khớp giá trị đã lưu với điều kiện lọc: văn bản chứa, lựa chọn bằng, số / ngày trong khoảng [từ, đến]</summary>
    public static bool Match(CustomField f, string stored, string? value, string? to)
    {
        switch (f.Type)
        {
            case CustomFieldType.Number:
            {
                if (!decimal.TryParse(stored, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var n)) return false;
                var lo = CustomFieldStore.Normalize(f, value).Value; var hi = CustomFieldStore.Normalize(f, to).Value;
                return (lo == null || n >= decimal.Parse(lo, System.Globalization.CultureInfo.InvariantCulture)) && (hi == null || n <= decimal.Parse(hi, System.Globalization.CultureInfo.InvariantCulture));
            }
            case CustomFieldType.Date:
            {
                var lo = CustomFieldStore.Normalize(f, value).Value; var hi = CustomFieldStore.Normalize(f, to).Value;
                return (lo == null || string.CompareOrdinal(stored, lo) >= 0) && (hi == null || string.CompareOrdinal(stored, hi) <= 0);   // yyyy-MM-dd so sánh được theo chuỗi
            }
            case CustomFieldType.Select: return string.Equals(stored, value, StringComparison.OrdinalIgnoreCase);
            case CustomFieldType.Checkbox: return stored == "true";
            default: return value != null && stored.Contains(value, StringComparison.CurrentCultureIgnoreCase);
        }
    }

    public async Task LoadValuesAsync(EProcDbContext db, IEnumerable<int> recordIds)
    {
        var cols = Columns.Select(c => c.Id).ToList();
        var ids = recordIds.Distinct().ToList();
        if (cols.Count == 0 || ids.Count == 0) return;
        Values = (await db.CustomFieldValues.AsNoTracking().Where(v => v.Target == Target && cols.Contains(v.FieldId) && ids.Contains(v.RecordId)).ToListAsync())
            .GroupBy(v => v.RecordId).ToDictionary(g => g.Key, g => g.ToDictionary(v => v.FieldId, v => v.Value));
    }

    /// <summary>Áp bộ lọc vào danh sách Id (dùng trong truy vấn: <c>q.Where(x =&gt; ids.Contains(x.Id))</c>)</summary>
    public IQueryable<T> Apply<T>(IQueryable<T> q, System.Linq.Expressions.Expression<Func<T, int>> id)
    {
        if (MatchIds is { } ids)
        {
            var p = id.Parameters[0];
            var body = System.Linq.Expressions.Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), new[] { typeof(int) }, System.Linq.Expressions.Expression.Constant(ids), id.Body);
            q = q.Where(System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(body, p));
        }
        if (NotIds is { Count: > 0 } not)
        {
            var p = id.Parameters[0];
            var body = System.Linq.Expressions.Expression.Not(System.Linq.Expressions.Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), new[] { typeof(int) }, System.Linq.Expressions.Expression.Constant(not), id.Body));
            q = q.Where(System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(body, p));
        }
        return q;
    }
}
