using System.Net;
using System.Net.Mail;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Đường gửi email (tách ra để kiểm thử không cần máy chủ SMTP)</summary>
public interface IMailTransport
{
    Task SendAsync(EmailConfig cfg, MailMessage message, CancellationToken ct = default);
}

public class SmtpMailTransport : IMailTransport
{
    public async Task SendAsync(EmailConfig cfg, MailMessage message, CancellationToken ct = default)
    {
        using var smtp = NotificationService.Smtp(cfg);
        await smtp.SendMailAsync(message, ct);
    }
}

/// <summary>Nội dung một thư gửi NCC (chưa gắn người nhận)</summary>
public record VendorMailContent(string Subject, string Heading, IReadOnlyList<string> Paragraphs, string? LinkPath = null, string? LinkText = null);

/// <summary>Dựng thư và chọn người nhận (thuần tính toán để kiểm thử)</summary>
public static class VendorMailText
{
    // chỉ mã hóa ký tự đặc biệt của HTML, giữ nguyên chữ có dấu (HtmlEncode mặc định đổi mọi ký tự ngoài ASCII thành &#NNN;)
    private static readonly System.Text.Encodings.Web.HtmlEncoder Html = System.Text.Encodings.Web.HtmlEncoder.Create(System.Text.Unicode.UnicodeRanges.All);
    public static string Enc(string? s) => Html.Encode(s ?? "");

    /// <summary>Khung thư chung. Mọi giá trị đều được mã hóa HTML; <paramref name="baseUrl"/> là địa chỉ trang web.</summary>
    public static string Layout(string company, VendorMailContent c, string baseUrl)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#222;max-width:640px\">");
        sb.Append("<p style=\"margin:0 0 12px;color:#666\">").Append(Enc(company)).Append("</p>");
        sb.Append("<h2 style=\"font-size:18px;margin:0 0 12px\">").Append(Enc(c.Heading)).Append("</h2>");
        foreach (var p in c.Paragraphs) sb.Append("<p style=\"margin:0 0 10px\">").Append(string.Join("<br />", p.Replace("\r", "").Split('\n').Select(Enc))).Append("</p>");
        if (!string.IsNullOrEmpty(c.LinkPath))
            sb.Append("<p style=\"margin:16px 0\"><a href=\"").Append(Enc(baseUrl.TrimEnd('/') + c.LinkPath)).Append("\" style=\"background:#4f46e5;color:#fff;padding:9px 16px;border-radius:6px;text-decoration:none\">")
              .Append(Enc(c.LinkText ?? "Mở trên cổng nhà cung cấp")).Append("</a></p>");
        sb.Append("<p style=\"color:#888;font-size:12px;margin-top:20px\">Email tự động từ hệ thống mua sắm. Vui lòng đăng nhập cổng nhà cung cấp để phản hồi; không trả lời trực tiếp email này.</p></div>");
        return sb.ToString();
    }

    /// <summary>Địa chỉ nhận: email liên hệ của NCC và email các tài khoản cổng đang dùng, bỏ trùng, bỏ địa chỉ sai</summary>
    public static List<(string Email, string? Name)> Recipients(string? vendorEmail, string? vendorName, IEnumerable<(string? Email, string? Name)> users)
    {
        var res = new List<(string, string?)>();
        void Add(string? e, string? n)
        {
            if (string.IsNullOrWhiteSpace(e) || !MailAddress.TryCreate(e.Trim(), out var a) || a.Address != e.Trim()) return;
            if (res.All(x => !x.Item1.Equals(e.Trim(), StringComparison.OrdinalIgnoreCase))) res.Add((e.Trim(), n));
        }
        Add(vendorEmail, vendorName);   // địa chỉ liên hệ chính thức đứng trước các tài khoản cổng
        foreach (var (e, n) in users) Add(e, n);
        return res;
    }

    public static string Cut(string? s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..(max - 1)] + "…";
}

