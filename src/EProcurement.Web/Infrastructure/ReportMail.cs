using System.Net.Mail;
using System.Text;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Lịch và kỳ số liệu của báo cáo gửi định kỳ (thuần tính toán để kiểm thử)</summary>
public static class ReportSchedule
{
    public static readonly string[] DayNames = { "Chủ nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy" };
    public const int MaxFailedRuns = 5;

    /// <summary>Thời điểm gửi gần nhất không sau <paramref name="now"/></summary>
    public static DateTime LastSlot(ReportSubscription s, DateTime now)
    {
        var hour = Math.Clamp(s.Hour, 0, 23);
        switch (s.Frequency)
        {
            case ReportFrequency.Daily:
                var d = now.Date.AddHours(hour);
                return d <= now ? d : d.AddDays(-1);
            case ReportFrequency.Weekly:
                var back = ((int)now.DayOfWeek - Math.Clamp(s.DayOfWeek, 0, 6) + 7) % 7;
                var w = now.Date.AddDays(-back).AddHours(hour);
                return w <= now ? w : w.AddDays(-7);
            default:
                var day = Math.Clamp(s.DayOfMonth, 1, 28);
                var m = new DateTime(now.Year, now.Month, day).AddHours(hour);
                return m <= now ? m : m.AddMonths(-1);
        }
    }

    /// <summary>
    /// Có đến lượt gửi chưa: chỉ xét thời điểm gần nhất (máy chủ tắt qua nhiều kỳ thì gửi một thư), và không bù cho thời điểm trước khi đăng ký.
    /// </summary>
    public static bool IsDue(ReportSubscription s, DateTime now)
    {
        if (!s.IsActive || s.FailedRuns >= MaxFailedRuns) return false;
        var slot = LastSlot(s, now);
        return slot > (s.LastSentAt ?? s.CreatedAt) && slot > s.CreatedAt;
    }

    /// <summary>Lần gửi kế tiếp (để hiển thị)</summary>
    public static DateTime NextSlot(ReportSubscription s, DateTime now)
    {
        var last = LastSlot(s, now);
        return s.Frequency switch { ReportFrequency.Daily => last.AddDays(1), ReportFrequency.Weekly => last.AddDays(7), _ => last.AddMonths(1) } is var next && next > now ? next : last;
    }

    public static (DateTime From, DateTime To) Range(ReportPeriod p, DateTime today)
    {
        today = today.Date;
        switch (p)
        {
            case ReportPeriod.Last7Days: return (today.AddDays(-6), today);
            case ReportPeriod.Last30Days: return (today.AddDays(-29), today);
            case ReportPeriod.PreviousWeek:
                var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
                return (monday.AddDays(-7), monday.AddDays(-1));
            case ReportPeriod.PreviousMonth:
                var first = new DateTime(today.Year, today.Month, 1);
                return (first.AddMonths(-1), first.AddDays(-1));
            case ReportPeriod.MonthToDate: return (new DateTime(today.Year, today.Month, 1), today);
            default: return (new DateTime(today.Year, 1, 1), today);
        }
    }

    /// <summary>Lịch gửi bằng chữ, theo ngôn ngữ đang dùng</summary>
    public static string Describe(ReportSubscription s) => s.Frequency switch
    {
        ReportFrequency.Daily => I18n.T("hằng ngày lúc {0:00}:00", s.Hour),
        ReportFrequency.Weekly => I18n.T("{0} hằng tuần lúc {1:00}:00", I18n.T(DayNames[Math.Clamp(s.DayOfWeek, 0, 6)]), s.Hour),
        _ => I18n.T("ngày {0} hằng tháng lúc {1:00}:00", Math.Clamp(s.DayOfMonth, 1, 28), s.Hour)
    };

