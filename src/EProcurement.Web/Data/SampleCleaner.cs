using System.Collections;
using System.Text.Json;
using EProcurement.Web.Models.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace EProcurement.Web.Data;

/// <summary>
/// Xóa chứng từ mẫu kèm mọi dữ liệu bám theo, dựa trên khóa ngoại của mô hình EF nên bảng thêm sau này không làm hỏng việc gỡ:
/// khóa ngoại bắt buộc → xóa cả dòng con (đệ quy), khóa ngoại tùy chọn → bỏ liên kết. Nhật ký, chữ ký, bình luận, thông báo… gắn theo
/// DocumentType / DocumentId (không có khóa ngoại) cũng được xóa. Phải gọi trong giao dịch.
/// </summary>
public static class SampleCleaner
{
    public static readonly Dictionary<Type, DocType> DocTypes = new()
    {
        [typeof(PurchaseRequest)] = DocType.PR, [typeof(PurchaseOrder)] = DocType.PO, [typeof(Rfq)] = DocType.RFQ, [typeof(DirectAward)] = DocType.DirectAward, [typeof(Tender)] = DocType.Tender,
        [typeof(Contract)] = DocType.Contract, [typeof(Invoice)] = DocType.Invoice, [typeof(Payment)] = DocType.Payment, [typeof(ProcurementPlan)] = DocType.Plan, [typeof(ProcurementPackage)] = DocType.Package,
        [typeof(SelectionPlan)] = DocType.SelectionPlan, [typeof(Prequalification)] = DocType.Prequalification, [typeof(StandardPriceList)] = DocType.StandardPriceList, [typeof(SourcingEvent)] = DocType.Sourcing,
        [typeof(Auction)] = DocType.Auction, [typeof(VendorBankChange)] = DocType.BankChange, [typeof(VendorReturn)] = DocType.VendorReturn, [typeof(VendorCreditNote)] = DocType.CreditNote,
        [typeof(Stocktake)] = DocType.Stocktake, [typeof(StockRequest)] = DocType.StockRequest, [typeof(LandedCost)] = DocType.LandedCost, [typeof(FixedAsset)] = DocType.FixedAsset, [typeof(QualityInspection)] = DocType.Inspection, [typeof(VendorComplaint)] = DocType.Complaint, [typeof(BudgetTransfer)] = DocType.BudgetTransfer, [typeof(ServiceEntry)] = DocType.ServiceEntry
    };

    /// <summary>Chứng từ có trường tùy biến (giá trị lưu theo Target + RecordId)</summary>
    public static readonly Dictionary<Type, CustomFieldTarget> CustomTargets = new()
    {
        [typeof(ProcurementPackage)] = CustomFieldTarget.Package, [typeof(PurchaseRequest)] = CustomFieldTarget.PurchaseRequest, [typeof(Tender)] = CustomFieldTarget.Tender,
        [typeof(Contract)] = CustomFieldTarget.Contract, [typeof(Vendor)] = CustomFieldTarget.Vendor
    };

    /// <summary>Dữ liệu riêng của NCC, được xóa cùng NCC mẫu</summary>
    public static readonly Type[] VendorOwned = { typeof(VendorCategory), typeof(VendorDocument), typeof(VendorEvaluation), typeof(VendorFinancial), typeof(VendorRiskSnapshot), typeof(VendorBankChange), typeof(PriceRecord) };
    /// <summary>Dữ liệu riêng của hàng hóa, được xóa cùng hàng hóa mẫu</summary>
    public static readonly Type[] ItemOwned = { typeof(StockMovement), typeof(ItemStockPolicy), typeof(PriceRecord) };

    /// <summary>Xóa các dòng và mọi dữ liệu bám theo</summary>
    public static Task DeleteAsync<T>(EProcDbContext db, DbSet<T> set, IReadOnlyCollection<int> ids) where T : class => DeleteAsync(db, set.EntityType, ids.Select(i => (long)i).ToList());

