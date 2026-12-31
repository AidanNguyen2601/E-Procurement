using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure.Reporting;

/// <summary>
/// Thêm trường tùy biến vào nguồn dữ liệu của báo cáo động: mỗi trường là một LEFT JOIN tới CustomFieldValues theo Id chứng từ
/// (mỗi chứng từ tối đa một giá trị / trường nên không nhân dòng). Khóa cột: cf_{Id}.
/// </summary>
public static class CustomReportFields
{
    /// <summary>Nguồn → các loại chứng từ có trường tùy biến và biểu thức Id của chứng từ đó trong FROM của nguồn</summary>
    public static readonly Dictionary<string, (CustomFieldTarget Target, string IdSql)[]> Map = new()
    {
        ["purchase_requests"] = new[] { (CustomFieldTarget.PurchaseRequest, "pr.Id") },
        ["po_lines"] = new[] { (CustomFieldTarget.PurchaseRequest, "pr.Id"), (CustomFieldTarget.Vendor, "v.Id"), (CustomFieldTarget.Package, "po.PackageId") },
        ["purchase_orders"] = new[] { (CustomFieldTarget.PurchaseRequest, "pr.Id"), (CustomFieldTarget.Vendor, "v.Id"), (CustomFieldTarget.Package, "po.PackageId") },
        ["rfq_quotes"] = new[] { (CustomFieldTarget.PurchaseRequest, "pr.Id"), (CustomFieldTarget.Vendor, "v.Id"), (CustomFieldTarget.Package, "r.PackageId") },
        ["tender_bids"] = new[] { (CustomFieldTarget.Tender, "t.Id"), (CustomFieldTarget.Vendor, "v.Id"), (CustomFieldTarget.Package, "t.PackageId") },
        ["direct_awards"] = new[] { (CustomFieldTarget.PurchaseRequest, "pr.Id"), (CustomFieldTarget.Vendor, "v.Id"), (CustomFieldTarget.Package, "d.PackageId") },
        ["contracts"] = new[] { (CustomFieldTarget.Contract, "k.Id"), (CustomFieldTarget.Vendor, "v.Id"), (CustomFieldTarget.Tender, "t.Id") },
        ["vendors"] = new[] { (CustomFieldTarget.Vendor, "v.Id") },
    };

    private static string Short(CustomFieldTarget t) => t switch
    {
        CustomFieldTarget.Package => "gói", CustomFieldTarget.PurchaseRequest => "đề nghị", CustomFieldTarget.Tender => "gói thầu",
        CustomFieldTarget.Contract => "hợp đồng", _ => "NCC"
    };

    /// <summary>Danh mục nguồn có thêm các trường tùy biến (cả trường đã ngừng dùng để báo cáo cũ vẫn chạy)</summary>
    public static List<DatasetDef> With(IReadOnlyList<DatasetDef> sets, IReadOnlyList<CustomField> fields)
    {
        if (fields.Count == 0) return sets.ToList();
        return sets.Select(ds =>
        {
            if (!Map.TryGetValue(ds.Key, out var targets)) return ds;
            var joins = new List<string>(); var extra = new List<FieldDef>();
            foreach (var (target, idSql) in targets)
                foreach (var f in fields.Where(f => f.Target == target).OrderBy(f => f.SortOrder).ThenBy(f => f.Id))
                {
                    var a = "cf" + f.Id;
                    joins.Add($"LEFT JOIN CustomFieldValues {a} ON {a}.FieldId = {f.Id} AND {a}.RecordId = {idSql}");
                    var label = f.Label + (targets.Length > 1 ? $" ({Short(target)})" : "") + (f.IsActive ? "" : " – ngừng dùng");
                    var v = a + ".Value";
                    extra.Add(f.Type switch
                    {
                        CustomFieldType.Number => new FieldDef { Key = "cf_" + f.Id, Label = label, Type = FieldType.Number, Sql = $"TRY_CAST({v} AS decimal(18,4))" },
                        CustomFieldType.Date => new FieldDef { Key = "cf_" + f.Id, Label = label, Type = FieldType.Date, Sql = $"TRY_CAST({v} AS date)" },
                        CustomFieldType.Checkbox => new FieldDef { Key = "cf_" + f.Id, Label = label, Type = FieldType.Bool, Sql = $"CASE WHEN {v} = N'true' THEN 1 ELSE 0 END" },
                        _ => new FieldDef { Key = "cf_" + f.Id, Label = label, Type = FieldType.Text, Sql = v }
                    });
                }
            if (extra.Count == 0) return ds;
            return new DatasetDef { Key = ds.Key, Label = ds.Label, Description = ds.Description, BaseWhere = ds.BaseWhere, EntityColumn = ds.EntityColumn,
                From = ds.From + " " + string.Join(" ", joins), Fields = ds.Fields.Concat(extra).ToList() };
        }).ToList();
    }

    public static async Task<List<DatasetDef>> DatasetsAsync(EProcDbContext db) =>
        With(DynamicReports.Datasets, await db.CustomFields.AsNoTracking().ToListAsync());
}
