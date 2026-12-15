using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EProcurement.Tests;

public class OpsHardeningTests
{
    private static (EProcDbContext Db, HttpContext Http) WithAudit(string? user = "kt.hoa", int uid = 7)
    {
        var http = new DefaultHttpContext();
        if (user != null) http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, uid.ToString()), new Claim(ClaimTypes.Name, user) }, "test"));
        var acc = new HttpContextAccessor { HttpContext = http };
        var opts = new DbContextOptionsBuilder<EProcDbContext>().UseInMemoryDatabase("a" + Guid.NewGuid().ToString("N"))
            .AddInterceptors(new ConcurrencyInterceptor(acc), new AuditInterceptor(acc)).Options;
        return (new EProcDbContext(opts), http);
    }

    [Fact]
    public async Task Audit_records_field_changes_with_old_and_new_values_and_user()
    {
        var (db, _) = WithAudit();
        var v = new Vendor { Code = "NCC9", Name = "NCC cũ", TaxCode = "0101", Status = VendorStatus.Pending };
        db.Vendors.Add(v); await db.SaveChangesAsync();
        var ins = await db.AuditLogs.SingleAsync();
        Assert.Equal(AuditAction.Insert, ins.Action); Assert.Equal(v.Id, ins.EntityId); Assert.Equal("NCC9", ins.EntityLabel); Assert.Equal("kt.hoa", ins.UserName); Assert.Equal(7, ins.UserId);

        v.Name = "NCC mới"; v.Status = VendorStatus.Approved; await db.SaveChangesAsync();
        var ups = await db.AuditLogs.Where(a => a.Action == AuditAction.Update).OrderBy(a => a.Field).ToListAsync();
        Assert.Equal(new[] { "Name", "Status" }, ups.Select(a => a.Field).ToArray());
        Assert.Equal("NCC cũ", ups[0].OldValue); Assert.Equal("NCC mới", ups[0].NewValue);
        Assert.All(ups, a => Assert.Equal(v.Id, a.EntityId));

        db.Vendors.Remove(v); await db.SaveChangesAsync();
        Assert.Contains(await db.AuditLogs.ToListAsync(), a => a.Action == AuditAction.Delete && a.EntityLabel == "NCC9");
    }

    [Fact]
    public async Task Audit_masks_sensitive_values_and_ignores_unchanged_and_suppressed()
    {
        var (db, _) = WithAudit();
        var u = new AppUser { Username = "x", FullName = "X", Department = "D", PasswordHash = "hash-cu" };
        using (AuditScope.Suppress()) { db.Users.Add(u); await db.SaveChangesAsync(); }
        Assert.Empty(await db.AuditLogs.ToListAsync());      // tạm tắt: không ghi
        u.PasswordHash = "hash-moi-bi-mat"; u.FullName = "X"; u.LastLoginAt = DateTime.Now; await db.SaveChangesAsync();
        var a = await db.AuditLogs.SingleAsync();            // chỉ PasswordHash; FullName không đổi; LastLoginAt bị bỏ qua
        Assert.Equal("PasswordHash", a.Field); Assert.Null(a.OldValue); Assert.DoesNotContain("bi-mat", a.NewValue);
    }

    [Fact]
    public async Task Audit_for_unauthenticated_request_is_attributed_to_anonymous()
    {
        var (db, _) = WithAudit(user: null);
        db.Vendors.Add(new Vendor { Code = "NCC8", Name = "N", TaxCode = "01" }); await db.SaveChangesAsync();
        Assert.Equal(I18n.T("Ẩn danh"), (await db.AuditLogs.SingleAsync()).UserName);
    }

    [Fact]
    public async Task Concurrency_interceptor_applies_posted_rowversion_to_matching_entity()
    {
        var (db, http) = WithAudit();
        var pr = new PurchaseRequest { Number = "PR-1", Title = "A", Department = "D", RequesterId = 1 };
        db.PurchaseRequests.Add(pr); await db.SaveChangesAsync();
        var other = new PurchaseRequest { Number = "PR-2", Title = "B", Department = "D", RequesterId = 1 };
        db.PurchaseRequests.Add(other); await db.SaveChangesAsync();

        var stale = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        http.Request.Method = "POST"; http.Request.ContentType = "application/x-www-form-urlencoded";
        http.Request.Form = new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["Id"] = pr.Id.ToString(), ["RowVersion"] = Convert.ToBase64String(stale) });
        pr.Title = "A2"; other.Title = "B2";
        db.ChangeTracker.DetectChanges();
        new ConcurrencyInterceptor(new HttpContextAccessor { HttpContext = http }).Apply(db);
        Assert.Equal(stale, db.Entry(pr).Property(x => x.RowVersion).OriginalValue);       // đúng thực thể có Id khớp
        Assert.NotEqual(stale, db.Entry(other).Property(x => x.RowVersion).OriginalValue); // thực thể khác không bị đụng
        // lưu lần hai trong cùng yêu cầu ("Lưu & gửi duyệt"): không áp lại phiên bản cũ của form
        db.Entry(pr).Property(x => x.RowVersion).OriginalValue = new byte[] { 9 };
        new ConcurrencyInterceptor(new HttpContextAccessor { HttpContext = http }).Apply(db);
        Assert.Equal(new byte[] { 9 }, db.Entry(pr).Property(x => x.RowVersion).OriginalValue);
    }

    [Fact]
    public void Token_roundtrip_and_bad_input()
    {
        var e = new PurchaseRequest { RowVersion = new byte[] { 9, 8, 7 } };
        Assert.Equal(new byte[] { 9, 8, 7 }, Concurrency.Parse(Concurrency.Token(e)));
        Assert.Null(Concurrency.Parse("***không phải base64***")); Assert.Null(Concurrency.Parse("")); Assert.Null(Concurrency.Token(null));
    }

    [Fact]
    public void Concurrency_exception_filter_returns_409_for_api_and_redirect_for_pages()
    {
        static Microsoft.AspNetCore.Mvc.Filters.ExceptionContext Ctx(string path)
        {
            var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
            services.AddLogging(); services.AddSingleton<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory, NoTempFactory>();
            var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() }; http.Request.Path = path;
            return new Microsoft.AspNetCore.Mvc.Filters.ExceptionContext(new Microsoft.AspNetCore.Mvc.ActionContext(http, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()), new List<Microsoft.AspNetCore.Mvc.Filters.IFilterMetadata>()) { Exception = new DbUpdateConcurrencyException("x") };
        }
        var api = Ctx("/api/v1/payments"); new ConcurrencyExceptionFilter().OnException(api);
        Assert.Equal(409, ((Microsoft.AspNetCore.Mvc.ObjectResult)api.Result!).StatusCode); Assert.True(api.ExceptionHandled);
        var page = Ctx("/Contracts/Save"); new ConcurrencyExceptionFilter().OnException(page);
        Assert.IsType<Microsoft.AspNetCore.Mvc.LocalRedirectResult>(page.Result);
        var other = Ctx("/x"); other.Exception = new InvalidOperationException(); new ConcurrencyExceptionFilter().OnException(other);
        Assert.Null(other.Result); Assert.False(other.ExceptionHandled);
    }

    private class NoTempFactory : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory
    {
        public Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionary GetTempData(HttpContext context) => new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(context, new NoProvider());
        private class NoProvider : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
        { public IDictionary<string, object> LoadTempData(HttpContext c) => new Dictionary<string, object>(); public void SaveTempData(HttpContext c, IDictionary<string, object> v) { } }
    }
}

public class AuditActorTests
{
    [Fact]
    public async Task Audit_uses_actor_set_by_login_flow_when_not_yet_authenticated()
    {
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Items[AuditInterceptor.ActorKey] = (42, "requester2");
        var acc = new Microsoft.AspNetCore.Http.HttpContextAccessor { HttpContext = http };
        var opts = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<EProcurement.Web.Data.EProcDbContext>().UseInMemoryDatabase("act" + Guid.NewGuid().ToString("N")).AddInterceptors(new AuditInterceptor(acc)).Options;
        using var db = new EProcurement.Web.Data.EProcDbContext(opts);
        var u = new AppUser { Username = "requester2", FullName = "X", Department = "D", PasswordHash = "x" };
        using (AuditScope.Suppress()) { db.Users.Add(u); await db.SaveChangesAsync(); }
        u.TwoFactorRecovery = "[\"h\"]"; await db.SaveChangesAsync();
        var a = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(db.AuditLogs);
        Assert.Equal("requester2", a.UserName); Assert.Equal(42, a.UserId);
    }
}