    /// <summary>
    /// Xóa danh mục mẫu (NCC, hàng hóa) khi không còn ai dùng: dòng còn được chứng từ khác tham chiếu thì giữ lại.
    /// <paramref name="owned"/>: dữ liệu riêng của danh mục (điểm, hồ sơ…), được xóa theo.
    /// </summary>
    public static async Task DeleteUnusedAsync<T>(EProcDbContext db, DbSet<T> set, IReadOnlyCollection<int> ids, params Type[] owned) where T : class
    {
        var left = ids.Select(i => (long)i).ToHashSet();
        foreach (var (dep, col, _) in References(set.EntityType).Where(r => !owned.Contains(r.Dependent.ClrType)))
            left.ExceptWith(await QueryAsync(db, $"SELECT DISTINCT CAST({col} AS bigint) AS Value FROM {Table(dep)} WHERE {col} IN ({In})", left));
        await DeleteAsync(db, set.EntityType, left);
    }

    private const string In = "SELECT CAST([value] AS bigint) FROM OPENJSON(@ids)";

    private static async Task DeleteAsync(EProcDbContext db, IEntityType type, IReadOnlyCollection<long> ids)
    {
        if (ids.Count == 0) return;
        foreach (var (dep, col, required) in References(type))
            if (required) await DeleteAsync(db, dep, await QueryAsync(db, $"SELECT CAST({Key(dep)} AS bigint) AS Value FROM {Table(dep)} WHERE {col} IN ({In})", ids));
            else await ExecuteAsync(db, $"UPDATE {Table(dep)} SET {col} = NULL WHERE {col} IN ({In})", ids);
        // giá trị trường tùy biến gắn theo (Target, RecordId), không có khóa ngoại
        if (CustomTargets.TryGetValue(type.ClrType, out var ct))
            await ExecuteAsync(db, $"DELETE FROM [CustomFieldValues] WHERE [Target] = {(int)ct} AND [RecordId] IN ({In})", ids);
        if (DocTypes.TryGetValue(type.ClrType, out var doc))
            foreach (var e in db.Model.GetEntityTypes())
            {
                var t = e.FindProperty("DocumentType"); var d = e.FindProperty("DocumentId");
                if (t == null || d == null || (Nullable.GetUnderlyingType(t.ClrType) ?? t.ClrType) != typeof(DocType)) continue;
                await DeleteAsync(db, e, await QueryAsync(db, $"SELECT CAST({Key(e)} AS bigint) AS Value FROM {Table(e)} WHERE {Column(t)} = {(int)doc} AND {Column(d)} IN ({In})", ids));
            }
        await ExecuteAsync(db, $"DELETE FROM {Table(type)} WHERE {Key(type)} IN ({In})", ids);
    }

    /// <summary>Các cột trỏ tới khóa chính của <paramref name="type"/> (bỏ qua thực thể dùng chung bảng, ví dụ tệp hóa đơn)</summary>
    private static IEnumerable<(IEntityType Dependent, string Column, bool Required)> References(IEntityType type) =>
        type.GetReferencingForeignKeys().Where(f => f.PrincipalKey.IsPrimaryKey() && f.Properties.Count == 1 && Table(f.DeclaringEntityType) is { } t && !(t == Table(type) && f.Properties[0].IsPrimaryKey()))
            .Select(f => (f.DeclaringEntityType, Column(f.Properties[0]), !f.Properties[0].IsNullable)).OrderByDescending(x => x.Item3).ToList();

    private static string Table(IEntityType e) => $"[{e.GetSchema() ?? "dbo"}].[{e.GetTableName()}]";
    private static string Column(IProperty p) => $"[{p.GetColumnName(StoreObjectIdentifier.Table(p.DeclaringType.GetTableName()!, p.DeclaringType.GetSchema()))}]";
    private static string Key(IEntityType e) => Column(e.FindPrimaryKey()!.Properties.Single());

    private static SqlParameter Ids(IEnumerable ids) => new("@ids", System.Data.SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(ids) };
#pragma warning disable EF1002 // tên bảng / cột lấy từ mô hình EF, giá trị truyền bằng tham số
    private static Task<List<long>> QueryAsync(EProcDbContext db, string sql, IReadOnlyCollection<long> ids) => db.Database.SqlQueryRaw<long>(sql, Ids(ids)).ToListAsync();
    private static Task<int> ExecuteAsync(EProcDbContext db, string sql, IReadOnlyCollection<long> ids) => db.Database.ExecuteSqlRawAsync(sql, Ids(ids));
#pragma warning restore EF1002
}
