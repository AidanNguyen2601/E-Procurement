using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace EProcurement.Tests;

/// <summary>Báo cáo gửi email theo lịch: lịch, kỳ số liệu, nội dung và phạm vi quyền</summary>
public class ReportMailTests
{
    private static ReportSubscription Sub(ReportFrequency f, int hour = 7, int dow = 1, int dom = 5, DateTime? created = null, DateTime? last = null) =>
        new() { Frequency = f, Hour = hour, DayOfWeek = dow, DayOfMonth = dom, CreatedAt = created ?? new DateTime(2026, 1, 1), LastSentAt = last };

    [Fact]
    public void Last_slot_is_the_most_recent_scheduled_moment()
    {
        var thu = new DateTime(2026, 12, 17, 10, 0, 0);   // thứ Năm
        Assert.Equal(new DateTime(2026, 12, 17, 7, 0, 0), ReportSchedule.LastSlot(Sub(ReportFrequency.Daily), thu));
        Assert.Equal(new DateTime(2026, 12, 16, 12, 0, 0), ReportSchedule.LastSlot(Sub(ReportFrequency.Daily, hour: 12), thu));   // hôm nay chưa tới 12 giờ
        Assert.Equal(new DateTime(2026, 12, 14, 7, 0, 0), ReportSchedule.LastSlot(Sub(ReportFrequency.Weekly, dow: 1), thu));   // thứ Hai tuần này
        Assert.Equal(new DateTime(2026, 12, 17, 7, 0, 0), ReportSchedule.LastSlot(Sub(ReportFrequency.Weekly, dow: 4), thu));
        Assert.Equal(new DateTime(2026, 12, 10, 11, 0, 0), ReportSchedule.LastSlot(Sub(ReportFrequency.Weekly, dow: 4, hour: 11), thu));   // hôm nay chưa tới giờ
        Assert.Equal(new DateTime(2026, 12, 5, 7, 0, 0), ReportSchedule.LastSlot(Sub(ReportFrequency.Monthly, dom: 5), thu));
        Assert.Equal(new DateTime(2026, 11, 20, 7, 0, 0), ReportSchedule.LastSlot(Sub(ReportFrequency.Monthly, dom: 20), thu));
        Assert.Equal(new DateTime(2026, 11, 28, 7, 0, 0), ReportSchedule.LastSlot(Sub(ReportFrequency.Monthly, dom: 31), new DateTime(2026, 12, 20, 9, 0, 0)));   // ngày 31 bị chặn ở 28
    }

    [Fact]
    public void Due_means_a_new_slot_since_the_last_send_without_back_filling_missed_periods()
    {
        var now = new DateTime(2026, 12, 17, 10, 0, 0);
        Assert.True(ReportSchedule.IsDue(Sub(ReportFrequency.Daily, created: now.AddDays(-3)), now));
        Assert.False(ReportSchedule.IsDue(Sub(ReportFrequency.Daily, created: now.AddDays(-3), last: new DateTime(2026, 12, 17, 7, 1, 0)), now));   // hôm nay đã gửi
        Assert.True(ReportSchedule.IsDue(Sub(ReportFrequency.Daily, created: now.AddDays(-30), last: now.AddDays(-20)), now));                     // tắt máy nhiều kỳ: chỉ một thư
        Assert.False(ReportSchedule.IsDue(Sub(ReportFrequency.Daily, created: now.AddHours(-1)), now));                                            // vừa đăng ký sau giờ gửi: chưa bù
        var off = Sub(ReportFrequency.Daily, created: now.AddDays(-3)); off.IsActive = false;
        Assert.False(ReportSchedule.IsDue(off, now));
        var broken = Sub(ReportFrequency.Daily, created: now.AddDays(-3)); broken.FailedRuns = ReportSchedule.MaxFailedRuns;
        Assert.False(ReportSchedule.IsDue(broken, now));
    }