    /// <summary>Thân thư: chỉ tiêu và các dòng đầu của bảng đầu tiên (toàn bộ số liệu ở tệp Excel đính kèm và trên web)</summary>
    public static string Html(string company, ReportResult r, string filterText, string link, bool attached, int topRows = 10)
    {
        var enc = VendorMailText.Enc;
        var sb = new StringBuilder("<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#222;max-width:760px\">");
        sb.Append("<p style=\"margin:0 0 6px;color:#666\">").Append(enc(company)).Append("</p><h2 style=\"font-size:18px;margin:0 0 4px\">").Append(enc(r.Title)).Append("</h2>");
        sb.Append("<p style=\"margin:0 0 12px;color:#666\">").Append(enc(filterText)).Append("</p>");
        if (r.Kpis.Count > 0)
        {
            sb.Append("<table style=\"border-collapse:collapse;margin-bottom:14px\">");
            foreach (var k in r.Kpis)
                sb.Append("<tr><td style=\"padding:3px 14px 3px 0;color:#555\">").Append(enc(k.Label)).Append("</td><td style=\"padding:3px 0;font-weight:600;color:").Append(k.Warn ? "#b45309" : "#111").Append("\">")
                  .Append(enc(k.Value)).Append("</td><td style=\"padding:3px 0 3px 12px;color:#888;font-size:12px\">").Append(enc(k.Hint)).Append("</td></tr>");
            sb.Append("</table>");
        }
        if (r.Tables.FirstOrDefault(t => t.Rows.Count > 0) is { } t)
        {
            sb.Append("<p style=\"margin:0 0 4px;font-weight:600\">").Append(enc(t.Title)).Append("</p><table style=\"border-collapse:collapse;font-size:13px;width:100%\"><tr>");
            foreach (var c in t.Columns) sb.Append("<th style=\"border:1px solid #ddd;background:#f3f4f6;padding:4px 6px;text-align:left\">").Append(enc(c.Title)).Append("</th>");
            sb.Append("</tr>");
            foreach (var row in t.Rows.Take(topRows))
            {
                sb.Append("<tr>");
                for (var i = 0; i < t.Columns.Count; i++)
                    sb.Append("<td style=\"border:1px solid #ddd;padding:4px 6px").Append(t.Columns[i].Kind == ColumnKind.Text ? "" : ";text-align:right").Append("\">").Append(enc(ReportFormat.Cell(i < row.Length ? row[i] : null, t.Columns[i].Kind))).Append("</td>");
                sb.Append("</tr>");
            }
            sb.Append("</table>");
            if (t.Rows.Count > topRows) sb.Append("<p style=\"color:#888;font-size:12px\">").Append(enc(I18n.T("Hiển thị {0}/{1} dòng đầu.", topRows, t.Rows.Count))).Append(attached ? " " + I18n.T("Xem đầy đủ trong tệp Excel đính kèm.") : "").Append("</p>");
        }
        sb.Append("<p style=\"margin:16px 0\"><a href=\"").Append(enc(link)).Append("\" style=\"background:#4f46e5;color:#fff;padding:9px 16px;border-radius:6px;text-decoration:none\">").Append(enc(I18n.T("Mở báo cáo trên hệ thống"))).Append("</a></p>");
        sb.Append("<p style=\"color:#888;font-size:12px\">").Append(enc(I18n.T("Email gửi theo đăng ký báo cáo định kỳ; thay đổi hoặc hủy ở Báo cáo → Báo cáo gửi email."))).Append("</p></div>");
        return sb.ToString();
    }
}

