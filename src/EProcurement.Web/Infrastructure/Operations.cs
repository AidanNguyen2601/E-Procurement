using System.Diagnostics;
using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EProcurement.Web.Infrastructure;

/// <summary>Sao lưu / diễn tập phục hồi có ghi nhật ký và báo quản trị khi thất bại</summary>
public class BackupService
{
    private readonly EProcDbContext _db;
    private readonly IConfiguration _cfg;
    public BackupService(EProcDbContext db, IConfiguration cfg) { _db = db; _cfg = cfg; }

    public string Directory => _cfg["Database:BackupPath"] ?? DbBackup.DefaultPath;
    public bool AutoBackup => _cfg.GetValue("Database:AutoBackup", false);

    public async Task<BackupLog> BackupAsync(BackupKind kind, int? userId)
    {
        // Định kỳ: tên theo thứ trong tuần (ghi đè) → 7 bản cuốn chiếu
        var fixedName = kind == BackupKind.Scheduled ? $"{_db.Database.GetDbConnection().Database}_daily_{DateTime.Now.DayOfWeek}.bak" : null;
        var r = await DbBackup.RunAsync(_db, Directory, kind.ToString().ToLowerInvariant(), fixedName);
        var log = new BackupLog { Kind = kind, File = r.File, Bytes = r.Bytes, Seconds = r.Seconds, Ok = r.Ok, Error = r.Error, Counts = r.Counts, CreatedById = userId };
        _db.BackupLogs.Add(log);
        await _db.SaveChangesAsync();
        if (!r.Ok) await NotifyAdminsAsync("Sao lưu cơ sở dữ liệu thất bại", r.Error ?? "", "backup-fail");
        return log;
    }

    public async Task<BackupLog?> DrillAsync(int backupLogId)
    {
        var log = await _db.BackupLogs.FindAsync(backupLogId);
        if (log == null || !log.Ok) return null;
        var d = await DbBackup.DrillAsync(_db, log.File, log.Counts);
        log.DrillAt = DateTime.Now; log.DrillOk = d.Ok; log.DrillNote = d.Note.Length > 1000 ? d.Note[..1000] : d.Note;
        await _db.SaveChangesAsync();
        if (!d.Ok) await NotifyAdminsAsync("Diễn tập phục hồi thất bại", d.Note, "drill-fail");
        return log;
    }

    private async Task NotifyAdminsAsync(string title, string message, string keyPrefix)
    {
        var key = $"{keyPrefix}:{DateTime.Today:yyyyMMdd}";
        foreach (var admin in await _db.Users.Where(u => u.IsActive && u.Role == AppRoles.Admin).Select(u => u.Id).ToListAsync())
            if (!await _db.Notifications.AnyAsync(n => n.UserId == admin && n.Key == key))
                _db.Notifications.Add(new Notification { UserId = admin, Kind = NotificationKind.Warning, Title = title, Message = message.Length > 900 ? message[..900] : message, Url = "/Settings/Backup", Key = key });
        await _db.SaveChangesAsync();
    }

    /// <summary>Tình trạng sao lưu để hiển thị / health check: lần thành công gần nhất, lần diễn tập gần nhất</summary>
    public async Task<(BackupLog? LastOk, BackupLog? LastDrill, BackupLog? Last)> StatusAsync() => (
        await _db.BackupLogs.AsNoTracking().Where(b => b.Ok && b.Kind != BackupKind.PreMigration).OrderByDescending(b => b.At).FirstOrDefaultAsync(),
        await _db.BackupLogs.AsNoTracking().Where(b => b.DrillAt != null).OrderByDescending(b => b.DrillAt).FirstOrDefaultAsync(),
        await _db.BackupLogs.AsNoTracking().OrderByDescending(b => b.At).FirstOrDefaultAsync());
}

/// <summary>Sao lưu tự động mỗi ngày sau <c>Database:AutoBackupHour</c> (mặc định 2 giờ); diễn tập phục hồi tự động vào Chủ nhật</summary>
public class BackupWorker : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly ILogger<BackupWorker> _log;
    private readonly IConfiguration _cfg;
    public BackupWorker(IServiceProvider sp, ILogger<BackupWorker> log, IConfiguration cfg) { _sp = sp; _log = log; _cfg = cfg; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.Delay(TimeSpan.FromSeconds(60), stop);
        var hour = _cfg.GetValue("Database:AutoBackupHour", 2);
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (DateTime.Now.Hour >= hour)
                {
                    using var scope = _sp.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<EProcDbContext>();
                    using var _na = AuditScope.Suppress();
                    var today = DateTime.Today;
                    if (!await db.BackupLogs.AnyAsync(b => b.Kind == BackupKind.Scheduled && b.At >= today))
                    {
                        var svc = scope.ServiceProvider.GetRequiredService<BackupService>();
                        var log = await svc.BackupAsync(BackupKind.Scheduled, null);
                        _log.LogInformation("Sao lưu định kỳ: {Ok} {File} ({Bytes} byte, {Sec}s) {Error}", log.Ok, log.File, log.Bytes, log.Seconds, log.Error);
                        if (log.Ok && DateTime.Now.DayOfWeek == DayOfWeek.Sunday && _cfg.GetValue("Database:AutoDrill", true))
                        {
                            var d = await svc.DrillAsync(log.Id);
                            _log.LogInformation("Diễn tập phục hồi: {Ok} {Note}", d?.DrillOk, d?.DrillNote);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogError(ex, "Sao lưu định kỳ lỗi"); }
            await Task.Delay(TimeSpan.FromMinutes(10), stop);
        }
    }
}

