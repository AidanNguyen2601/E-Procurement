using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Thứ tự ưu tiên bố cục Dashboard theo người dùng / vai trò / pháp nhân, và việc áp mặc định vai trò cho người đã tự tùy chỉnh.</summary>
public class DashboardLayoutTests
{
    private const int Buyer1 = 1, Buyer2 = 2, Other = 3;
    private readonly EProcDbContext _db;
    private readonly DashboardService _dash;

    public DashboardLayoutTests()
    {
        _db = new EProcDbContext(new DbContextOptionsBuilder<EProcDbContext>().UseInMemoryDatabase("dash" + Guid.NewGuid().ToString("N")).Options);
        _db.Users.AddRange(User(Buyer1, AppRoles.Buyer), User(Buyer2, AppRoles.Buyer), User(Other, AppRoles.Accountant));
        _db.SaveChanges();
        _dash = new DashboardService(_db, null!, null!, Options.Create(new ProcurementSettings()), null!);
    }

    private static AppUser User(int id, string role) => new() { Id = id, Username = "u" + id, FullName = "u" + id, PasswordHash = "x", Role = role };
    private static List<WidgetItem> Only(string type) => new() { Dashboards.New(Dashboards.Type(type)!, type) };
    private async Task<string> Shown(int user, int company) { var l = await _dash.LayoutAsync(user, AppRoles.Buyer, company); return l.Source + ":" + string.Join(",", l.Items.Select(i => i.Type)); }

    [Fact]
    public async Task Most_specific_layout_wins()
    {
        Assert.StartsWith("system:", await Shown(Buyer1, 5));
        await _dash.SaveAsync(null, AppRoles.Buyer, Only("tasks"), 9, 0);
        Assert.Equal("role:tasks", await Shown(Buyer1, 5));
        await _dash.SaveAsync(null, AppRoles.Buyer, Only("top-vendors"), 9, 5);
        Assert.Equal("role:top-vendors", await Shown(Buyer1, 5));
        await _dash.SaveAsync(Buyer1, null, Only("my-requests"), Buyer1, 0);
        Assert.Equal("user:my-requests", await Shown(Buyer1, 5));
        await _dash.SaveAsync(Buyer1, null, Only("open-orders"), Buyer1, 5);
        Assert.Equal("user:open-orders", await Shown(Buyer1, 5));
        Assert.Equal("user:my-requests", await Shown(Buyer1, 6));      // pháp nhân khác
        Assert.Equal("user:my-requests", await Shown(Buyer1, 0));      // xem hợp nhất
        Assert.Equal("role:tasks", await Shown(Buyer2, 6));
    }

    [Fact]
    public async Task Apply_to_all_removes_personal_layouts_of_that_role_only()
    {
        await _dash.SaveAsync(Buyer1, null, Only("my-requests"), Buyer1, 0);
        await _dash.SaveAsync(Buyer1, null, Only("open-orders"), Buyer1, 5);
        await _dash.SaveAsync(Other, null, Only("my-requests"), Other, 0);
        await _dash.SaveAsync(null, AppRoles.Buyer, Only("tasks"), 9, 0);
        Assert.Equal(1, await _dash.CustomisedCountAsync(AppRoles.Buyer));

        Assert.Equal(1, await _dash.ApplyToRoleUsersAsync(AppRoles.Buyer, Only("tasks"), 9, 0));
        Assert.Equal("role:tasks", await Shown(Buyer1, 5));
        Assert.Equal(Other, Assert.Single(_db.DashboardLayouts.Where(l => l.UserId != null)).UserId);
    }

    [Fact]
    public async Task Apply_for_one_entity_keeps_what_users_see_elsewhere()
    {
        await _dash.SaveAsync(Buyer1, null, Only("my-requests"), Buyer1, 0);   // có bản dùng chung
        await _dash.SaveAsync(Buyer2, null, Only("open-orders"), Buyer2, 5);   // chỉ có bản của pháp nhân 5
        await _dash.SaveAsync(null, AppRoles.Buyer, Only("tasks"), 9, 5);

        Assert.Equal(2, await _dash.ApplyToRoleUsersAsync(AppRoles.Buyer, Only("tasks"), 9, 5));
        Assert.Equal("user:tasks", await Shown(Buyer1, 5));
        Assert.Equal("user:my-requests", await Shown(Buyer1, 6));
        Assert.Equal("role:tasks", await Shown(Buyer2, 5));
    }
}
