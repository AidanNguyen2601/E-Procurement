using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Email gửi nhà cung cấp: nội dung, người nhận, hàng đợi, nhắc hạn, gửi / thử lại</summary>
public class VendorMailTests
{
    private static (EProcDbContext Db, VendorMailService Svc, FakeMailTransport Tx, Rfq Rfq) Setup(bool enabled = true, bool vendorEnabled = true)
    {
        var db = TestDb.Create();
        var (buyer, v1, _, _, _, _) = TestDb.Seed(db);
        v1.Email = "lienhe@ncc1.vn"; v1.ContactPerson = "Chị Lan";
        var v2 = new Vendor { Code = "NCC002", Name = "NCC hai", TaxCode = "0100000002", Status = VendorStatus.Approved, Email = "ban-hang@ncc2.vn" };
        var v3 = new Vendor { Code = "NCC003", Name = "NCC ba (không email)", TaxCode = "0100000003", Status = VendorStatus.Approved };
        db.Vendors.AddRange(v2, v3); db.SaveChanges();
        db.VendorUsers.Add(new VendorUser { VendorId = v1.Id, Email = "kho@ncc1.vn", FullName = "Anh Kho", IsActive = true, IsApproved = true, PasswordHash = "x" });
        db.VendorUsers.Add(new VendorUser { VendorId = v1.Id, Email = "nghi@ncc1.vn", FullName = "Đã nghỉ", IsActive = false, IsApproved = true, PasswordHash = "x" });
        db.VendorUsers.Add(new VendorUser { VendorId = v1.Id, Email = "LienHe@ncc1.vn", FullName = "Trùng", IsActive = true, IsApproved = true, PasswordHash = "x" });
        var r = new Rfq { Number = "RFQ-1", Title = "Mua <b>ghế</b>", CompanyId = 1, BuyerId = buyer.Id, Deadline = DateTime.Today.AddDays(2), Status = RfqStatus.Open, Requirements = "Hàng mới 100%",
            Lines = { new RfqLine { Description = "Ghế", Unit = "Cái", Quantity = 10, SortOrder = 1 } } };
        foreach (var v in new[] { v1, v2, v3 }) r.Vendors.Add(new RfqVendor { VendorId = v.Id, Vendor = v });
        db.Rfqs.Add(r); db.SaveChanges();
        var tx = new FakeMailTransport();
        var notify = new NotificationService(db, Options.Create(new NotificationSettings { Email = { Enabled = enabled, Host = "smtp.test", From = "eproc@test.vn" } }), Options.Create(new ProcurementSettings()));
        if (!vendorEnabled) throw new InvalidOperationException("dùng cấu hình mặc định");
        return (db, new VendorMailService(db, notify, tx, NullLogger<VendorMailService>.Instance), tx, r);
    }

    [Fact]
    public void Layout_encodes_every_value_and_builds_the_link_from_the_site_address()
    {
        var html = VendorMailText.Layout("Công ty <A>", new("s", "Tiêu đề <script>", new[] { "Dòng 1\nDòng 2 & \"x\"" }, "/PortalRfqs/Details/5", "Mở"), "https://eproc.vn/");
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("Công ty &lt;A&gt;", html);
        Assert.Contains("Dòng 1<br />Dòng 2 &amp; &quot;x&quot;", html);
        Assert.Contains("href=\"https://eproc.vn/PortalRfqs/Details/5\"", html);
    }

    [Fact]
    public void Recipients_are_unique_valid_and_include_the_contact_and_portal_accounts()
    {
        var r = VendorMailText.Recipients("lienhe@ncc.vn", "NCC", new (string?, string?)[] { ("LienHe@ncc.vn", "Trùng"), ("kho@ncc.vn", "Kho"), ("không-hợp-lệ", "Sai"), (null, "Trống"), ("Tên <a@b.vn>", "Có tên") });
        Assert.Equal(new[] { "lienhe@ncc.vn", "kho@ncc.vn" }, r.Select(x => x.Email));
    }

