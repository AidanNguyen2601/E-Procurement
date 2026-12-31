using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Chọn bộ tiêu chí mẫu theo lĩnh vực của gói: bộ đúng lĩnh vực xếp đầu, rồi bộ chung (không gắn lĩnh vực), cuối cùng bộ của lĩnh vực khác.
/// Khi lập HSMT, mỗi loại tiêu chí (kỹ thuật / năng lực / tài chính) được nạp sẵn từ bộ đúng lĩnh vực đầu tiên (nếu có).
/// </summary>
public static class CriteriaTemplates
{
    /// <summary>0 = đúng lĩnh vực của gói, 1 = bộ chung, 2 = bộ của lĩnh vực khác</summary>
    public static int Rank(CriteriaSet s, IReadOnlyCollection<string> fields)
    {
        if (s.Fields.Count == 0) return 1;
        return s.Fields.Any(f => fields.Contains(f.Field, StringComparer.OrdinalIgnoreCase)) ? 0 : 2;
    }

    public static List<CriteriaSet> Order(IEnumerable<CriteriaSet> sets, IReadOnlyCollection<string> fields) =>
        sets.OrderBy(s => Rank(s, fields)).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Bộ đúng lĩnh vực đầu tiên của loại tiêu chí; không có thì null (không tự nạp bộ chung / bộ lĩnh vực khác)</summary>
    public static CriteriaSet? Best(IEnumerable<CriteriaSet> sets, CriteriaKind kind, IReadOnlyCollection<string> fields) =>
        fields.Count == 0 ? null : Order(sets.Where(s => s.Kind == kind && s.IsActive), fields).FirstOrDefault(s => Rank(s, fields) == 0);

    public static async Task<List<CriteriaSet>> ActiveAsync(EProcDbContext db, IReadOnlyCollection<CriteriaKind> kinds) =>
        await db.CriteriaSets.AsNoTracking().Include(s => s.Items).Include(s => s.Fields).Where(s => s.IsActive && kinds.Contains(s.Kind)).AsSplitQuery().ToListAsync();

    /// <summary>Lĩnh vực chính và lĩnh vực bổ sung của gói</summary>
    public static async Task<List<string>> PackageFieldsAsync(EProcDbContext db, int? packageId)
    {
        if (packageId == null) return new();
        var main = await db.ProcurementPackages.AsNoTracking().Where(p => p.Id == packageId).Select(p => p.Field).FirstOrDefaultAsync();
        var extras = await db.PackageFields.AsNoTracking().Where(f => f.PackageId == packageId).Select(f => f.Field).ToListAsync();
        return new[] { main }.Concat(extras).Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string Text(CriteriaSet s) => EProcurement.Web.Controllers.CriteriaSetsController.AsText(s.Items.OrderBy(i => i.SortOrder));
}