/// <summary>Kiểm tra sẵn sàng: kết nối CSDL, không còn migration chờ, sao lưu gần đây (khi bật sao lưu tự động)</summary>
public class ReadinessCheck : IHealthCheck
{
    private readonly IServiceProvider _sp;
    public ReadinessCheck(IServiceProvider sp) => _sp = sp;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EProcDbContext>();
        var data = new Dictionary<string, object>();
        var sw = Stopwatch.StartNew();
        try
        {
            if (!await db.Database.CanConnectAsync(ct)) return HealthCheckResult.Unhealthy("Không kết nối được CSDL", data: data);
            data["db_ms"] = sw.ElapsedMilliseconds;
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).Count();
            data["pending_migrations"] = pending;
            if (pending > 0) return HealthCheckResult.Unhealthy($"Còn {pending} migration chưa áp", data: data);
            var bk = scope.ServiceProvider.GetRequiredService<BackupService>();
            if (bk.AutoBackup)
            {
                var (lastOk, lastDrill, _) = await bk.StatusAsync();
                data["last_backup"] = lastOk?.At.ToString("s") ?? "none";
                data["last_drill_ok"] = lastDrill?.DrillOk?.ToString() ?? "none";
                if (lastOk == null || lastOk.At < DateTime.Now.AddHours(-36)) return HealthCheckResult.Degraded("Chưa có sao lưu thành công trong 36 giờ", data: data);
                if (lastDrill?.DrillOk == false) return HealthCheckResult.Degraded("Diễn tập phục hồi gần nhất thất bại", data: data);
            }
            return HealthCheckResult.Healthy("OK", data);
        }
        catch (Exception ex) { return HealthCheckResult.Unhealthy("Lỗi kiểm tra: " + ex.GetBaseException().Message, data: data); }
    }

    public static Task Write(HttpContext ctx, HealthReport r)
    {
        ctx.Response.ContentType = "application/json; charset=utf-8";
        return ctx.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            status = r.Status.ToString(), totalMs = (long)r.TotalDuration.TotalMilliseconds,
            checks = r.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString(), description = e.Value.Description, data = e.Value.Data })
        }));
    }
}

/// <summary>Mã yêu cầu (X-Correlation-Id = TraceIdentifier, khớp nhật ký thay đổi và trang lỗi), cảnh báo yêu cầu chậm / lỗi 5xx, header an toàn</summary>
public class RequestHardeningMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestHardeningMiddleware> _log;
    private readonly int _slowMs;
    public RequestHardeningMiddleware(RequestDelegate next, ILogger<RequestHardeningMiddleware> log, IConfiguration cfg) { _next = next; _log = log; _slowMs = cfg.GetValue("Logging:SlowRequestMs", 3000); }

    public async Task InvokeAsync(HttpContext ctx)
    {
        var h = ctx.Response.Headers;
        h["X-Correlation-Id"] = ctx.TraceIdentifier;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "SAMEORIGIN";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
        var sw = Stopwatch.StartNew();
        using var scope = _log.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = ctx.TraceIdentifier });
        await _next(ctx);
        sw.Stop();
        var path = ctx.Request.Path.Value ?? "";
        if (path.StartsWith("/health", StringComparison.OrdinalIgnoreCase)) return;
        if (ctx.Response.StatusCode >= 500) _log.LogError("{Method} {Path} → {Status} ({Ms} ms) user={User}", ctx.Request.Method, path, ctx.Response.StatusCode, sw.ElapsedMilliseconds, ctx.User.Identity?.Name ?? "-");
        else if (sw.ElapsedMilliseconds >= _slowMs) _log.LogWarning("Yêu cầu chậm: {Method} {Path} → {Status} ({Ms} ms) user={User}", ctx.Request.Method, path, ctx.Response.StatusCode, sw.ElapsedMilliseconds, ctx.User.Identity?.Name ?? "-");
    }
}
