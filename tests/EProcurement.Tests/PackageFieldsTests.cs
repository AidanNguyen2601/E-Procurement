using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Tests;

public class PackageFieldsTests
{
    [Fact]
    public void All_fields_lists_primary_first_without_duplicates()
    {
        var p = new ProcurementPackage { Field = "Xây lắp", ExtraFields = { new PackageField { Field = "Hàng hóa" }, new PackageField { Field = "xây lắp" }, new PackageField { Field = "Dịch vụ tư vấn" } } };
        Assert.Equal(new[] { "Xây lắp", "Dịch vụ tư vấn", "Hàng hóa" }, p.AllFields.ToArray());
        Assert.Empty(new ProcurementPackage().AllFields);
        Assert.Equal(new[] { "Hàng hóa" }, new ProcurementPackage { ExtraFields = { new PackageField { Field = "Hàng hóa" } } }.AllFields.ToArray());
    }

    [Fact]
    public void Strictest_field_is_the_one_with_the_longest_legal_minimum()
    {
        var s = new LegalTimelineSettings();
        var goods = LegalTimelines.MinBidding(20_000_000_000, "Hàng hóa", false, s).Days; var works = LegalTimelines.MinBidding(20_000_000_000, "Xây lắp", false, s).Days;
        var strict = LegalTimelines.StrictestField(new[] { "Hàng hóa", "Xây lắp" }, 20_000_000_000, false, s)!;
        Assert.Equal(Math.Max(goods, works), LegalTimelines.MinBidding(20_000_000_000, strict, false, s).Days);
        Assert.Equal("Hàng hóa", LegalTimelines.StrictestField(new[] { "Hàng hóa", "Hàng hóa" }, 1_000_000, false, s));   // trùng → giữ nguyên
        Assert.Null(LegalTimelines.StrictestField(new string?[] { null, " " }, 1_000_000, false, s));
        Assert.Equal("Xây lắp", LegalTimelines.StrictestField(new[] { "Xây lắp" }, 1_000_000, false, s));
    }

    [Fact]
    public async Task Extra_fields_persist_and_the_catalog_inherits_them()
    {
        var db = TestDb.Create(); TestDb.Seed(db);
        var user = await db.Users.FirstAsync();
        var p = new ProcurementPackage { Number = "GM-X", Title = "Gói hỗn hợp", BuyerId = user.Id, Field = "Hàng hóa", ExtraFields = { new PackageField { Field = "Lắp đặt đặc biệt" } } };
        db.ProcurementPackages.Add(p); await db.SaveChangesAsync();
        Assert.Equal(1, await db.PackageFields.CountAsync(f => f.PackageId == p.Id));
        Assert.Contains(await db.ProcurementPackages.Where(x => x.ExtraFields.Any(f => f.Field == "Lắp đặt đặc biệt")).Select(x => x.Number).ToListAsync(), n => n == "GM-X");
        Assert.Contains("Lắp đặt đặc biệt", await Catalogs.InUseAsync(db, CatalogType.ProcurementField));
    }
}

public class PackageCatalogTests
{
    [Fact]
    public async Task Funding_contract_type_and_team_catalogs_inherit_values_in_use_on_packages()
    {
        var db = TestDb.Create(); TestDb.Seed(db);
        var user = await db.Users.FirstAsync();
        db.ProcurementPackages.Add(new ProcurementPackage { Number = "GM-C", Title = "x", BuyerId = user.Id, FundingSource = "Nguồn vốn lạ", ContractType = "Hợp đồng lạ", Team = "Tổ lạ" });
        await db.SaveChangesAsync();
        await Catalogs.EnsureAsync(db);
        async Task<List<string>> Names(CatalogType t) => await db.CatalogEntries.Where(c => c.Type == t).Select(c => c.Name).ToListAsync();
        Assert.Contains("Nguồn vốn lạ", await Names(CatalogType.FundingSource));
        Assert.Contains("Hợp đồng lạ", await Names(CatalogType.ContractType));
        Assert.Contains("Tổ lạ", await Names(CatalogType.ImplementationTeam));
        Assert.All(new[] { CatalogType.FundingSource, CatalogType.ContractType, CatalogType.ImplementationTeam }, t => Assert.True(Catalogs.Info(t).Strict));
        Assert.Equal("Lĩnh vực mua sắm", Catalogs.Info(CatalogType.ProcurementField).Label);
    }
}
