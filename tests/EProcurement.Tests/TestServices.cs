using System.Net.Mail;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Đường gửi email giả: ghi lại thư đã gửi, hoặc ném lỗi theo yêu cầu</summary>
public class FakeMailTransport : IMailTransport
{
    public List<(string To, string Subject, string Body, int Attachments)> Sent { get; } = new();
    public Exception? Fail { get; set; }
    public Task SendAsync(EmailConfig cfg, MailMessage message, CancellationToken ct = default)
    {
        if (Fail != null) throw Fail;
        Sent.Add((message.To[0].Address, message.Subject, message.Body, message.Attachments.Count));
        return Task.CompletedTask;
    }
}

/// <summary>Controller thử không cần định tuyến thật: không có bộ tạo đường dẫn, RedirectToAction vẫn trả kết quả chuyển hướng</summary>
public class NoUrlHelper : Microsoft.AspNetCore.Mvc.Routing.IUrlHelperFactory
{
    public Microsoft.AspNetCore.Mvc.IUrlHelper GetUrlHelper(Microsoft.AspNetCore.Mvc.ActionContext context) => null!;
}

/// <summary>Các dịch vụ mà controller lấy từ HttpContext.RequestServices (email NCC, pháp nhân đang làm việc)</summary>
public static class TestServices
{
    public static IServiceProvider Create(EProcDbContext db, FakeMailTransport? transport = null, bool emailEnabled = true, int work = 1, bool vendorMail = true, IInvoiceDocumentReader? reader = null)
    {
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton<Microsoft.AspNetCore.Mvc.Routing.IUrlHelperFactory, NoUrlHelper>();
        s.AddSingleton(db);
        s.AddSingleton<IOptions<NotificationSettings>>(Options.Create(new NotificationSettings { Email = { Enabled = emailEnabled, Host = "smtp.test", From = "eproc@test.vn" } }));
        s.AddSingleton<IOptions<ProcurementSettings>>(Options.Create(new ProcurementSettings()));
        s.AddSingleton<NotificationService>();
        s.AddSingleton<IMailTransport>(transport ?? new FakeMailTransport());
        s.AddSingleton<VendorMailService>();
        s.AddSingleton(new CurrentEntity { All = false, Id = work, WorkId = work });
        s.AddSingleton<ICurrentEntity>(sp => sp.GetRequiredService<CurrentEntity>());
        s.AddMemoryCache();
        s.AddSingleton<SettingsStore>();
        s.AddSingleton<BudgetService>();
        s.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        s.AddSingleton<SealingService>();
        s.AddSingleton<ApprovalFlowService>();
        s.AddSingleton<ApprovalMatrix>();
        s.AddSingleton<WithholdingService>();
        if (reader != null) s.AddSingleton(reader); else s.AddSingleton<IInvoiceDocumentReader, ClaudeInvoiceReader>();
        return s.BuildServiceProvider();
    }
}
