using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Infrastructure;

/// <summary>Cấu hình thông báo đẩy (mục "Push"). Lấy từ dự án Firebase của đơn vị; để trống thì tính năng tắt.</summary>
public class PushSettings
{
    public string? ProjectId { get; set; }
    public string? AppId { get; set; }
    public string? ApiKey { get; set; }
    public string? SenderId { get; set; }
    /// <summary>Đường dẫn tệp khóa tài khoản dịch vụ (JSON) trên máy chủ; không đưa vào mã nguồn</summary>
    public string? ServiceAccountFile { get; set; }
    public bool Enabled => new[] { ProjectId, AppId, ApiKey, SenderId, ServiceAccountFile }.All(x => !string.IsNullOrWhiteSpace(x));
}

public enum PushResult { Sent, InvalidToken, Failed }

public interface IPushTransport
{
    Task<PushResult> SendAsync(string token, string title, IReadOnlyDictionary<string, string> data, CancellationToken ct = default);
}

/// <summary>Firebase Cloud Messaging HTTP v1: ký JWT bằng khóa tài khoản dịch vụ để lấy mã truy cập</summary>
public class FcmTransport : IPushTransport
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static (string Token, DateTime Until) _access;
    private readonly PushSettings _s;
    public FcmTransport(IOptions<PushSettings> s) => _s = s.Value;

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Assertion(string clientEmail, string privateKeyPem, string audience, DateTimeOffset now)
    {
        var head = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new { iss = clientEmail, scope = "https://www.googleapis.com/auth/firebase.messaging", aud = audience,
            iat = now.ToUnixTimeSeconds(), exp = now.AddMinutes(55).ToUnixTimeSeconds() }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);
        return head + "." + claims + "." + B64(rsa.SignData(Encoding.ASCII.GetBytes(head + "." + claims), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    private async Task<string> AccessTokenAsync(CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            if (_access.Until > DateTime.UtcNow) return _access.Token;
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(_s.ServiceAccountFile!, ct));
            var uri = doc.RootElement.GetProperty("token_uri").GetString()!;
            var jwt = Assertion(doc.RootElement.GetProperty("client_email").GetString()!, doc.RootElement.GetProperty("private_key").GetString()!, uri, DateTimeOffset.UtcNow);
            using var res = await Http.PostAsync(uri, new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = jwt }), ct);
            res.EnsureSuccessStatusCode();
            using var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            _access = (body.RootElement.GetProperty("access_token").GetString()!, DateTime.UtcNow.AddSeconds(body.RootElement.GetProperty("expires_in").GetInt32() - 60));
            return _access.Token;
        }
        finally { Gate.Release(); }
    }

    public async Task<PushResult> SendAsync(string token, string title, IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(_s.ProjectId!)}/messages:send")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { message = new { token, notification = new { title }, data, android = new { priority = "high" } } }), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessTokenAsync(ct));
        using var res = await Http.SendAsync(req, ct);
        if (res.IsSuccessStatusCode) return PushResult.Sent;
        return res.StatusCode == System.Net.HttpStatusCode.NotFound ? PushResult.InvalidToken : PushResult.Failed;   // 404 = UNREGISTERED
    }
}

/// <summary>
/// Đẩy thông báo trong hệ thống tới điện thoại đang đăng nhập. Chỉ gửi tiêu đề (nội dung đi qua máy chủ của Google);
/// mở ứng dụng để xem chi tiết. Chỉ thông báo mới trong một giờ, mỗi thông báo một lần.
/// </summary>
public class PushService
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(1);
    private readonly EProcDbContext _db;
    private readonly IPushTransport _transport;
    private readonly PushSettings _s;
    private readonly ILogger<PushService> _log;
    public PushService(EProcDbContext db, IPushTransport transport, IOptions<PushSettings> s, ILogger<PushService> log) { _db = db; _transport = transport; _s = s.Value; _log = log; }

    public async Task<int> SendPendingAsync(CancellationToken ct = default)
    {
        if (!_s.Enabled) return 0;
        var now = DateTime.Now;
        var pending = await _db.Notifications.Where(n => n.PushedAt == null && n.ReadAt == null && n.CreatedAt > now - Window && n.User!.IsActive)
            .OrderBy(n => n.CreatedAt).Take(100).ToListAsync(ct);
        if (pending.Count == 0) return 0;
        var users = pending.Select(n => n.UserId).Distinct().ToList();
        var sessions = await _db.MobileSessions.Where(x => users.Contains(x.UserId) && x.PushToken != null && x.RevokedAt == null && x.ExpiresAt > now).ToListAsync(ct);
        var sent = 0;
        foreach (var n in pending)
        {
            var failed = false;
            foreach (var session in sessions.Where(x => x.UserId == n.UserId && x.PushToken != null))
            {
                try
                {
                    var data = new Dictionary<string, string> { ["notificationId"] = n.Id.ToString() };
                    var r = await _transport.SendAsync(session.PushToken!, n.Title, data, ct);
                    if (r == PushResult.Sent) sent++;
                    else if (r == PushResult.InvalidToken) session.PushToken = null;
                    else failed = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { failed = true; _log.LogWarning(ex, "Gửi thông báo đẩy lỗi"); }
            }
            if (!failed) n.PushedAt = now;   // lỗi tạm thời: thử lại ở lượt sau, trong vòng một giờ
        }
        await _db.SaveChangesAsync(ct);
        return sent;
    }
}
