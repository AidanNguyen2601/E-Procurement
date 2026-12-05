using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace EProcurement.Tests;

public class UserLifecycleTests
{
    private static AppUser U(EProcDbContext db, string name, string role = AppRoles.Buyer, bool active = true, bool group = false)
    { var u = new AppUser { Username = name, FullName = name, Role = role, Department = "D", PasswordHash = "x", IsActive = active, IsGroupLevel = group }; db.Users.Add(u); db.SaveChanges(); return u; }

    private static PurchaseOrder Po(EProcDbContext db, int buyer, PoStatus st, int vendor, int company = 1)
    { var p = new PurchaseOrder { Number = "PO-" + Guid.NewGuid().ToString("N")[..6], VendorId = vendor, BuyerId = buyer, Status = st, CompanyId = company }; db.PurchaseOrders.Add(p); db.SaveChanges(); return p; }

    [Fact]
    public async Task Open_work_counts_only_unfinished_documents_of_that_user()
    {
        using var db = TestDb.Create(); var (_, v, _, _, _, _) = TestDb.Seed(db);
        var a = U(db, "a"); var b = U(db, "b");
        Po(db, a.Id, PoStatus.Issued, v.Id); Po(db, a.Id, PoStatus.Draft, v.Id); Po(db, a.Id, PoStatus.Received, v.Id); Po(db, a.Id, PoStatus.Cancelled, v.Id); Po(db, b.Id, PoStatus.Issued, v.Id);
        var rows = await UserLifecycle.OpenWorkAsync(db, a.Id);
        Assert.Equal(2, rows.Single(r => r.Kind.Key == "po").InScope);
        Assert.Equal(0, rows.Single(r => r.Kind.Key == "pr").InScope);
    }

    [Fact]
    public async Task Move_changes_the_owner_and_only_of_open_documents()
    {
        using var db = TestDb.Create(); var (_, v, _, _, _, _) = TestDb.Seed(db);
        var a = U(db, "a"); var b = U(db, "b");
        var open = Po(db, a.Id, PoStatus.Approved, v.Id); var done = Po(db, a.Id, PoStatus.Received, v.Id);
        var (access, err) = await UserLifecycle.TargetAccessAsync(db, a.Id, b.Id);
        Assert.Null(err); Assert.NotNull(access);
        db.UserEntities.Add(new UserEntity { UserId = b.Id, CompanyId = 1 }); db.SaveChanges();
        (access, _) = await UserLifecycle.TargetAccessAsync(db, a.Id, b.Id);
        var (moved, skipped, ids) = await UserLifecycle.Kinds.Single(k => k.Key == "po").Move(db, a.Id, b.Id, access);
        await db.SaveChangesAsync();
        Assert.Equal((1, 0), (moved, skipped)); Assert.Equal(new[] { open.Id }, ids);
        Assert.Equal(b.Id, db.PurchaseOrders.Find(open.Id)!.BuyerId);
        Assert.Equal(a.Id, db.PurchaseOrders.Find(done.Id)!.BuyerId);
    }

    [Fact]
    public async Task Documents_of_an_entity_the_target_cannot_access_are_skipped()
    {
        using var db = TestDb.Create(); var (_, v, _, _, _, _) = TestDb.Seed(db);
        var a = U(db, "a"); var b = U(db, "b");
        db.UserEntities.Add(new UserEntity { UserId = b.Id, CompanyId = 1 }); db.SaveChanges();
        Po(db, a.Id, PoStatus.Issued, v.Id, company: 1); Po(db, a.Id, PoStatus.Issued, v.Id, company: 2);
        var (access, _) = await UserLifecycle.TargetAccessAsync(db, a.Id, b.Id);
        var (moved, skipped, _) = await UserLifecycle.Kinds.Single(k => k.Key == "po").Move(db, a.Id, b.Id, access);
        Assert.Equal((1, 1), (moved, skipped));
        // người nhận cấp tập đoàn thì nhận được cả hai
        var g = U(db, "g", group: true);
        var (gAccess, _) = await UserLifecycle.TargetAccessAsync(db, a.Id, g.Id);
        Assert.Null(gAccess);
        var (m2, s2, _) = await UserLifecycle.Kinds.Single(k => k.Key == "po").Move(db, a.Id, g.Id, gAccess);
        Assert.Equal((1, 0), (m2, s2));
    }

    [Fact]
    public async Task Target_must_be_another_active_user()
    {
        using var db = TestDb.Create();
        var a = U(db, "a"); var off = U(db, "off", active: false);
        Assert.NotNull((await UserLifecycle.TargetAccessAsync(db, a.Id, a.Id)).Error);
        Assert.NotNull((await UserLifecycle.TargetAccessAsync(db, a.Id, off.Id)).Error);
        Assert.NotNull((await UserLifecycle.TargetAccessAsync(db, a.Id, 999)).Error);
    }

    [Fact]
    public async Task Last_holder_of_a_role_is_detected()
    {
        using var db = TestDb.Create();
        var d1 = U(db, "d1", AppRoles.Director); var b1 = U(db, "b1"); U(db, "b2");
        Assert.True(await UserLifecycle.IsLastHolderOfRoleAsync(db, d1));
        Assert.False(await UserLifecycle.IsLastHolderOfRoleAsync(db, b1));
        U(db, "d2", AppRoles.Director, active: false);       // người đã khóa không tính
        Assert.True(await UserLifecycle.IsLastHolderOfRoleAsync(db, d1));
    }

    [Fact]
    public async Task Deactivating_revokes_active_delegations_both_ways()
    {
        using var db = TestDb.Create(); var cache = new MemoryCache(new MemoryCacheOptions());
        var a = U(db, "a", AppRoles.Director); var b = U(db, "b", AppRoles.Approver); var c = U(db, "c", AppRoles.Director);
        db.ApprovalDelegations.AddRange(
            new ApprovalDelegation { FromUserId = a.Id, ToUserId = b.Id, Reason = "x", StartDate = DateTime.Today.AddDays(-1), EndDate = DateTime.Today.AddDays(5) },
            new ApprovalDelegation { FromUserId = c.Id, ToUserId = a.Id, Reason = "x", StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(5) },
            new ApprovalDelegation { FromUserId = c.Id, ToUserId = b.Id, Reason = "x", StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(5) },
            new ApprovalDelegation { FromUserId = a.Id, ToUserId = b.Id, Reason = "old", StartDate = DateTime.Today.AddDays(-20), EndDate = DateTime.Today.AddDays(-10) });
        db.SaveChanges();
        Assert.Equal(2, await UserLifecycle.RevokeDelegationsAsync(db, cache, a.Id));
        await db.SaveChangesAsync();
        Assert.Equal(2, db.ApprovalDelegations.Count(d => d.RevokedAt != null));
        Assert.Null(db.ApprovalDelegations.Single(d => d.FromUserId == c.Id && d.ToUserId == b.Id).RevokedAt);
    }
}