/// <summary>
/// Gửi email cho nhà cung cấp: thư mời báo giá, nhắc hạn, gia hạn, thu hồi / hủy, kết quả, đơn hàng mới / điều chỉnh / hủy, yêu cầu báo giá chỉ định.
/// Thư vào hàng đợi (<see cref="VendorEmail"/>) rồi được tiến trình nền gửi, thử lại tối đa 3 lần. Lỗi ở đây không bao giờ làm hỏng nghiệp vụ.
/// </summary>
public class VendorMailService
{
    public const int MaxAttempts = 3;
    private readonly EProcDbContext _db;
    private readonly NotificationService _notify;
    private readonly IMailTransport _transport;
    private readonly ILogger<VendorMailService> _log;
    public VendorMailService(EProcDbContext db, NotificationService notify, IMailTransport transport, ILogger<VendorMailService> log)
    { _db = db; _notify = notify; _transport = transport; _log = log; }

    // ------------------------------------------------------------------ hàng đợi
    /// <summary>Đưa thư vào hàng đợi cho mọi người nhận của NCC. Trả về số thư mới.</summary>
    public async Task<int> QueueAsync(int vendorId, int companyId, VendorMailKind kind, VendorMailContent content, DocType? type, int? docId, string? key = null, int? byUserId = null)
    {
        var vendor = await _db.Vendors.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vendorId);
        if (vendor == null) return 0;
        var users = await _db.VendorUsers.AsNoTracking().Where(u => u.VendorId == vendorId && u.IsActive && u.IsApproved).Select(u => new { u.Email, u.FullName }).ToListAsync();
        var to = VendorMailText.Recipients(vendor.Email, vendor.ContactPerson ?? vendor.Name, users.Select(u => ((string?)u.Email, (string?)u.FullName)));
        var cfg = await _notify.EmailConfigAsync();
        var enabled = cfg.Enabled && cfg.VendorEnabled && !string.IsNullOrWhiteSpace(cfg.Host);
        var company = await _notify.CompanyNameAsync();
        var body = VendorMailText.Layout(company, content, cfg.BaseUrl);
        var n = 0;
        if (to.Count == 0)
        {
            if (key != null) return 0;   // thư tự động (nhắc hạn): không ghi lặp mỗi chu kỳ cho NCC chưa có email
            _db.VendorEmails.Add(New(vendor.Id, companyId, "(chưa có email)", null, kind, content.Subject, body, type, docId, key, byUserId, MailStatus.Skipped, "NCC chưa có email liên hệ hoặc tài khoản cổng"));
            return 1;
        }
        foreach (var (email, name) in to)
        {
            if (key != null && await _db.VendorEmails.IgnoreQueryFilters().AnyAsync(x => x.Key == key && x.ToEmail == email)) continue;
            _db.VendorEmails.Add(New(vendor.Id, companyId, email, name, kind, content.Subject, body, type, docId, key, byUserId,
                enabled ? MailStatus.Pending : MailStatus.Skipped, enabled ? null : "Chưa bật gửi email cho nhà cung cấp (Thiết lập → Email)"));
            n++;
        }
        return n;
    }

    private static VendorEmail New(int vendorId, int companyId, string to, string? name, VendorMailKind kind, string subject, string body, DocType? type, int? docId, string? key, int? by, MailStatus st, string? err) => new()
    {
        VendorId = vendorId, CompanyId = companyId, ToEmail = to, ToName = name, Kind = kind, Subject = VendorMailText.Cut(subject, 250), Body = body, DocumentType = type, DocumentId = docId,
        Key = key, CreatedById = by, Status = st, Error = err, CreatedAt = DateTime.Now
    };

    /// <summary>Chạy một thao tác xếp thư và lưu; lỗi chỉ ghi nhật ký, thư dở dang bị bỏ</summary>
    private async Task SafeAsync(Func<Task> work)
    {
        try { await work(); await _db.SaveChangesAsync(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Xếp email NCC lỗi");
            foreach (var e in _db.ChangeTracker.Entries<VendorEmail>().Where(e => e.State == EntityState.Added).ToList()) e.State = EntityState.Detached;
        }
    }

    // ------------------------------------------------------------------ RFQ
    private static string Plain(string? s) => s?.Replace("\r", "") ?? "";
    private static string Deadline(Rfq r) => r.Deadline.ToString("dd/MM/yyyy");
    private static string RfqPath(Rfq r) => $"/PortalRfqs/Details/{r.Id}";

    public static VendorMailContent InvitationText(Rfq r, string vendorName, string company) => new(
        $"[{company}] Mời báo giá {r.Number}: {r.Title}", $"Mời báo giá: {r.Title}",
        new[] { $"Kính gửi {vendorName},", $"{company} trân trọng mời Quý công ty báo giá {r.Lines.Count} hạng mục của hồ sơ {r.Number}. Hạn nộp: hết ngày {Deadline(r)}.",
                string.IsNullOrWhiteSpace(r.Requirements) ? "" : "Yêu cầu:\n" + VendorMailText.Cut(Plain(r.Requirements), 800),
                r.AllowSplitAward ? "Kết quả có thể được chia cho nhiều nhà cung cấp theo từng mặt hàng; Quý công ty được chào một phần danh mục." : "" }.Where(p => p != "").ToList(),
        RfqPath(r), "Xem và nộp báo giá");

    /// <summary>Thư mời cho các NCC được mời (hoặc một NCC); <paramref name="resend"/> = người mua chủ động gửi lại</summary>
    public Task RfqInvitedAsync(Rfq r, int? onlyVendorId = null, int? byUserId = null) => SafeAsync(async () =>
    {
        var company = await _notify.CompanyNameAsync();
        foreach (var rv in r.Vendors.Where(v => onlyVendorId == null || v.VendorId == onlyVendorId))
            await QueueAsync(rv.VendorId, r.CompanyId, VendorMailKind.RfqInvitation, InvitationText(r, rv.Vendor?.Name ?? "", company), DocType.RFQ, r.Id, null, byUserId);
    });

    /// <summary>Gia hạn: báo các NCC chưa nộp báo giá</summary>
    public Task RfqExtendedAsync(Rfq r, DateTime oldDeadline, string? reason, int? byUserId) => SafeAsync(async () =>
    {
        var company = await _notify.CompanyNameAsync();
        foreach (var rv in r.Vendors.Where(v => !v.Responded))
            await QueueAsync(rv.VendorId, r.CompanyId, VendorMailKind.RfqExtended, new($"[{company}] Gia hạn nộp báo giá {r.Number}", $"Gia hạn nộp báo giá: {r.Title}",
                new[] { $"Kính gửi {rv.Vendor?.Name},", $"Hạn nộp báo giá của hồ sơ {r.Number} được gia hạn từ {oldDeadline:dd/MM/yyyy} đến hết ngày {Deadline(r)}." + (string.IsNullOrWhiteSpace(reason) ? "" : $"\nLý do: {reason}") }, RfqPath(r), "Xem hồ sơ"),
                DocType.RFQ, r.Id, null, byUserId);
    });

    public Task RfqRecalledAsync(Rfq r, string? reason, int? byUserId) => SafeAsync(async () =>
    {
        var company = await _notify.CompanyNameAsync();
        foreach (var rv in r.Vendors)
            await QueueAsync(rv.VendorId, r.CompanyId, VendorMailKind.RfqRecalled, new($"[{company}] Tạm thu hồi hồ sơ báo giá {r.Number}", $"Tạm thu hồi: {r.Title}",
                new[] { $"Kính gửi {rv.Vendor?.Name},", $"Hồ sơ {r.Number} được thu hồi để chỉnh sửa nội dung. Quý công ty chưa cần nộp báo giá; chúng tôi sẽ gửi lại thư mời khi phát hành lại.", string.IsNullOrWhiteSpace(reason) ? "" : $"Lý do: {reason}" }.Where(p => p != "").ToList()),
                DocType.RFQ, r.Id, null, byUserId);
    });

    public Task RfqCancelledAsync(Rfq r, string? reason, int? byUserId) => SafeAsync(async () =>
    {
        var company = await _notify.CompanyNameAsync();
        foreach (var rv in r.Vendors)
            await QueueAsync(rv.VendorId, r.CompanyId, VendorMailKind.RfqCancelled, new($"[{company}] Hủy hồ sơ báo giá {r.Number}", $"Hủy hồ sơ báo giá: {r.Title}",
                new[] { $"Kính gửi {rv.Vendor?.Name},", $"Hồ sơ {r.Number} đã bị hủy. Cảm ơn Quý công ty đã quan tâm.", string.IsNullOrWhiteSpace(reason) ? "" : $"Lý do: {reason}" }.Where(p => p != "").ToList(), RfqPath(r), "Xem hồ sơ"),
                DocType.RFQ, r.Id, null, byUserId);
    });

    /// <summary>
    /// Kết quả: NCC trúng nhận thư kèm phần được giao, NCC không trúng nhận thư cảm ơn. Chuyển phần còn lại (<paramref name="newVendorIds"/> khác null)
    /// thì chỉ báo các NCC vừa được giao thêm.
    /// </summary>
    public Task RfqResultAsync(Rfq r, IReadOnlySet<int>? newVendorIds = null, int? byUserId = null) => SafeAsync(async () =>
    {
        var company = await _notify.CompanyNameAsync();
        foreach (var rv in r.Vendors.Where(v => v.Responded))
        {
            var mine = r.Awards.Where(a => a.VendorId == rv.VendorId && a.State == RfqAwardState.Active && (newVendorIds == null || a.Round == r.Round)).ToList();
            var won = newVendorIds != null ? newVendorIds.Contains(rv.VendorId) : r.WonBy(rv.VendorId);
            if (newVendorIds != null && !won) continue;
            VendorMailContent c;
            if (won)
            {
                var lines = r.IsSplitAward
                    ? mine.Select(a => { var l = r.Lines.First(x => x.Id == a.RfqLineId); return $"• {l.Description}: {a.Quantity:0.##} {l.Unit}"; })
                    : r.Lines.Select(l => $"• {l.Description}: {l.Quantity:0.##} {l.Unit}");
                c = new($"[{company}] Kết quả lựa chọn nhà cung cấp {r.Number}: Quý công ty được chọn", $"Báo giá được lựa chọn: {r.Title}",
                    new[] { $"Kính gửi {rv.Vendor?.Name},", $"Chúng tôi trân trọng thông báo báo giá của Quý công ty cho hồ sơ {r.Number} đã được lựa chọn" + (r.IsSplitAward ? " cho các mặt hàng sau:" : "."),
                            r.IsSplitAward ? string.Join("\n", lines) : "", "Đơn đặt hàng chính thức sẽ được gửi tới Quý công ty trong thời gian tới." }.Where(p => p != "").ToList(), RfqPath(r), "Xem kết quả");
            }
            else
                c = new($"[{company}] Kết quả lựa chọn nhà cung cấp {r.Number}", $"Kết quả hồ sơ báo giá: {r.Title}",
                    new[] { $"Kính gửi {rv.Vendor?.Name},", $"Cảm ơn Quý công ty đã gửi báo giá cho hồ sơ {r.Number}. Rất tiếc báo giá của Quý công ty chưa được lựa chọn lần này.", "Rất mong tiếp tục nhận được sự hợp tác trong các đợt mua sắm sau." }, RfqPath(r), "Xem kết quả");
            await QueueAsync(rv.VendorId, r.CompanyId, VendorMailKind.RfqResult, c, DocType.RFQ, r.Id, null, byUserId);
        }
    });

    /// <summary>Quét RFQ đang nhận báo giá sắp hết hạn: nhắc các NCC chưa nộp (mỗi NCC một thư cho mỗi hạn nộp)</summary>
    public async Task<int> RunRemindersAsync(DateTime today)
    {
        var a = await _notify.AlertsAsync();
        if (!a.On("rfq-vendor-reminder")) return 0;
        var until = today.AddDays(Math.Max(1, a.Val("rfq-vendor-reminder")));
        var company = await _notify.CompanyNameAsync();
        var made = 0;
        await SafeAsync(async () =>
        {
            foreach (var r in await _db.Rfqs.IgnoreQueryFilters().AsNoTracking().Include(x => x.Lines).Include(x => x.Vendors).ThenInclude(v => v.Vendor)
                         .Where(x => x.Status == RfqStatus.Open && x.Deadline >= today && x.Deadline <= until).ToListAsync())
                foreach (var rv in r.Vendors.Where(v => !v.Responded))
                    made += await QueueAsync(rv.VendorId, r.CompanyId, VendorMailKind.RfqReminder, new($"[{company}] Nhắc hạn nộp báo giá {r.Number}", $"Sắp hết hạn nộp báo giá: {r.Title}",
                        new[] { $"Kính gửi {rv.Vendor?.Name},", $"Hồ sơ {r.Number} hết hạn nộp báo giá vào cuối ngày {Deadline(r)}. Quý công ty chưa nộp báo giá." }, RfqPath(r), "Nộp báo giá"),
                        DocType.RFQ, r.Id, $"rfq:{r.Id}:remind:{r.Deadline:yyyyMMdd}");
        });
        return made;
    }

    // ------------------------------------------------------------------ đơn hàng, chỉ định
    private static string PoPath(PurchaseOrder po) => $"/PortalOrders/Details/{po.Id}";

    public Task OrderIssuedAsync(PurchaseOrder po, int? byUserId = null) => SafeAsync(async () =>
    {
        if (po.VendorId is not int vid) return;
        var company = await _notify.CompanyNameAsync();
        var name = await _db.Vendors.Where(v => v.Id == vid).Select(v => v.Name).FirstOrDefaultAsync();
        await QueueAsync(vid, po.CompanyId, VendorMailKind.OrderIssued, new($"[{company}] Đơn đặt hàng mới {po.Number}", $"Đơn đặt hàng {po.Number}",
            new[] { $"Kính gửi {name},", $"{company} gửi Quý công ty đơn đặt hàng {po.Number}, giá trị {po.Total:N0} đ (gồm VAT), ngày giao yêu cầu {po.DeliveryDate:dd/MM/yyyy}.", "Vui lòng xác nhận đơn hàng và ngày giao hàng trên cổng nhà cung cấp." }, PoPath(po), "Xem và xác nhận đơn hàng"),
            DocType.PO, po.Id, null, byUserId);
    });

    public Task OrderChangedAsync(PurchaseOrder po, string summary, int? byUserId = null) => SafeAsync(async () =>
    {
        if (po.VendorId is not int vid || po.IssuedAt == null) return;
        var company = await _notify.CompanyNameAsync();
        var name = await _db.Vendors.Where(v => v.Id == vid).Select(v => v.Name).FirstOrDefaultAsync();
        await QueueAsync(vid, po.CompanyId, VendorMailKind.OrderChanged, new($"[{company}] Điều chỉnh đơn đặt hàng {po.Number}", $"Điều chỉnh đơn hàng {po.Number}",
            new[] { $"Kính gửi {name},", $"Đơn đặt hàng {po.Number} đã được điều chỉnh: {summary}", $"Giá trị mới {po.Total:N0} đ (gồm VAT), ngày giao {po.DeliveryDate:dd/MM/yyyy}. Vui lòng xác nhận lại trên cổng nhà cung cấp." }, PoPath(po), "Xem và xác nhận lại"),
            DocType.PO, po.Id, null, byUserId);
    });

    public Task OrderCancelledAsync(PurchaseOrder po, string? reason, int? byUserId = null) => SafeAsync(async () =>
    {
        if (po.VendorId is not int vid || po.IssuedAt == null) return;   // đơn chưa gửi NCC thì NCC không biết đến
        var company = await _notify.CompanyNameAsync();
        var name = await _db.Vendors.Where(v => v.Id == vid).Select(v => v.Name).FirstOrDefaultAsync();
        await QueueAsync(vid, po.CompanyId, VendorMailKind.OrderCancelled, new($"[{company}] Hủy đơn đặt hàng {po.Number}", $"Hủy đơn hàng {po.Number}",
            new[] { $"Kính gửi {name},", $"Đơn đặt hàng {po.Number} đã bị hủy. Quý công ty không cần giao hàng theo đơn này.", string.IsNullOrWhiteSpace(reason) ? "" : $"Lý do: {reason}" }.Where(p => p != "").ToList()),
            DocType.PO, po.Id, null, byUserId);
    });

    public Task QuoteRequestedAsync(DirectAward d, string vendorName, int? byUserId = null) => SafeAsync(async () =>
    {
        var company = await _notify.CompanyNameAsync();
        await QueueAsync(d.VendorId, d.CompanyId, VendorMailKind.QuoteRequest, new($"[{company}] Yêu cầu báo giá {d.Number}", $"Yêu cầu báo giá: {d.Title}",
            new[] { $"Kính gửi {vendorName},", $"{company} đề nghị Quý công ty báo giá cho hồ sơ {d.Number}. Hạn nộp: {d.QuoteDeadline:dd/MM/yyyy HH:mm}.", string.IsNullOrWhiteSpace(d.QuoteRequirements) ? "" : "Yêu cầu:\n" + VendorMailText.Cut(Plain(d.QuoteRequirements), 800) }.Where(p => p != "").ToList(),
            $"/PortalDirectQuotes/Details/{d.Id}", "Xem và nộp báo giá"), DocType.DirectAward, d.Id, null, byUserId);
    });

    // ------------------------------------------------------------------ gửi
    /// <summary>Gửi các thư đang chờ (tối đa 50 mỗi lượt). Thất bại thì thử lại ở lượt sau, quá <see cref="MaxAttempts"/> lần hoặc quá 3 ngày thì đánh dấu Lỗi.</summary>
    public async Task<int> SendPendingAsync(CancellationToken ct = default)
    {
        var cfg = await _notify.EmailConfigAsync();
        var pending = await _db.VendorEmails.IgnoreQueryFilters().Where(x => x.Status == MailStatus.Pending).OrderBy(x => x.CreatedAt).Take(50).ToListAsync(ct);
        if (pending.Count == 0) return 0;
        var sent = 0;
        foreach (var m in pending)
        {
            if (!cfg.Enabled || !cfg.VendorEnabled || string.IsNullOrWhiteSpace(cfg.Host)) { m.Status = MailStatus.Skipped; m.Error = "Chưa bật gửi email cho nhà cung cấp (Thiết lập → Email)"; await _db.SaveChangesAsync(ct); continue; }
            if (m.CreatedAt < DateTime.Now.AddDays(-3)) { m.Status = MailStatus.Failed; m.Error = "Quá 3 ngày chưa gửi được"; await _db.SaveChangesAsync(ct); continue; }
            try
            {
                using var msg = new MailMessage(new MailAddress(cfg.From, cfg.FromName), new MailAddress(m.ToEmail, m.ToName ?? "")) { Subject = m.Subject, Body = m.Body, IsBodyHtml = true };
                await _transport.SendAsync(cfg, msg, ct);
                m.Status = MailStatus.Sent; m.SentAt = DateTime.Now; m.Error = null; sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                m.Attempts++; m.Error = VendorMailText.Cut(ex.GetBaseException().Message, 500);
                if (m.Attempts >= MaxAttempts) m.Status = MailStatus.Failed;
            }
            await _db.SaveChangesAsync(ct);
        }
        return sent;
    }

    /// <summary>Gửi lại thư lỗi / không gửi: đưa về hàng đợi</summary>
    public static bool Requeue(VendorEmail m)
    {
        if (m.Status is not (MailStatus.Failed or MailStatus.Skipped)) return false;
        m.Status = MailStatus.Pending; m.Attempts = 0; m.Error = null; m.CreatedAt = DateTime.Now;
        return true;
    }
}