    [Fact]
    public void Periods_resolve_from_the_send_date()
    {
        var thu = new DateTime(2026, 12, 17);
        Assert.Equal((new DateTime(2026, 12, 11), thu), ReportSchedule.Range(ReportPeriod.Last7Days, thu));
        Assert.Equal((new DateTime(2026, 11, 18), thu), ReportSchedule.Range(ReportPeriod.Last30Days, thu));
        Assert.Equal((new DateTime(2026, 12, 7), new DateTime(2026, 12, 13)), ReportSchedule.Range(ReportPeriod.PreviousWeek, thu));
        Assert.Equal((new DateTime(2026, 11, 1), new DateTime(2026, 11, 30)), ReportSchedule.Range(ReportPeriod.PreviousMonth, thu));
        Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)), ReportSchedule.Range(ReportPeriod.PreviousMonth, new DateTime(2027, 1, 20)));   // qua năm
        Assert.Equal((new DateTime(2026, 12, 1), thu), ReportSchedule.Range(ReportPeriod.MonthToDate, thu));
        Assert.Equal((new DateTime(2026, 1, 1), thu), ReportSchedule.Range(ReportPeriod.YearToDate, thu));
        Assert.Equal((new DateTime(2026, 12, 7), new DateTime(2026, 12, 13)), ReportSchedule.Range(ReportPeriod.PreviousWeek, new DateTime(2026, 12, 14)));   // chính thứ Hai
        Assert.Equal((new DateTime(2026, 12, 7), new DateTime(2026, 12, 13)), ReportSchedule.Range(ReportPeriod.PreviousWeek, new DateTime(2026, 12, 20)));  // Chủ nhật
    }

    [Fact]
    public void Body_summarises_kpis_and_the_first_rows_and_encodes_everything()
    {
        var result = new ReportResult { Key = "spend", Title = "Chi tiêu <1>", Kpis = { new("Tổng <chi>", "10 tỷ", "ghi chú & hơn", true) } };
        var t = new ReportTable { Title = "Theo NCC", Columns = { new("Nhà cung cấp"), new("Giá trị", ColumnKind.Money) } };
        for (var i = 1; i <= 14; i++) t.Rows.Add(new object?[] { i == 1 ? "A <script>" : "NCC " + i, i * 1_000_000m });
        result.Tables.Add(t);
        var html = ReportSchedule.Html("Công ty X", result, "Từ 01/12 đến 07/12", "https://eproc.vn/Reports/Show/spend?From=2026-12-01&To=2026-12-07", attached: true);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("Chi tiêu &lt;1&gt;", html); Assert.Contains("Tổng &lt;chi&gt;", html); Assert.Contains("A &lt;script&gt;", html);
        Assert.Contains("NCC 10", html); Assert.DoesNotContain("NCC 11", html);
        Assert.Contains("Hiển thị 10/14 dòng đầu. Xem đầy đủ trong tệp Excel đính kèm.", html);
        Assert.Contains("From=2026-12-01&amp;To=2026-12-07", html);
        Assert.Equal("hằng ngày lúc 07:00", ReportSchedule.Describe(Sub(ReportFrequency.Daily)));
        Assert.Equal("Thứ Hai hằng tuần lúc 07:00", ReportSchedule.Describe(Sub(ReportFrequency.Weekly)));
        Assert.Equal("ngày 5 hằng tháng lúc 07:00", ReportSchedule.Describe(Sub(ReportFrequency.Monthly)));
    }

    private static (IServiceProvider Sp, EProcDbContext Db, FakeMailTransport Tx, AppUser User, ReportSubscription Sub) Setup(string role = AppRoles.Director, bool group = false, int subCompany = 1)
    {
        var db = TestDb.Create();
        var u = new AppUser { Username = "gd", FullName = "Giám đốc", Role = role, Email = "gd@cty.vn", Department = "BGĐ", PasswordHash = "x", IsGroupLevel = group };
        db.Users.Add(u); db.SaveChanges();
        db.UserEntities.Add(new UserEntity { UserId = u.Id, CompanyId = 1, IsDefault = true }); db.SaveChanges();
        var tx = new FakeMailTransport();
        var s = new ServiceCollection();
        s.AddLogging(); s.AddSingleton(db); s.AddSingleton<IMemoryCache>(new MemoryCache(new MemoryCacheOptions()));
        s.AddSingleton<Microsoft.Extensions.Options.IOptions<NotificationSettings>>(Microsoft.Extensions.Options.Options.Create(new NotificationSettings { Email = { Enabled = true, Host = "smtp.test", From = "e@t.vn" }, BaseUrl = "https://eproc.vn" }));
        s.AddSingleton<Microsoft.Extensions.Options.IOptions<ProcurementSettings>>(Microsoft.Extensions.Options.Options.Create(new ProcurementSettings()));
        s.AddSingleton<CurrentEntity>(); s.AddSingleton<ICurrentEntity>(sp => sp.GetRequiredService<CurrentEntity>());
        s.AddSingleton<SettingsStore>(); s.AddSingleton<NotificationService>(); s.AddSingleton<IMailTransport>(tx); s.AddSingleton<StandardReports>();
        var sub = new ReportSubscription { UserId = u.Id, CompanyId = subCompany, ReportKey = "spend", Frequency = ReportFrequency.Weekly, Period = ReportPeriod.Last30Days, CreatedAt = DateTime.Now.AddDays(-9) };
        db.ReportSubscriptions.Add(sub); db.SaveChanges();
        return (s.BuildServiceProvider(), db, tx, u, sub);
    }

    [Fact]
    public async Task Send_builds_the_report_for_the_subscriber_and_attaches_the_excel_file()
    {
        var (sp, _, tx, u, sub) = Setup();
        Assert.Null(await ReportMailer.SendAsync(sp, sub, DateTime.Now));
        var m = Assert.Single(tx.Sent);
        Assert.Equal("gd@cty.vn", m.To); Assert.Equal(1, m.Attachments);
        Assert.Contains("Tổng hợp chi tiêu mua sắm", m.Subject); Assert.Contains("/Reports/Show/spend?From=", m.Body);
        sub.AttachExcel = false;
        Assert.Null(await ReportMailer.SendAsync(sp, sub, DateTime.Now));
        Assert.Equal(0, tx.Sent.Last().Attachments);
    }

    [Theory]
    [InlineData(AppRoles.Requester, "Vai trò hiện tại không còn quyền xem báo cáo")]
    [InlineData(AppRoles.Approver, "Vai trò hiện tại không còn quyền xem báo cáo")]
    public async Task Roles_without_report_access_get_nothing(string role, string error)
    {
        var (sp, _, tx, _, sub) = Setup(role);
        Assert.Equal(error, await ReportMailer.SendAsync(sp, sub, DateTime.Now));
        Assert.Empty(tx.Sent);
    }

    [Fact]
    public async Task Scope_follows_the_subscribers_legal_entities_and_account_state()
    {
        var (sp, db, tx, u, sub) = Setup(subCompany: 0);
        Assert.Equal("Báo cáo tất cả pháp nhân chỉ dành cho người cấp tập đoàn", await ReportMailer.SendAsync(sp, sub, DateTime.Now));
        sub.CompanyId = 2;
        Assert.Equal("Người đăng ký không còn thuộc pháp nhân này", await ReportMailer.SendAsync(sp, sub, DateTime.Now));
        sub.CompanyId = 1; u.Email = null;
        Assert.Equal("Người đăng ký chưa có email", await ReportMailer.SendAsync(sp, sub, DateTime.Now));
        u.Email = "gd@cty.vn"; u.IsActive = false;
        Assert.Equal("Người đăng ký đã ngừng hoạt động", await ReportMailer.SendAsync(sp, sub, DateTime.Now));
        u.IsActive = true; sub.ReportKey = "khong-co";
        Assert.Equal("Báo cáo không còn tồn tại", await ReportMailer.SendAsync(sp, sub, DateTime.Now));
        Assert.Empty(tx.Sent);
        var (sp2, _, tx2, _, sub2) = Setup(group: true, subCompany: 0);
        Assert.Null(await ReportMailer.SendAsync(sp2, sub2, DateTime.Now));
        Assert.Single(tx2.Sent);
    }

    [Fact]
    public async Task Due_run_sends_once_records_the_time_and_pauses_after_repeated_failures()
    {
        var (sp, db, tx, _, sub) = Setup();
        sub.CreatedAt = DateTime.Now.AddDays(-30);
        await db.SaveChangesAsync();
        var log = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        Assert.Equal(1, await ReportMailer.RunDueAsync(sp, DateTime.Now, log));
        Assert.Equal(0, await ReportMailer.RunDueAsync(sp, DateTime.Now, log));                 // cùng kỳ: không gửi lại
        Assert.NotNull(sub.LastSentAt);
        tx.Fail = new InvalidOperationException("hết hạn chứng chỉ SMTP");
        sub.LastSentAt = DateTime.Now.AddDays(-8); await db.SaveChangesAsync();
        for (var i = 0; i < ReportSchedule.MaxFailedRuns + 2; i++) await ReportMailer.RunDueAsync(sp, DateTime.Now, log);
        Assert.Equal(ReportSchedule.MaxFailedRuns, sub.FailedRuns);
        Assert.Contains("hết hạn chứng chỉ SMTP", sub.LastError);
    }
}
