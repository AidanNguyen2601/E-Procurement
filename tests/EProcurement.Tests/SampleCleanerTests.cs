using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

/// <summary>Điều kiện để SampleCleaner gỡ hết dữ liệu mẫu. Việc gỡ thật chạy trên SQL Server: tests/e2e/sample-cycle.sh (CI).</summary>
public class SampleCleanerTests
{
    [Fact]
    public void Every_document_type_is_mapped_so_no_history_or_signature_is_orphaned() =>
        Assert.Empty(Enum.GetValues<DocType>().Except(SampleCleaner.DocTypes.Values));

    [Fact]
    public void Every_entity_that_references_a_document_has_a_single_key_the_cleaner_can_follow()
    {
        using var db = TestDb.Create();
        var seen = new HashSet<Type>(); var queue = new Queue<Type>(SampleCleaner.DocTypes.Keys);
        while (queue.TryDequeue(out var t))
        {
            if (!seen.Add(t)) continue;
            var e = db.Model.FindEntityType(t)!;
            Assert.Single(e.FindPrimaryKey()!.Properties);
            Assert.Contains(e.FindPrimaryKey()!.Properties[0].ClrType, new[] { typeof(int), typeof(long) });
            foreach (var f in e.GetReferencingForeignKeys()) { Assert.Single(f.Properties); Assert.True(f.PrincipalKey.IsPrimaryKey()); queue.Enqueue(f.DeclaringEntityType.ClrType); }
        }
        Assert.Contains(typeof(VendorQuoteTier), seen);
    }
}
