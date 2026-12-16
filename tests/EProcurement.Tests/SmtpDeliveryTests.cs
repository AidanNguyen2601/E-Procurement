using System.Net;
using System.Net.Sockets;
using System.Text;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

/// <summary>Máy chủ SMTP tối giản để kiểm thử gửi thư thật qua đường truyền thật (không mã hóa, không xác thực)</summary>
public sealed class MiniSmtp : IDisposable
{
    private readonly TcpListener _l = new(IPAddress.Loopback, 0);
    private readonly Task _loop;
    public List<(string From, List<string> To, string Data)> Messages { get; } = new();
    public int Port => ((IPEndPoint)_l.LocalEndpoint).Port;
    public MiniSmtp() { _l.Start(); _loop = Task.Run(Accept); }

    private void Accept()
    {
        try { while (true) { var c = _l.AcceptTcpClient(); _ = Task.Run(() => Serve(c)); } } catch (Exception) { /* dừng khi Dispose */ }
    }

    private void Serve(TcpClient c)
    {
        using var _ = c; using var s = c.GetStream();
        var r = new StreamReader(s, Encoding.UTF8); var w = new StreamWriter(s, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
        w.WriteLine("220 mini");
        string from = ""; var to = new List<string>();
        while (r.ReadLine() is { } line)
        {
            var up = line.ToUpperInvariant();
            if (up.StartsWith("EHLO") || up.StartsWith("HELO")) w.WriteLine("250 mini");
            else if (up.StartsWith("MAIL FROM")) { from = line[(line.IndexOf('<') + 1)..line.IndexOf('>')]; w.WriteLine("250 ok"); }
            else if (up.StartsWith("RCPT TO")) { to.Add(line[(line.IndexOf('<') + 1)..line.IndexOf('>')]); w.WriteLine("250 ok"); }
            else if (up == "DATA")
            {
                w.WriteLine("354 go");
                var sb = new StringBuilder();
                while (r.ReadLine() is { } d && d != ".") sb.AppendLine(d.StartsWith("..") ? d[1..] : d);
                lock (Messages) Messages.Add((from, to.ToList(), sb.ToString()));
                to.Clear(); w.WriteLine("250 queued");
            }
            else if (up == "QUIT") { w.WriteLine("221 bye"); break; }
            else w.WriteLine("250 ok");
        }
    }

    public void Dispose() { _l.Stop(); }
}

/// <summary>Gửi thư qua SmtpMailTransport thật: tiếng Việt, tệp đính kèm, báo lỗi khi không kết nối được</summary>
public class SmtpDeliveryTests
{
    private static string Decode(string raw, string header) =>
        raw.Split("\r\n").Concat(raw.Split('\n')).FirstOrDefault(l => l.StartsWith(header + ":", StringComparison.OrdinalIgnoreCase)) ?? "";