/// <summary>Dựng và gửi báo cáo định kỳ. Mỗi đăng ký chạy trong một phạm vi riêng với đúng pháp nhân của người đăng ký.</summary>
public static class ReportMailer
{
    /// <summary>Gửi mọi đăng ký đến lượt. Trả về số thư đã gửi.</summary>
    public static async Task<int> RunDueAsync(IServiceProvider root, DateTime now, ILogger log, CancellationToken ct = default)
    {
        List<int> due;
        using (var scope = root.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EProcDbContext>();
            due = (await db.ReportSubscriptions.AsNoTracking().Where(s => s.IsActive && s.FailedRuns < ReportSchedule.MaxFailedRuns).ToListAsync(ct)).Where(s => ReportSchedule.IsDue(s, now)).Select(s => s.Id).ToList();
        }
        var sent = 0;
        foreach (var id in due)
        {
            using var scope = root.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<EProcDbContext>();
            var s = await db.ReportSubscriptions.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !ReportSchedule.IsDue(s, now)) continue;
            try
            {
                var error = await SendAsync(scope.ServiceProvider, s, now, ct);
                if (error == null) { s.LastSentAt = now; s.LastError = null; s.FailedRuns = 0; sent++; }
                else { s.LastError = error; s.FailedRuns++; s.LastSentAt = null; }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                s.LastError = VendorMailText.Cut(ex.GetBaseException().Message, 500); s.FailedRuns++;
                log.LogWarning(ex, "Gửi báo cáo định kỳ {Id} lỗi", id);
            }
            await db.SaveChangesAsync(ct);
        }
        return sent;
    }

    /// <summary>Dựng báo cáo theo quyền của người đăng ký và gửi cho họ. Trả về thông báo lỗi, null nếu đã gửi.</summary>
    public static async Task<string?> SendAsync(IServiceProvider sp, ReportSubscription s, DateTime now, CancellationToken ct = default)
    {
        // thư theo ngôn ngữ người đăng ký chọn: dựng báo cáo, tiêu đề, nội dung và tệp Excel trong văn hóa đó
        var (ui, cul) = (System.Globalization.CultureInfo.CurrentUICulture, System.Globalization.CultureInfo.CurrentCulture);
        if (s.Language == I18n.EnCode) System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(I18n.EnCode);
        try { return await BuildAndSendAsync(sp, s, now, ct); }
        finally { System.Globalization.CultureInfo.CurrentUICulture = ui; System.Globalization.CultureInfo.CurrentCulture = cul; }
    }

    private static async Task<string?> BuildAndSendAsync(IServiceProvider sp, ReportSubscription s, DateTime now, CancellationToken ct)
    {
        var db = sp.GetRequiredService<EProcDbContext>();
        var user = s.User ?? await db.Users.FirstOrDefaultAsync(u => u.Id == s.UserId, ct);
        if (user is not { IsActive: true }) return "Người đăng ký đã ngừng hoạt động";
        if (string.IsNullOrWhiteSpace(user.Email) || !MailAddress.TryCreate(user.Email, out _)) return "Người đăng ký chưa có email";
        if (!new[] { AppRoles.Admin, AppRoles.Buyer, AppRoles.Director, AppRoles.Accountant }.Contains(user.Role)) return "Vai trò hiện tại không còn quyền xem báo cáo";
        var perms = await sp.GetRequiredService<SettingsStore>().GetAsync(SettingsStore.Permissions, () => new PermissionSettings());
        if (perms.IsDenied("Reports", user.Role)) return "Quản trị đã tắt quyền xem báo cáo của vai trò này";
        if (StandardReports.All.All(r => r.Key != s.ReportKey)) return "Báo cáo không còn tồn tại";

        // phạm vi pháp nhân: đúng với những gì người đó được xem trên web
        var cur = sp.GetRequiredService<CurrentEntity>();
        var members = await db.UserEntities.AsNoTracking().Where(x => x.UserId == user.Id).Select(x => x.CompanyId).ToListAsync(ct);
        if (s.CompanyId == 0)
        {
            if (!user.IsGroupLevel) return "Báo cáo tất cả pháp nhân chỉ dành cho người cấp tập đoàn";
            cur.All = true; cur.Id = null;
        }
        else
        {
            if (!user.IsGroupLevel && !members.Contains(s.CompanyId)) return "Người đăng ký không còn thuộc pháp nhân này";
            cur.All = false; cur.Id = s.CompanyId; cur.WorkId = s.CompanyId;
        }
        cur.Resolved = true;

        var (from, to) = ReportSchedule.Range(s.Period, now);
        var f = new ReportFilter { From = from, To = to, Department = string.IsNullOrWhiteSpace(s.Department) ? null : s.Department };
        var result = await sp.GetRequiredService<StandardReports>().BuildAsync(s.ReportKey, f);
        var cats = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var vendors = new Dictionary<int, string>();
        var filterText = f.Describe(cats, vendors);
        var notify = sp.GetRequiredService<NotificationService>();
        var cfg = await notify.EmailConfigAsync();
        if (!cfg.Enabled || string.IsNullOrWhiteSpace(cfg.Host)) return "Chưa bật gửi email (Thiết lập → Email)";
        var company = await notify.CompanyNameAsync();
        var link = $"{cfg.BaseUrl.TrimEnd('/')}/Reports/Show/{s.ReportKey}?From={from:yyyy-MM-dd}&To={to:yyyy-MM-dd}" + (f.Department == null ? "" : "&Department=" + Uri.EscapeDataString(f.Department));
        using var msg = new MailMessage(new MailAddress(cfg.From, cfg.FromName), new MailAddress(user.Email!, user.FullName))
        {
            Subject = $"[{company}] {result.Title} – " + I18n.T("{0} đến {1}", from.ToString("dd/MM/yyyy"), to.ToString("dd/MM/yyyy")), IsBodyHtml = true,
            Body = ReportSchedule.Html(company, result, filterText, link, s.AttachExcel)
        };
        if (s.AttachExcel)
        {
            var kpis = new ReportTable { Title = I18n.T("Chỉ tiêu"), Columns = { new(I18n.T("Chỉ tiêu")), new(I18n.T("Giá trị")), new(I18n.T("Ghi chú")) }, Rows = result.Kpis.Select(k => new object?[] { k.Label, k.Value, k.Hint }).ToList() };
            var bytes = XlsxWriter.Write(result.Title, filterText, new[] { kpis }.Concat(result.Tables));
            msg.Attachments.Add(new System.Net.Mail.Attachment(new MemoryStream(bytes), $"bao-cao-{s.ReportKey}-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
        }
        await sp.GetRequiredService<IMailTransport>().SendAsync(cfg, msg, ct);
        return null;
    }
}
