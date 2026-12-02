using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Tests;

public class LegalLibraryTests
{
    [Fact]
    public async Task Seed_loads_once_unverified_without_invented_provisions_and_links_documents()
    {
        var db = TestDb.Create();
        await LegalSeed.EnsureAsync(db); await LegalSeed.EnsureAsync(db);
        var docs = await db.LegalDocuments.ToListAsync();
        Assert.Equal(3, docs.Count);
        Assert.All(docs, d => Assert.Null(d.VerifiedAt));            // chưa đối chiếu nguồn
        Assert.Empty(await db.LegalProvisions.ToListAsync());         // không tự bịa nội dung điều khoản
        Assert.Equal(2, await db.LegalRelations.CountAsync());
        Assert.Contains(docs, d => d.Number == "22/2023/QH15" && d.Status == LegalStatus.InForce);
        Assert.Contains(docs, d => d.Number == "43/2013/QH13" && d.Status == LegalStatus.Expired);
    }

    [Fact]
    public async Task Search_by_provision_content_finds_the_document()
    {
        var db = TestDb.Create();
        await LegalSeed.EnsureAsync(db);
        var law = await db.LegalDocuments.FirstAsync(d => d.Number == "22/2023/QH15");
        db.LegalProvisions.Add(new LegalProvision { DocumentId = law.Id, Label = "Điều 45", Content = "thời gian chuẩn bị hồ sơ dự thầu" }); await db.SaveChangesAsync();
        var hits = await db.LegalDocuments.Where(d => d.Provisions.Any(p => p.Content.Contains("chuẩn bị hồ sơ"))).Select(d => d.Number).ToListAsync();
        Assert.Equal(new[] { "22/2023/QH15" }, hits);
    }
}