    /// <summary>Giải mã phần text/html của thư (base64 hoặc quoted-printable)</summary>
    private static string HtmlPart(string data)
    {
        var lines = data.Replace("\r", "").Split('\n').ToList();
        var at = lines.FindIndex(l => l.StartsWith("Content-Type: text/html", StringComparison.OrdinalIgnoreCase));
        var enc = lines.Skip(at).TakeWhile(l => l.Length > 0).FirstOrDefault(l => l.StartsWith("Content-Transfer-Encoding", StringComparison.OrdinalIgnoreCase)) ?? "";
        var payload = lines.Skip(at).SkipWhile(l => l.Length > 0).Skip(1).TakeWhile(l => !l.StartsWith("--")).ToList();
        if (enc.Contains("base64", StringComparison.OrdinalIgnoreCase)) return Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(payload.Select(l => l.Trim()))));
        if (!enc.Contains("quoted-printable", StringComparison.OrdinalIgnoreCase)) return string.Join("\n", payload);
        var bytes = new List<byte>(); var text = string.Join("\n", payload).Replace("=\n", "");
        for (var i = 0; i < text.Length; i++)
            if (text[i] == '=' && i + 2 < text.Length + 0 && Uri.IsHexDigit(text[i + 1]) && Uri.IsHexDigit(text[i + 2])) { bytes.Add(Convert.ToByte(text.Substring(i + 1, 2), 16)); i += 2; }
            else bytes.AddRange(Encoding.UTF8.GetBytes(text[i].ToString()));
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    [Fact]
    public async Task Vietnamese_html_mail_with_an_excel_attachment_is_delivered_through_a_real_smtp_connection()
    {
        using var smtp = new MiniSmtp();
        var cfg = new EmailConfig { Enabled = true, Host = "127.0.0.1", Port = smtp.Port, EnableSsl = false, From = "eproc@cty.vn", FromName = "Hệ thống mua sắm" };
        using var msg = new System.Net.Mail.MailMessage(new System.Net.Mail.MailAddress(cfg.From, cfg.FromName), new System.Net.Mail.MailAddress("ncc@doitac.vn", "Công ty Đối tác"))
            { Subject = "[Công ty] Mời báo giá RFQ-1: Ghế xoay", Body = VendorMailText.Layout("Công ty", new("s", "Mời báo giá", new[] { "Kính gửi Quý công ty," }, "/PortalRfqs/Details/1", "Xem"), "https://eproc.vn"), IsBodyHtml = true };
        msg.Attachments.Add(new System.Net.Mail.Attachment(new MemoryStream(new byte[] { 1, 2, 3, 4, 5 }), "bao-cao.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
        await new SmtpMailTransport().SendAsync(cfg, msg);

        var m = Assert.Single(smtp.Messages);
        Assert.Equal("eproc@cty.vn", m.From);
        Assert.Equal(new[] { "ncc@doitac.vn" }, m.To);
        Assert.Contains("multipart/mixed", m.Data);
        Assert.Contains("bao-cao.xlsx", m.Data);
        Assert.Contains("Subject:", m.Data);
        var body = HtmlPart(m.Data);
        Assert.Contains("Kính gửi Quý công ty", body);
        Assert.Contains("https://eproc.vn/PortalRfqs/Details/1", body);
    }

    [Fact]
    public async Task A_vendor_mail_goes_out_on_the_next_cycle_through_the_real_transport_and_a_dead_server_is_reported()
    {
        var db = TestDb.Create();
        var (_, v, _, _, _, _) = TestDb.Seed(db);
        v.Email = "ncc@doitac.vn"; db.SaveChanges();
        using var smtp = new MiniSmtp();
        VendorMailService Svc(int port) => new(db, new NotificationService(db, Microsoft.Extensions.Options.Options.Create(new NotificationSettings { Email = { Enabled = true, Host = "127.0.0.1", Port = port, EnableSsl = false, From = "e@cty.vn" } }),
            Microsoft.Extensions.Options.Options.Create(new ProcurementSettings())), new SmtpMailTransport(), Microsoft.Extensions.Logging.Abstractions.NullLogger<VendorMailService>.Instance);
        var po = new PurchaseOrder { Id = 3, Number = "PO-3", VendorId = v.Id, CompanyId = 1, Total = 2_200_000, IssuedAt = DateTime.Now, DeliveryDate = DateTime.Today.AddDays(3) };
        var svc = Svc(smtp.Port);
        await svc.OrderIssuedAsync(po);
        Assert.Equal(1, await svc.SendPendingAsync());
        Assert.Equal("ncc@doitac.vn", Assert.Single(smtp.Messages).To.Single());
        Assert.Equal(MailStatus.Sent, db.VendorEmails.Single().Status);

        await Svc(1).OrderCancelledAsync(po, "đổi ý");   // cổng 1: không có máy chủ nào nghe
        Assert.Equal(0, await Svc(1).SendPendingAsync());
        var failed = db.VendorEmails.Single(m => m.Kind == VendorMailKind.OrderCancelled);
        Assert.Equal((MailStatus.Pending, 1), (failed.Status, failed.Attempts));
        Assert.False(string.IsNullOrWhiteSpace(failed.Error));
    }
}