    [Fact]
    public async Task Invitation_reaches_the_contact_email_and_active_portal_accounts_of_each_invited_vendor()
    {
        var (db, svc, _, r) = Setup();
        await svc.RfqInvitedAsync(r, null, 1);
        var mails = await db.VendorEmails.ToListAsync();
        Assert.Equal(new[] { "ban-hang@ncc2.vn", "kho@ncc1.vn", "lienhe@ncc1.vn" }, mails.Where(m => m.Status == MailStatus.Pending).Select(m => m.ToEmail).OrderBy(x => x));
        var none = Assert.Single(mails, m => m.Status == MailStatus.Skipped);
        Assert.Contains("chưa có email", none.Error);                                    // NCC ba không có email: ghi rõ để người mua biết
        Assert.All(mails.Where(m => m.Status == MailStatus.Pending), m => { Assert.Equal(VendorMailKind.RfqInvitation, m.Kind); Assert.Equal((DocType.RFQ, r.Id), (m.DocumentType!.Value, m.DocumentId!.Value)); Assert.Contains("RFQ-1", m.Subject); Assert.Contains("/PortalRfqs/Details/", m.Body); });
        Assert.DoesNotContain(mails, m => m.Body.Contains("<b>ghế</b>"));                // tiêu đề có thẻ HTML phải bị mã hóa
        await svc.RfqInvitedAsync(r, r.Vendors.First(v => v.Vendor!.Code == "NCC002").VendorId, 1);   // gửi lại cho một NCC
        Assert.Equal(4, await db.VendorEmails.CountAsync(m => m.Status == MailStatus.Pending));
    }

    [Fact]
    public async Task Email_switched_off_is_recorded_as_not_sent_instead_of_queued()
    {
        var (db, svc, tx, r) = Setup(enabled: false);
        await svc.RfqInvitedAsync(r);
        var all = await db.VendorEmails.ToListAsync();
        Assert.All(all, m => Assert.Equal(MailStatus.Skipped, m.Status));
        Assert.All(all.Where(m => m.ToEmail != "(chưa có email)"), m => Assert.Contains("Chưa bật", m.Error));
        Assert.Equal(0, await svc.SendPendingAsync());
        Assert.Empty(tx.Sent);
    }

    [Fact]
    public async Task Reminders_go_once_per_deadline_to_vendors_that_have_not_quoted()
    {
        var (db, svc, _, r) = Setup();
        r.Vendors.First(v => v.Vendor!.Code == "NCC002").Responded = true; r.Deadline = DateTime.Today.AddDays(1);
        db.RfqVendors.Update(r.Vendors.First(v => v.Vendor!.Code == "NCC002")); db.Rfqs.Update(r); db.SaveChanges(); db.ChangeTracker.Clear();
        var made = await svc.RunRemindersAsync(DateTime.Today);
        Assert.Equal(2, made);                                                           // NCC một (liên hệ + 1 tài khoản đang dùng) – NCC hai đã nộp – NCC ba không email
        Assert.Equal(0, await svc.RunRemindersAsync(DateTime.Today));                    // chạy lại không gửi trùng
        var rf = await db.Rfqs.FirstAsync(); rf.Deadline = rf.Deadline.AddDays(1); await db.SaveChangesAsync();
        Assert.Equal(2, await svc.RunRemindersAsync(DateTime.Today));                    // gia hạn: hạn mới thì nhắc lại
        rf.Deadline = DateTime.Today.AddDays(20); await db.SaveChangesAsync();
        Assert.Equal(0, await svc.RunRemindersAsync(DateTime.Today));                    // còn xa hạn: chưa nhắc
    }

    [Fact]
    public async Task Sending_retries_three_times_then_marks_failed_and_resend_requeues()
    {
        var (db, svc, tx, r) = Setup();
        await svc.RfqInvitedAsync(r, r.Vendors.First(v => v.Vendor!.Code == "NCC002").VendorId);
        tx.Fail = new InvalidOperationException("SMTP từ chối");
        for (var i = 0; i < 2; i++) { Assert.Equal(0, await svc.SendPendingAsync()); Assert.Equal(MailStatus.Pending, (await db.VendorEmails.AsNoTracking().SingleAsync()).Status); }
        await svc.SendPendingAsync();
        var m = await db.VendorEmails.SingleAsync();
        Assert.Equal((MailStatus.Failed, 3), (m.Status, m.Attempts));
        Assert.Contains("SMTP từ chối", m.Error);
        Assert.True(VendorMailService.Requeue(m)); await db.SaveChangesAsync();
        tx.Fail = null;
        Assert.Equal(1, await svc.SendPendingAsync());
        m = await db.VendorEmails.SingleAsync();
        Assert.Equal((MailStatus.Sent, true), (m.Status, m.SentAt != null));
        Assert.False(VendorMailService.Requeue(m));
        Assert.Equal("ban-hang@ncc2.vn", Assert.Single(tx.Sent).To);
    }

