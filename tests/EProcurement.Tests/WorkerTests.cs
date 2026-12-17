using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Tiến trình nền: một bước hỏng không chặn các bước sau; thông báo đẩy gửi ngay khi có thông báo mới</summary>
public class WorkerTests
{
    [Fact]
    public async Task A_broken_internal_smtp_server_does_not_stop_vendor_mail_from_going_out()
    {
        var db = TestDb.Create();
        var (user, v, _, _, _, _) = TestDb.Seed(db);
        user.Email = "nv@cty.vn"; user.EmailNotifications = true; v.Email = "ncc@doitac.vn";
        db.Add(new Notification { UserId = user.Id, Title = "Chờ duyệt" });
        db.SaveChanges();
        var vendorTransport = new FakeMailTransport();
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton(db);
        // cổng 1: không có máy chủ nào nghe → gửi email thông báo nội bộ ném lỗi
        s.AddSingleton<IOptions<NotificationSettings>>(Options.Create(new NotificationSettings { Email = { Enabled = true, Host = "127.0.0.1", Port = 1, From = "eproc@cty.vn" } }));
        s.AddSingleton<IOptions<ProcurementSettings>>(Options.Create(new ProcurementSettings()));
        s.AddSingleton<NotificationService>();
        s.AddSingleton<IMailTransport>(vendorTransport);
        s.AddSingleton<VendorMailService>();
        s.AddSingleton(new CurrentEntity { All = true, Id = 1, WorkId = 1 });
        s.AddSingleton<ICurrentEntity>(sp => sp.GetRequiredService<CurrentEntity>());
        var sp = s.BuildServiceProvider();
        await sp.GetRequiredService<VendorMailService>().OrderIssuedAsync(new PurchaseOrder { Id = 9, Number = "PO-9", VendorId = v.Id, CompanyId = 1, Total = 1_000, IssuedAt = DateTime.Now, DeliveryDate = DateTime.Today });

        await NotificationWorker.RunOnceAsync(sp, NullLogger.Instance, CancellationToken.None);   // các dịch vụ không đăng ký cũng chỉ là một bước lỗi

        Assert.Equal("ncc@doitac.vn", Assert.Single(vendorTransport.Sent).To);
        Assert.Equal(MailStatus.Sent, db.VendorEmails.Single().Status);
        Assert.Null(db.Notifications.Single().EmailedAt);   // email nội bộ chưa gửi được: lần sau thử lại
    }

    private class FakePush : IPushTransport
    {
        public int Sent;
        public Task<PushResult> SendAsync(string token, IReadOnlyDictionary<string, string> data, CancellationToken ct = default) { Interlocked.Increment(ref Sent); return Task.FromResult(PushResult.Sent); }
    }

    [Fact]
    public async Task New_notifications_are_pushed_right_away_and_repeated_requests_are_merged()
    {
        var kick = new PushKick();
        kick.Request(); kick.Request(); kick.Request();
        Assert.Equal(1, kick.Reader.Count);

        var db = TestDb.Create();
        var (user, _, _, _, _, _) = TestDb.Seed(db);
        db.AddRange(new MobileSession { UserId = user.Id, TokenHash = "a", ExpiresAt = DateTime.Now.AddDays(1), PushToken = "may-1" }, new Notification { UserId = user.Id, Title = "Mới" });
        db.SaveChanges();
        var fake = new FakePush();
        var s = new ServiceCollection();
        s.AddLogging(); s.AddSingleton(db); s.AddSingleton<IPushTransport>(fake);
        s.AddSingleton<IOptions<PushSettings>>(Options.Create(new PushSettings { ProjectId = "p", AppId = "a", ApiKey = "k", SenderId = "s", ServiceAccountFile = "f" }));
        s.AddScoped<PushService>();
        var dispatcher = new PushDispatcher(s.BuildServiceProvider(), kick, NullLogger<PushDispatcher>.Instance);
        using var cts = new CancellationTokenSource();
        await dispatcher.StartAsync(cts.Token);
        for (var i = 0; i < 50 && fake.Sent == 0; i++) await Task.Delay(100);
        await dispatcher.StopAsync(CancellationToken.None);
        Assert.Equal(1, fake.Sent);
        Assert.NotNull(db.Notifications.Single().PushedAt);
    }
}
