using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EProcurement.Tests;

/// <summary>Holding nhiều pháp nhân: tách chứng từ theo pháp nhân, xem hợp nhất, tự gán, bảo vệ ghi, cấu hình ghi đè, số chứng từ</summary>
public class LegalEntityTests
{
    private static readonly string DbName = "le" + Guid.NewGuid().ToString("N");
    private static EProcDbContext Open(string name, CurrentEntity? cur = null) =>
        new(new DbContextOptionsBuilder<EProcDbContext>().UseInMemoryDatabase(name).Options, cur);

    private static CurrentEntity In(int id) => new() { All = false, Id = id, WorkId = id, Resolved = true };
    private static CurrentEntity AllOf(int work) => new() { All = true, Id = null, WorkId = work, Resolved = true };

    private static async Task<string> Seed()
    {
        var name = "le" + Guid.NewGuid().ToString("N");
        using var db = Open(name);
        var u = new AppUser { Username = "u", FullName = "U", Role = AppRoles.Buyer, Department = "P", PasswordHash = "x" };
        db.Users.Add(u); await db.SaveChangesAsync();
        db.PurchaseRequests.Add(new PurchaseRequest { CompanyId = 1, Number = "PR-1", Title = "Gốc", RequesterId = u.Id, Department = "P" });
        db.PurchaseRequests.Add(new PurchaseRequest { CompanyId = 2, Number = "ABC-PR-1", Title = "ABC", RequesterId = u.Id, Department = "P" });
        db.PurchaseRequests.Add(new PurchaseRequest { CompanyId = 3, Number = "XYZ-PR-1", Title = "XYZ", RequesterId = u.Id, Department = "P" });
        db.Vendors.Add(new Vendor { Code = "V1", Name = "NCC dùng chung", TaxCode = "0100000001", Status = VendorStatus.Approved });
        await db.SaveChangesAsync();
        return name;
    }

    [Fact]
    public async Task Documents_are_filtered_to_the_current_entity_while_vendors_stay_shared()
    {
        var name = await Seed();
        using (var db = Open(name, In(2)))
        {
            Assert.Equal(new[] { "ABC-PR-1" }, await db.PurchaseRequests.Select(x => x.Number).ToListAsync());
            Assert.Equal(1, await db.Vendors.CountAsync());                     // nhà cung cấp dùng chung toàn tập đoàn
            Assert.Null(await db.PurchaseRequests.FirstOrDefaultAsync(x => x.Number == "PR-1"));
        }
        using (var db = Open(name, AllOf(1))) Assert.Equal(3, await db.PurchaseRequests.CountAsync());   // xem hợp nhất
        using (var db = Open(name)) Assert.Equal(3, await db.PurchaseRequests.CountAsync());             // tác vụ nền / cổng NCC: không lọc
    }