    [Fact]
    public async Task Pending_mail_is_not_sent_after_email_is_disabled_and_expires_after_three_days()
    {
        var (db, svc, tx, r) = Setup();
        await svc.RfqInvitedAsync(r, r.Vendors.First(v => v.Vendor!.Code == "NCC002").VendorId);
        var old = await db.VendorEmails.SingleAsync(); old.CreatedAt = DateTime.Now.AddDays(-4); await db.SaveChangesAsync();
        await svc.SendPendingAsync();
        Assert.Equal(MailStatus.Failed, (await db.VendorEmails.AsNoTracking().SingleAsync()).Status);
        Assert.Empty(tx.Sent);

        var off = new VendorMailService(db, new NotificationService(db, Options.Create(new NotificationSettings { Email = { Enabled = false } }), Options.Create(new ProcurementSettings())), tx, NullLogger<VendorMailService>.Instance);
        db.VendorEmails.Add(new VendorEmail { VendorId = old.VendorId, CompanyId = 1, ToEmail = "x@y.vn", Subject = "s", Body = "b", Kind = VendorMailKind.OrderIssued }); await db.SaveChangesAsync();
        await off.SendPendingAsync();
        Assert.Equal(MailStatus.Skipped, (await db.VendorEmails.AsNoTracking().OrderBy(x => x.Id).LastAsync()).Status);
    }

    [Fact]
    public async Task Result_mail_tells_winners_what_they_won_and_losers_the_outcome_without_naming_others()
    {
        var (db, svc, _, r) = Setup();
        var a = r.Vendors.First(v => v.Vendor!.Code == "NCC001"); var b = r.Vendors.First(v => v.Vendor!.Code == "NCC002");
        a.Responded = b.Responded = true; r.Status = RfqStatus.Awarded; r.AwardedVendorId = a.VendorId; r.IsSplitAward = true;
        r.Awards.Add(new RfqAward { RfqLineId = r.Lines.First().Id, VendorId = a.VendorId, Quantity = 6, UnitPrice = 100, State = RfqAwardState.Active });
        await svc.RfqResultAsync(r);
        var mails = await db.VendorEmails.Where(m => m.Kind == VendorMailKind.RfqResult).ToListAsync();
        var win = mails.Where(m => m.VendorId == a.VendorId).ToList(); var lose = Assert.Single(mails, m => m.VendorId == b.VendorId);
        Assert.All(win, m => { Assert.Contains("được lựa chọn", m.Body); Assert.Contains("Ghế: 6", m.Body); });
        Assert.Contains("chưa được lựa chọn", lose.Body);
        Assert.DoesNotContain("NCC một", lose.Body);

        // chuyển phần còn lại: chỉ báo NCC vừa được giao thêm
        db.VendorEmails.RemoveRange(db.VendorEmails); await db.SaveChangesAsync();
        r.Round = 1; r.Awards.Add(new RfqAward { RfqLineId = r.Lines.First().Id, VendorId = b.VendorId, Quantity = 4, UnitPrice = 90, State = RfqAwardState.Active, Round = 1 });
        await svc.RfqResultAsync(r, new HashSet<int> { b.VendorId });
        Assert.All(await db.VendorEmails.ToListAsync(), m => { Assert.Equal(b.VendorId, m.VendorId); Assert.Contains("Ghế: 4", m.Body); });
    }

    [Fact]
    public async Task Order_mails_are_sent_only_for_orders_the_supplier_has_seen()
    {
        var (db, svc, _, r) = Setup();
        var v = r.Vendors.First(x => x.Vendor!.Code == "NCC002").VendorId;
        var draft = new PurchaseOrder { Id = 7, Number = "PO-7", VendorId = v, CompanyId = 1, Total = 1_100_000, DeliveryDate = DateTime.Today.AddDays(5) };
        await svc.OrderCancelledAsync(draft, "đổi ý");                                   // chưa gửi NCC: NCC không biết đơn này
        await svc.OrderChangedAsync(draft, "tăng số lượng");
        Assert.Equal(0, await db.VendorEmails.CountAsync());
        draft.IssuedAt = DateTime.Now;
        await svc.OrderIssuedAsync(draft); await svc.OrderChangedAsync(draft, "tăng số lượng"); await svc.OrderCancelledAsync(draft, "đổi ý");
        Assert.Equal(new[] { VendorMailKind.OrderIssued, VendorMailKind.OrderChanged, VendorMailKind.OrderCancelled }, (await db.VendorEmails.OrderBy(x => x.Id).ToListAsync()).Select(m => m.Kind));
        Assert.Contains("1.100.000", (await db.VendorEmails.FirstAsync()).Body.Replace(",", "."));
    }

    [Fact]
    public async Task A_reminder_never_leaves_noise_for_a_vendor_without_any_email()
    {
        var (db, svc, _, r) = Setup();
        foreach (var rv in r.Vendors.Where(v => v.Vendor!.Code != "NCC003")) { rv.Responded = true; db.RfqVendors.Update(rv); }
        await db.SaveChangesAsync();
        Assert.Equal(0, await svc.RunRemindersAsync(DateTime.Today));
        Assert.Equal(0, await db.VendorEmails.CountAsync());
    }
}