    [Fact]
    public async Task New_documents_get_the_working_entity_and_cannot_touch_other_entities()
    {
        var name = await Seed();
        using (var db = Open(name, In(3)))
        {
            var uid = (await db.Users.FirstAsync()).Id;
            db.PurchaseRequests.Add(new PurchaseRequest { Number = "XYZ-PR-2", Title = "Mới", RequesterId = uid, Department = "P" });
            await db.SaveChangesAsync();
            Assert.Equal(3, (await db.PurchaseRequests.SingleAsync(x => x.Number == "XYZ-PR-2")).CompanyId);
        }
        using (var db = Open(name, AllOf(2)))
        {
            var uid = (await db.Users.FirstAsync()).Id;
            db.PurchaseRequests.Add(new PurchaseRequest { Number = "ABC-PR-9", Title = "Từ chế độ hợp nhất", RequesterId = uid, Department = "P" });
            await db.SaveChangesAsync();
            Assert.Equal(2, (await db.PurchaseRequests.SingleAsync(x => x.Number == "ABC-PR-9")).CompanyId);   // gán theo pháp nhân mặc định của người dùng
        }
        // Ghi vào chứng từ pháp nhân khác (ví dụ lấy được bằng cách khác) bị chặn
        using (var db = Open(name, AllOf(1)))
        {
            var abc = await db.PurchaseRequests.SingleAsync(x => x.Number == "ABC-PR-1");
            using var scoped = Open(name, In(1));
            scoped.Attach(abc); abc.Title = "Sửa trái phép"; scoped.Entry(abc).State = EntityState.Modified;
            await Assert.ThrowsAsync<InvalidOperationException>(() => scoped.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task Settings_are_group_defaults_with_per_entity_overrides()
    {
        var name = await Seed(); var cache = new MemoryCache(new MemoryCacheOptions());
        using (var db = Open(name, AllOf(1)))
            await new SettingsStore(db, cache, AllOf(1)).SaveAsync(SettingsStore.Print, new PrintSettings { CompanyName = "Tập đoàn" });
        using (var db = Open(name, In(2)))
        {
            var s = new SettingsStore(db, cache, In(2));
            Assert.Equal("Tập đoàn", (await s.GetAsync(SettingsStore.Print, () => new PrintSettings())).CompanyName);   // kế thừa mặc định
            await s.SaveAsync(SettingsStore.Print, new PrintSettings { CompanyName = "ABC" });
            Assert.True(await s.HasOverrideAsync(SettingsStore.Print));
            Assert.Equal("ABC", (await s.GetAsync(SettingsStore.Print, () => new PrintSettings())).CompanyName);
        }
        using (var db = Open(name, In(3))) Assert.Equal("Tập đoàn", (await new SettingsStore(db, cache, In(3)).GetAsync(SettingsStore.Print, () => new PrintSettings())).CompanyName);
        using (var db = Open(name, AllOf(1))) Assert.Equal("Tập đoàn", (await new SettingsStore(db, cache, AllOf(1)).GetAsync(SettingsStore.Print, () => new PrintSettings())).CompanyName);
        using (var db = Open(name, In(2)))
        {
            var s = new SettingsStore(db, cache, In(2)); await s.ClearOverrideAsync(SettingsStore.Print);
            Assert.Equal("Tập đoàn", (await s.GetAsync(SettingsStore.Print, () => new PrintSettings())).CompanyName);
        }
    }

    [Fact]
    public async Task Approval_limits_resolve_entity_then_group_default()
    {
        var name = await Seed();
        using (var db = Open(name, AllOf(1)))
        {
            db.ApprovalLimits.Add(new ApprovalLimit { Type = ApprovalLimitType.PrDirector, Amount = 50_000_000, CompanyId = 0 });
            db.ApprovalLimits.Add(new ApprovalLimit { Type = ApprovalLimitType.PrDirector, Amount = 20_000_000, CompanyId = 2 });
            await db.SaveChangesAsync();
        }
        using (var db = Open(name, In(2))) Assert.Equal(20_000_000, await new ApprovalMatrix(db, TestDb.Settings(), In(2)).LimitAsync(ApprovalLimitType.PrDirector, "P"));
        using (var db = Open(name, In(3))) Assert.Equal(50_000_000, await new ApprovalMatrix(db, TestDb.Settings(), In(3)).LimitAsync(ApprovalLimitType.PrDirector, "P"));
        using (var db = Open(name, In(3))) Assert.Equal(2, await Open(name, AllOf(1)).ApprovalLimits.CountAsync());
    }

    [Fact]
    public async Task Document_numbers_carry_the_entity_code_only_when_enabled()
    {
        var name = await Seed();
        using var db = Open(name, In(2));
        LegalEntities.NumberPrefix.Value = "ABC-";
        try
        {
            var no = await DocNumbers.NextAsync(db.PurchaseRequests.Select(x => x.Number), "PR", new DateTime(2026, 5, 1));
            Assert.StartsWith("ABC-PR-2026-", no);
            Assert.EndsWith("0001", no);                                           // đếm riêng theo pháp nhân: PR gốc không tính
        }
        finally { LegalEntities.NumberPrefix.Value = null; }
        Assert.StartsWith("PR-2026-", await DocNumbers.NextAsync(db.PurchaseRequests.Select(x => x.Number), "PR", new DateTime(2026, 5, 1)));
    }

    [Fact]
    public async Task EnsureAsync_creates_the_root_entity_and_links_every_user()
    {
        var name = await Seed();
        using var db = Open(name);
        await LegalEntities.EnsureAsync(db);
        Assert.Equal(1, await db.LegalEntities.CountAsync());
        Assert.Equal(await db.Users.CountAsync(), await db.UserEntities.CountAsync());
        await LegalEntities.EnsureAsync(db);                                       // chạy lại không nhân đôi
        Assert.Equal(1, await db.LegalEntities.CountAsync());
    }
}
